/* scope.c - StubCorp Bridge Scope 1.0 (SCOPE.COM)
 *
 *   SCOPE       stays resident: the radar on the SCOPE screen
 *   SCOPE OFF   takes it out of memory
 *
 * What the radar sees from above, the ship at the bottom and the bow up, in
 * colours, with a list beside it and the target's figures over it. It puts
 * together what three devices say: the radar where things are, the radio who
 * calls from there, the warning receiver whose radar looks from there:
 *
 *   cyan   an echo           green  its radio says who it is
 *   amber  a radar sweeps the ship from there; the ray is a jammer's noise
 *   red    a radar from there has the ship locked
 *
 * No colour says whose side anyone is on: only what they are doing.
 *
 * T and G lock a target, as ever: that is FIRECTL's work, and this only shows
 * it. The screen's keys: zoom in and out change the range.
 *
 * With an interdictor's beam on the ship it tunes the cruise generator, as
 * TUNE does: the beam's wave above and the generator's below; the pilot's
 * buttons move the lower one until both look alike.
 *
 * The devices (16 ports each):
 *
 *   130h  radar      +3 contacts  +4 sweeps so far  +5 locked
 *                    +8 the locked one's number  +10 segment  +12 table
 *                    +14 track. A contact: +0 number  +2 range (m)
 *                    +4 azimuth  +8 closing speed (1/8 m/s)  +10 flags
 *                    (bit 1 a jammer's noise). The track: +8 dB  +14 range (m)
 *   170h  warning receiver  +2 emitters  +6 segment  +8 table: +2 bearing
 *                    +6 letter  +7 flags (bit 0 locked on us)
 *   200h  radio      +2 contacts  +8 segment  +10 table: +0 callsign
 *                    +10 range (10 m)  +12 bearing
 *   220h  generator  +2 status (bit 4 a beam)  +10 its frequency  +11 buttons
 *                    +12 strain  +13 cancelled  +14 the beam's wave  +15 its own
 *
 * Build: SMALLC SCOPE.C
 */
#include "glass.h"

#define SIGN        "XPSO10"
#define SCREEN      "SCOPE "
#define RADAR       0x130
#define RECEIVER    0x170
#define RADIO       0x200
#define CRUISE      0x220
#define MOST        16
#define ENTRY       16
#define CENTRE_X    190
#define CENTRE_Y    376
#define RADIUS      212
#define SIDE        10923               /* the radar looks 60 degrees either side */
#define NEAR_BY     910                 /* a voice this near the echo is its own: 5 degrees */
#define HEARD_BY    1820                /* the receiver is off by some: 10 degrees */
#define LISTED      13
#define SAMPLES     70

char contacts[256];
char voices[256];
char emitters[128];
char colours[MOST];                     /* what each contact is */
int voice[MOST];                        /* its line in the radio's table, or -1 */
char letter[MOST];                      /* its radar's, or 0 */
int count, heard, lit;
int sweep;                              /* the radar's, as last looked at */
int stage;
int scale;
unsigned scales[] = { 2, 4, 8, 16, 32 };        /* km at the edge */
unsigned radar_seg, table, track;
unsigned radio_seg, radio_table;
unsigned rwr_seg, rwr_table;
int has_radio, has_rwr, has_cruise;
int beam_wave[SAMPLES];
int own_wave[SAMPLES];
int sample;
int tune, held;
char name[9];
unsigned locked;

unsigned entry_word(base, i, at)
char *base;
int i, at;
{
    char *p;
    p = base + i * ENTRY + at;
    return (p[0] & 255) | (p[1] << 8);
}

/* A range in metres, as pixels from the ship; past the edge, on it */
reach(metres)
unsigned metres;
{
    unsigned r, part;
    part = scales[scale] * 1000 / RADIUS;
    r = metres / part;
    return r > RADIUS ? RADIUS : r;
}

/* Who the contact is: the voice and the radar that come from its place */
know(i)
int i;
{
    unsigned range, away, at, off;
    int k, flags;
    voice[i] = -1;
    letter[i] = 0;
    range = entry_word(contacts, i, 2);
    at = entry_word(contacts, i, 4);
    if (entry_word(contacts, i, 10) & 2) {
        colours[i] = AMBER;             /* noise: a bearing and no more */
        return;
    }
    colours[i] = CYAN;
    off = range / 200 + 15;             /* 5 % and 150 m, in the radio's tens of metres */
    for (k = 0; k < heard; k++) {
        away = entry_word(voices, k, 10);
        away = away > range / 10 ? away - range / 10 : range / 10 - away;
        if (away < off && apart(entry_word(voices, k, 12), at) < NEAR_BY) {
            voice[i] = k;
            colours[i] = GREEN;
            break;
        }
    }
    for (k = 0; k < lit; k++) {
        flags = emitters[k * 8 + 7];
        if ((flags & 8) == 0 && apart((emitters[k * 8 + 2] & 255) | (emitters[k * 8 + 3] << 8), at) < HEARD_BY) {
            letter[i] = emitters[k * 8 + 6];
            if (flags & 1) {
                colours[i] = RED;
                break;
            }
            if (colours[i] == CYAN)
                colours[i] = AMBER;
        }
    }
}

/* What a contact is called: its callsign, or its number */
char *called(i)
int i;
{
    int k;
    if (voice[i] < 0)
        return dec(entry_word(contacts, i, 0));
    for (k = 0; k < 8; k++)
        name[k] = voices[voice[i] * ENTRY + k];
    while (k > 0 && name[k - 1] == ' ')
        k--;
    name[k] = 0;
    return name;
}

draw_fan()
{
    int i, a;
    title("RADAR", "");
    ink(PLAIN);
    text_to(478, 2, TALL, dec(scales[scale]));
    text(486, 2, TALL, "KM");
    middle(CENTRE_X, CENTRE_Y);
    ink(DIM);
    for (i = 1; i <= 4; i++)
        arc(RADIUS / 4 * i, 0 - SIDE, SIDE);
    for (a = -2; a <= 2; a++)
        ray(a * (SIDE / 2), a == 0 ? 0 : RADIUS / 4, RADIUS);
    ink(FAINT);
    if (scales[scale] >= 4)
        for (i = 1; i <= 4; i++)
            tag(0, RADIUS / 4 * i, 3, 3, dec(scales[scale] / 4 * i));
    ink(CYAN);
    mark(0, 0, A_SHIP);
}

draw_contact(i)
int i;
{
    unsigned a, r;
    a = entry_word(contacts, i, 4);
    ink(colours[i]);
    if (entry_word(contacts, i, 10) & 2) {
        ray(a, 0, RADIUS);
        tag(a, RADIUS, -12, 6, "JAM");
        return;
    }
    r = reach(entry_word(contacts, i, 2));
    mark(a, r, A_DOT);
    tag(a, r, 9, -4, called(i));
    if (entry_word(contacts, i, 0) == locked) {
        ink(WHITE);
        mark(a, r, BRACKETS);
    }
}

draw_list_head()
{
    panel(384, 26, 126, 354, "CONTACTS");
    if (count == 0) {
        ink(FAINT);
        text(392, 46, SMALL, "NOTHING SEEN");
    }
}

draw_listed(i)
int i;
{
    int y, closing;
    unsigned range;
    char *p;
    y = 46 + i * 25;
    if (entry_word(contacts, i, 0) == locked) {
        ink(colours[i] == RED ? RED_GROUND : BAR);
        fill(386, y - 3, 122, 23);
    }
    ink(colours[i]);
    text(392, y, SMALL, called(i));
    if (letter[i]) {
        name[0] = letter[i];
        name[1] = 0;
        text(494, y, SMALL, name);
    }
    if (entry_word(contacts, i, 10) & 2) {
        ink(PLAIN);
        text(400, y + 10, SMALL, "NOISE");
        return;
    }
    range = entry_word(contacts, i, 2);
    ink(PLAIN);
    text_to(440, y + 10, SMALL, tenths(range / 100));
    closing = entry_word(contacts, i, 8);
    closing = closing / 8;
    p = dec(closing < 0 ? 0 - closing : closing);
    if (closing) {
        p--;
        *p = closing < 0 ? '-' : '+';
    }
    text_to(502, y + 10, SMALL, p);
}

/* The target's figures, over the fan */
draw_track()
{
    int i, closing;
    char *p;
    if (inp(RADAR + 5) == 0) {
        ink(FAINT);
        text(8, 30, TALL, "NO TARGET");
        return;
    }
    ink(WHITE);
    p = tenths(peek(radar_seg, track + 14) / 100);
    text(8, 28, BIG, p);
    ink(FAINT);
    text(8 + strlen(p) * 16 + 6, 42, TALL, "KM");
    text(8, 66, SMALL, "ECHO");
    ink(PLAIN);
    text(48, 66, SMALL, dec(peek(radar_seg, track + 8)));
    ink(FAINT);
    text(72, 66, SMALL, "DB");
    for (i = 0; i < count; i++)
        if (entry_word(contacts, i, 0) == locked)
            break;
    if (i == count)
        return;
    closing = entry_word(contacts, i, 8);
    closing = closing / 8;
    ink(closing > 0 ? AMBER : PLAIN);
    text_to(376, 28, TALL, closing > 0 ? "CLOSING" : closing < 0 ? "OPENING" : "STEADY");
    if (closing) {
        text_to(344, 46, TALL, dec(closing < 0 ? 0 - closing : closing));
        text(352, 46, TALL, "M/S");
    }
    ink(colours[i]);
    text(8, 80, TALL, called(i));
    if (colours[i] == RED)
        text(8, 98, TALL, "HAS US LOCKED");
}

draw_wave(wave, y, colour)
int *wave, y, colour;
{
    int i, k, last;
    ink(DIM);
    line(16, y, 368, y);
    ink(colour);
    k = sample;
    last = wave[k];
    for (i = 1; i < SAMPLES; i++) {
        k++;
        if (k == SAMPLES)
            k = 0;
        line(11 + i * 5, y - last, 16 + i * 5, y - wave[k]);
        last = wave[k];
    }
}

/* An interdictor's beam: the two waves in place of the fan */
draw_tuning(part)
int part;
{
    int n;
    if (part == 0) {
        title("INTERDICTED: MATCH THE WAVES", "");
        ink(AMBER);
        text(16, 30, TALL, "BEAM");
        draw_wave(beam_wave, 90, AMBER);
    } else if (part == 1) {
        ink(CYAN);
        text(16, 140, TALL, "GENERATOR");
        draw_wave(own_wave, 200, CYAN);
    } else {
        ink(DIM);
        fill(16, 258, 350, 1);
        ink(CYAN);
        fill(16 + inp(CRUISE + 10) + inp(CRUISE + 10) / 3, 250, 5, 17);
        ink(PLAIN);
        text(16, 284, TALL, "CANCELLED");
        text(16, 324, TALL, "STRAIN");
        ink(DIM);
        frame(110, 284, 258, 16);
        frame(110, 324, 258, 16);
        n = inp(CRUISE + 13);
        ink(n > 170 ? GREEN : AMBER);
        fill(111, 285, n, 14);
        n = inp(CRUISE + 12);
        ink(n > 170 ? RED : AMBER);
        fill(111, 325, n, 14);
    }
}

/* The pilot's buttons move the generator's frequency: slowly, then faster */
turn_dial()
{
    int buttons, by;
    buttons = inp(CRUISE + 11) & 3;
    if (buttons == 0) {
        held = 0;
        tune = inp(CRUISE + 10);
        return;
    }
    if (held < 24)
        held++;
    by = held < 8 ? 1 : held < 24 ? 2 : 4;
    if (buttons & 1)
        tune = tune + by;
    if (buttons & 2)
        tune = tune - by;
    if (tune > 255)
        tune = 255;
    if (tune < 0)
        tune = 0;
    outp(CRUISE + 10, tune);
}

int signed_byte(n)
int n;
{
    return n > 127 ? n - 256 : n;
}

look()
{
    locked = inp(RADAR + 5) ? inpw(RADAR + 8) : 0;
    if (inp(RADAR + 4) == sweep)
        return 0;
    sweep = inp(RADAR + 4);
    count = inp(RADAR + 3);
    if (count > MOST)
        count = MOST;
    far_copy(getds(), contacts, radar_seg, table, 256);
    heard = 0;
    if (has_radio) {
        heard = inp(RADIO + 2);
        far_copy(getds(), voices, radio_seg, radio_table, 256);
    }
    lit = 0;
    if (has_rwr) {
        lit = inp(RECEIVER + 2);
        far_copy(getds(), emitters, rwr_seg, rwr_table, 128);
    }
    return 1;
}

tick()
{
    int key, i;
    key = next_key();
    if (key == KEY_UP && scale > 0)     /* zoom in: a shorter range */
        scale--;
    else if (key == KEY_DOWN && scale < 4)
        scale++;
    if (has_cruise && (inp(CRUISE + 2) & 16)) {
        turn_dial();
        beam_wave[sample] = signed_byte(inp(CRUISE + 14)) / 3;
        own_wave[sample] = signed_byte(inp(CRUISE + 15)) / 3;
        sample++;
        if (sample == SAMPLES)
            sample = 0;
        if (stage < 100) {
            stage = 100;
            pen = page;
        }
        draw_tuning(stage - 100);
        stage++;
        if (stage == 103) {
            show();
            stage = 100;
        }
        return;
    }
    if (stage >= 100) {
        stage = 0;
        pen = page;
    }
    if (stage == 0) {
        stage = look() ? 1 : 20;        /* the same sweep: who is who is known */
        return;
    }
    if (stage < 20) {
        if (stage > count)
            stage = 20;
        else {
            know(stage - 1);
            stage++;
            return;
        }
    }
    if (stage == 20)
        draw_fan();
    else if (stage == 21)
        draw_track();
    else if (stage == 22)
        draw_list_head();
    else {
        i = (stage - 23) * 2;
        if (i >= count) {
            show();
            stage = 0;
            return;
        }
        draw_contact(i);
        if (i < LISTED)
            draw_listed(i);
        if (i + 1 < count) {
            draw_contact(i + 1);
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
    if (inp(RADAR) != 4) {
        say("SCOPE: the ship has no radar.\r\n$");
        return 1;
    }
    if (!starting(argc, argv, SIGN, SCREEN, "Bridge scope$"))
        return 1;
    radar_seg = inpw(RADAR + 10);
    table = inpw(RADAR + 12);
    track = inpw(RADAR + 14);
    has_radio = inp(RADIO) == 18;
    radio_seg = inpw(RADIO + 8);
    radio_table = inpw(RADIO + 10);
    has_rwr = inp(RECEIVER) == 8;
    rwr_seg = inpw(RECEIVER + 6);
    rwr_table = inpw(RECEIVER + 8);
    has_cruise = inp(CRUISE) == 20;
    scale = 3;
    sweep = -1;
    go_resident(SIGN, 0);
}
