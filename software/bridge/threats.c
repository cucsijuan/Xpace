/* threats.c - StubCorp Bridge Threat Board 1.0 (THREATS.COM)
 *
 *   THREATS       stays resident: the warning receiver on the THREAT screen
 *   THREATS OFF   takes it out of memory
 *
 * Every radar that looks at the ship, round it, the bow up, as far out as the
 * receiver guesses it to be; beside it a list of what each is doing, and what
 * the ship has to answer with. RWR works the decoys and the jammer; this
 * shows them. When a missile comes it says from where, how long it has at
 * the rate it has been coming, which way to turn and what to throw:
 *
 *   a launch       a radar guides it: chaff, and put it on the beam
 *   a plume        with no launch heard, a heat seeker: flares
 *
 * The screen's keys: zoom in and out change the range, sound the tones.
 *
 * The devices (16 ports each):
 *
 *   170h  warning receiver  +2 emitters  +4 flags (bit 0 locked, bit 2 a
 *                    missile, bit 3 a launch)  +5 audio (bit 0 off)
 *                    +6 segment  +8 table: +0 number  +2 bearing  +4 range (m)
 *                    +6 letter  +7 flags (bit 0 locked on us, bit 3 a
 *                    missile, bit 4 guiding one at us)
 *   180h  dispenser  +2 chaff  +3 flares left
 *   1D0h  heat       +2 percent  +3 heat sinks left
 *   1E0h  jammer     +2 mode (0 off, 1 noise, 2 deception)
 *
 * Build: SMALLC THREATS.C
 */
#include "glass.h"

#define SIGN        "XPTB10"
#define SCREEN      "THREAT"
#define RECEIVER    0x170
#define DECOYS      0x180
#define HEAT        0x1D0
#define JAMMER      0x1E0
#define CENTRE_X    184
#define CENTRE_Y    178
#define RADIUS      126
#define LISTED      7
#define IS_LOCK     1
#define IS_MISSILE  8
#define IS_LAUNCH   16
#define SECOND      60

char emitters[128];
int count;
int stage;
int scale;
unsigned scales[] = { 1, 2, 4, 8, 16 };
unsigned seg, table;
int has_decoys, has_jammer, has_heat;
unsigned clock;
int worst;                              /* the line of what matters most, or -1 */
unsigned timed;                         /* the missile being timed, */
unsigned timed_range, timed_at;         /* where it was and when, */
unsigned seconds;                       /* and what it has left (0: not known) */
char one[2];

unsigned value(i, at)
int i, at;
{
    char *p;
    p = emitters + i * 8 + at;
    return (p[0] & 255) | (p[1] << 8);
}

flags(i)
int i;
{
    return emitters[i * 8 + 7] & 255;
}

char *kind(i)
int i;
{
    switch (emitters[i * 8 + 6]) {
    case 'F': return "SHIP";
    case 'D': return "DRONE";
    case 'A': return "STATION";
    case 'J': return "JAMMER";
    case 'M': return "MISSILE";
    }
    return "UNKNOWN";
}

colour(i)
int i;
{
    int f;
    f = flags(i);
    return f & (IS_MISSILE | IS_LAUNCH) ? RED : f & IS_LOCK ? AMBER : CYAN;
}

/* What matters most: a missile, the nearest first, then a launch, then a lock */
look()
{
    int i, f, rank, best;
    unsigned range, best_range, came;
    count = inp(RECEIVER + 2);
    if (count > 16)
        count = 16;
    far_copy(getds(), emitters, seg, table, 128);
    worst = -1;
    best = 0;
    best_range = 0;
    for (i = 0; i < count; i++) {
        f = flags(i);
        rank = f & IS_MISSILE ? 3 : f & IS_LAUNCH ? 2 : f & IS_LOCK ? 1 : 0;
        range = value(i, 4);
        if (rank && (rank > best || (rank == best && range < best_range))) {
            best = rank;
            best_range = range;
            worst = i;
        }
    }
    if (best != 3) {
        timed = 0;
        seconds = 0;
        return;
    }
    if (value(worst, 0) != timed) {
        timed = value(worst, 0);
        timed_range = best_range;
        timed_at = clock;
        seconds = 0;
    } else if (clock - timed_at >= SECOND) {
        came = timed_range > best_range ? timed_range - best_range : 0;
        came = came / ((clock - timed_at) / SECOND);
        seconds = came > 10 ? best_range / came + 1 : 0;
        timed_range = best_range;
        timed_at = clock;
    }
}

draw_rings()
{
    int i;
    title("THREATS", "");
    ink(PLAIN);
    text_to(478, 2, TALL, dec(scales[scale]));
    text(486, 2, TALL, "KM");
    if (inp(RECEIVER + 5) & 1) {
        ink(AMBER);
        text(200, 2, TALL, "SOUND OFF");
    }
    middle(CENTRE_X, CENTRE_Y);
    if (worst >= 0 && (flags(worst) & (IS_MISSILE | IS_LAUNCH))) {
        ink(RED_GROUND);
        wedge(RADIUS, value(worst, 2) - 1400, value(worst, 2) + 1400);
    }
    ink(DIM);
    for (i = 1; i <= 3; i++)
        ring(RADIUS / 3 * i);
    for (i = 0; i < 12; i++)
        ray(i * 5461, RADIUS, RADIUS + 8);
    ink(FAINT);
    tag(0, RADIUS + 16, -8, -4, "BOW");
    tag(16384, RADIUS + 14, -4, -4, "90");
    tag(-16384, RADIUS + 14, -16, -4, "270");
    ink(CYAN);
    mark(0, 0, A_SHIP);
}

draw_emitter(i)
int i;
{
    unsigned r, a;
    int f;
    a = value(i, 2);
    r = value(i, 4) / (scales[scale] * 8);              /* km to 126 pixels */
    if (r > RADIUS)
        r = RADIUS;
    if (r < 14)
        r = 14;
    f = flags(i);
    ink(colour(i));
    one[0] = emitters[i * 8 + 6];
    tag(a, r, -4, -4, one);
    if ((f & (IS_MISSILE | IS_LAUNCH)) == 0)
        mark(a, r, f & IS_LOCK ? A_DIAMOND : A_CIRCLE);
    else if (clock & 16)                /* what is coming blinks */
        mark(a, r, A_DIAMOND);
}

draw_listed(i)
int i;
{
    int y, f;
    y = 48 + i * 25;
    f = flags(i);
    if (i == worst) {
        ink(f & (IS_MISSILE | IS_LAUNCH) ? RED_GROUND : AMBER_GROUND);
        fill(370, y - 3, 138, 23);
    }
    ink(colour(i));
    text(376, y, SMALL, kind(i));
    ink(PLAIN);
    text_to(504, y, SMALL, bearing(value(i, 2)));
    ink(colour(i));
    text(384, y + 10, SMALL, f & IS_MISSILE ? "COMING" : f & IS_LAUNCH ? "LAUNCHED" : f & IS_LOCK ? "LOCKED ON US" : "SEARCHING");
    ink(PLAIN);
    if (f & IS_MISSILE)
        text_to(504, y + 10, SMALL, tenths(value(i, 4) / 100));
}

/* What to do about it, along the bottom */
draw_advice()
{
    int f;
    unsigned a;
    ink(DIM);
    frame(2, 322, 508, 60);
    if (worst < 0) {
        ink(FAINT);
        text(16, 344, TALL, count ? "NOBODY HAS US LOCKED" : "NOBODY IS LOOKING AT US");
        return;
    }
    f = flags(worst);
    a = value(worst, 2);
    if ((f & (IS_MISSILE | IS_LAUNCH)) == 0) {
        ink(AMBER);
        text(16, 336, BIG, "LOCKED");
        ink(PLAIN);
        text(130, 344, TALL, "FROM");
        text(170, 344, TALL, bearing(a));
        return;
    }
    ink(RED_GROUND);
    fill(4, 324, 504, 56);
    ink(WHITE);
    text(16, 336, BIG, "MISSILE");
    text(140, 330, TALL, "FROM");
    text(180, 330, TALL, bearing(a));
    if (seconds) {
        text(140, 354, TALL, "HITS IN");
        text(204, 354, TALL, dec(seconds));
        text(204 + strlen(dec(seconds)) * 8 + 8, 354, TALL, "S");
    }
    ink(AMBER);                         /* onto the beam, the shorter way */
    text(270, 330, TALL, apart(a, 16384) < 1820 || apart(a, -16384) < 1820 ? "KEEP IT ON THE BEAM" :
         (a < 16384 || (a > 32767 && a < 49152)) ? "TURN LEFT" : "TURN RIGHT");
    if (inp(RECEIVER + 4) & 8)
        text(270, 354, TALL, has_decoys && inp(DECOYS + 2) == 0 ? "NO CHAFF LEFT" : "THROW CHAFF");
    else
        text(270, 354, TALL, has_decoys && inp(DECOYS + 3) == 0 ? "NO FLARES LEFT" : "THROW FLARES");
}

draw_answers()
{
    int n;
    panel(368, 232, 142, 84, "DEFENCE");
    if (has_decoys) {
        ink(PLAIN);
        text(376, 252, SMALL, "CHAFF");
        text(376, 266, SMALL, "FLARES");
        n = inp(DECOYS + 2);
        ink(n ? WHITE : RED);
        text_to(504, 252, SMALL, dec(n));
        n = inp(DECOYS + 3);
        ink(n ? WHITE : RED);
        text_to(504, 266, SMALL, dec(n));
    }
    if (has_jammer) {
        ink(PLAIN);
        text(376, 280, SMALL, "JAMMER");
        n = inp(JAMMER + 2);
        ink(n ? AMBER : FAINT);
        text_to(504, 280, SMALL, n == 0 ? "OFF" : n == 1 ? "NOISE" : "DECEIVES");
    }
    if (has_heat) {
        ink(PLAIN);
        text(376, 294, SMALL, "HEAT");
        n = inp(HEAT + 2);
        ink(n > 99 ? RED : n > 70 ? AMBER : WHITE);
        text_to(496, 294, SMALL, dec(n));
        text(496, 294, SMALL, "%");
    }
}

tick()
{
    int key, i;
    clock++;
    key = next_key();
    if (key == KEY_UP && scale > 0)
        scale--;
    else if (key == KEY_DOWN && scale < 4)
        scale++;
    else if (key == KEY_SELECT)         /* the sound key */
        outp(RECEIVER + 5, inp(RECEIVER + 5) ^ 1);
    if (stage == 0)
        look();
    else if (stage == 1)
        draw_rings();
    else if (stage == 2)
        draw_advice();
    else if (stage == 3) {
        draw_answers();
        panel(368, 26, 142, 200, "WHO LOOKS AT US");
    } else {
        i = (stage - 4) * 2;
        if (i >= count) {
            show();
            stage = 0;
            return;
        }
        draw_emitter(i);
        if (i < LISTED)
            draw_listed(i);
        if (i + 1 < count) {
            draw_emitter(i + 1);
            if (i + 1 < LISTED)
                draw_listed(i + 1);
        }
    }
    stage++;
}

main(argc, argv)
int argc;
char **argv;
{
    if (inp(RECEIVER) != 8) {
        say("THREATS: the ship has no warning receiver.\r\n$");
        return 1;
    }
    if (!starting(argc, argv, SIGN, SCREEN, "Bridge threat board$"))
        return 1;
    seg = inpw(RECEIVER + 6);
    table = inpw(RECEIVER + 8);
    has_decoys = inp(DECOYS) == 10;
    has_jammer = inp(JAMMER) == 16;
    has_heat = inp(HEAT) == 14;
    scale = 3;
    worst = -1;
    go_resident(SIGN, 0);
}
