/* status.c - StubCorp Bridge Status 1.0 (STATUS.COM)
 *
 *   STATUS       stays resident: how the ship is, on the STATUS screen
 *   STATUS OFF   takes it out of memory
 *
 * The weapon chosen and what it has left, the speed and what was asked for,
 * how the power is shared and what is in store, the shield, the hull, the
 * heat and the fuel. It only shows: FIRECTL, FLIGHT and POWER do the work.
 *
 * The devices (16 ports each):
 *
 *   100h  controls   +12 throttle
 *   110h  inertial unit  +12 speed ahead (1/8 m/s)
 *   120h  thrusters  +15 bit 2 parking mode
 *   140h  turret     +13 status  +14 heat; rounds left at D000:1B00
 *   160h  launcher   +2 radar missiles  +14 heat seekers left
 *   190h  laser      +2 status  +3 heat
 *   1B0h  power      +2 +3 +4 half pips  +6 +7 +8 in store
 *   1C0h  shield     +2 strength  +3 status (bit 2 collapsed)  +5 the hull
 *   1D0h  heat       +2 percent
 *   210h  hold       +12 fuel  +14 what the tank takes
 *   220h  generator  +2 status (bit 0 on, bit 1 charging, bit 2 mass lock)
 *
 * The top speed is the rating plate's, at D000:1400 +14.
 *
 * Build: SMALLC STATUS.C
 */
#include "glass.h"

#define SIGN        "XPSS10"
#define SCREEN      "STATUS"
#define PLATE       0x1400
#define ROUNDS      0x1B00

char *weapons[] = { "TURRET", "RADAR MISSILES", "HEAT SEEKERS", "LASER" };
char *stores[] = { "SYS", "ENG", "WEP" };
int store_ink[] = { BLUE, GREEN, AMBER };
int stage;

/* The weapon FIRECTL has chosen, or -1 with none resident: it is the
 * resident program signed XPFC, whatever its version; +10Dh */
chosen()
{
    unsigned at;
    at = peek(0, IRQ_VECTOR * 4 + 2);
    while (peek(at, SIGNATURE) == OWN) {
        if (peekb(at, SIGNATURE + 2) == 'F' && peekb(at, SIGNATURE + 3) == 'C')
            return peekb(at, 0x10D) & 3;
        at = peek(at, NEXT + 2);
    }
    return -1;
}

gauge(x, y, w, part, colour)
int x, y, w, part, colour;
{
    ink(DIM);
    frame(x, y, w, 14);
    ink(colour);
    fill(x + 1, y + 1, part / 4 * (w - 2) / 64 + 1, 12);
}

draw_weapon()
{
    int n, heat, state;
    unsigned left;
    panel(4, 26, 248, 172, "WEAPON");
    n = chosen();
    if (n < 0) {
        ink(FAINT);
        text(16, 60, TALL, "NO FIRE CONTROL");
        return;
    }
    ink(WHITE);
    text(16, 48, n == 1 || n == 2 ? TALL : BIG, weapons[n]);
    left = 0xFFFF;
    heat = -1;
    state = 0;
    if (n == 0) {
        left = peek(0xD000, ROUNDS);
        state = inp(0x14D);
        heat = inp(0x14E);
    } else if (n == 3) {
        state = inp(0x192);
        heat = inp(0x193);
    } else
        left = inp(n == 1 ? 0x162 : 0x16E);
    if (left != 0xFFFF) {
        ink(FAINT);
        text(16, 90, TALL, "LEFT");
        ink(left ? WHITE : RED);
        text(72, 90, TALL, dec(left));
    }
    if (heat >= 0) {
        ink(FAINT);
        text(16, 116, TALL, "HEAT");
        gauge(72, 117, 168, heat, state & 4 ? RED : heat > 170 ? AMBER : GREEN);
    }
    ink(left == 0 || (state & 4) ? RED_GROUND : GREEN_GROUND);
    fill(16, 150, 224, 36);
    ink(left == 0 || (state & 4) ? RED : GREEN);
    text(left == 0 || (state & 4) ? 64 : 88, 152, BIG, left == 0 ? "EMPTY" : state & 4 ? "TOO HOT" : "READY");
}

/* 1/8 m/s in m/s */
speed(x, y, n, colour)
int x, y, n, colour;
{
    int m;
    m = (n < 0 ? 0 - n : n) / 8;
    ink(colour);
    text_to(x, y, BIG, dec(m));
    if (n < -7)
        fill(x - strlen(dec(m)) * 16 - 14, y + 15, 10, 3);
}

draw_speed()
{
    int top, ask, now, state;
    panel(260, 26, 248, 172, "SPEED");
    top = peek(0xD000, PLATE + 14) / 8;
    now = inpw(0x11C);
    ask = inpw(0x10C) / 328;            /* percent of the throttle */
    ink(FAINT);
    text(272, 56, TALL, "NOW");
    text(272, 94, TALL, "SET");
    text(272, 130, TALL, "TOP");
    text(436, 56, TALL, "M/S");
    speed(426, 48, now, WHITE);
    speed(426, 86, (top / 100 * ask + top % 100 * ask / 100) * 8, CYAN);
    ink(PLAIN);
    text_to(426, 130, TALL, dec(top));
    state = inp(0x220) == 20 ? inp(0x222) : 0;
    ink(state & 16 ? RED : AMBER);
    if (state & 16)
        text(272, 168, TALL, "INTERDICTED");
    else if (state & 1)
        text(272, 168, TALL, "CRUISE");
    else if (state & 2)
        text(272, 168, TALL, "CRUISE CHARGING");
    else if (inp(0x12F) & 4)
        text(272, 168, TALL, "PARKING");
    else if (state & 4)
        text(272, 168, TALL, "MASS LOCK");
    now = now < 0 ? 0 : now / 8;
    ink(DIM);
    frame(478, 44, 18, 142);
    ink(CYAN);
    while (top > 200) {
        top = top / 2;
        now = now / 2;
    }
    if (top) {
        now = now * 140 / top;
        if (now > 140)
            now = 140;
        fill(479, 185 - now, 16, now);
    }
    ink(WHITE);
    if (ask > 0)
        fill(474, 185 - ask * 14 / 10, 26, 2);
}

draw_power(i)
int i;
{
    int x, k, pips;
    if (i == 0)
        panel(4, 206, 248, 174, "POWER");
    x = 24 + i * 76;
    pips = inp(0x1B2 + i);
    for (k = 0; k < 8; k++) {
        ink(k < pips ? store_ink[i] : DIM);
        if (k < pips)
            fill(x, 326 - k * 13, 52, 10);
        else
            frame(x, 326 - k * 13, 52, 10);
    }
    gauge(x, 342, 52, inp(0x1B6 + i), store_ink[i]);
    ink(PLAIN);
    text(x + 14, 362, SMALL, stores[i]);
}

draw_hull()
{
    int shield, hull, n;
    unsigned fuel, tank;
    panel(260, 206, 248, 174, "SHIP");
    shield = inp(0x1C2);
    hull = inp(0x1C1) >= 2 ? inp(0x1C5) : 255;
    middle(322, 292);
    if (inp(0x1C3) & 4) {
        ink(RED);
        text(290, 364, SMALL, "NO SHIELD");
    } else {
        ink(DIM);
        ring(56);
        ink(shield > 128 ? BLUE : AMBER);
        if (shield > 3)
            for (n = 54; n < 58; n++)
                arc(n, 0, shield >= 255 ? 0 : shield << 8);
    }
    ink(hull > 170 ? GREEN : hull > 80 ? AMBER : RED);
    line(322, 252, 336, 276);
    line(336, 276, 336, 318);
    line(336, 318, 344, 332);
    line(344, 332, 300, 332);
    line(300, 332, 308, 318);
    line(308, 318, 308, 276);
    line(308, 276, 322, 252);
    ink(FAINT);
    text(394, 226, SMALL, "SHIELD");
    text(394, 262, SMALL, "HULL");
    text(394, 298, SMALL, "HEAT");
    ink(WHITE);
    text(394, 238, TALL, dec(shield * 100 / 255));
    ink(hull > 170 ? WHITE : hull > 80 ? AMBER : RED);
    text(394, 274, TALL, dec(hull * 100 / 255));
    n = inp(0x1D0) == 14 ? inp(0x1D2) : 0;
    ink(n > 99 ? RED : n > 70 ? AMBER : WHITE);
    text(394, 310, TALL, dec(n));
    ink(FAINT);
    for (n = 0; n < 3; n++)
        text(426, 238 + n * 36, TALL, "%");
    fuel = inpw(0x21C);
    tank = inpw(0x21E);
    if (inp(0x210) != 19 || tank == 0)
        return;
    text(394, 334, SMALL, "FUEL");
    text(426, 346, TALL, "%");
    while (tank > 640) {
        tank = tank / 2;
        fuel = fuel / 2;
    }
    n = fuel * 100 / tank;
    ink(n > 15 ? WHITE : RED);
    text(394, 346, TALL, dec(n));
}

tick()
{
    next_key();
    if (stage == 0) {
        title("SHIP", "");
        draw_weapon();
    } else if (stage == 1)
        draw_speed();
    else if (stage < 5)
        draw_power(stage - 2);
    else if (stage == 5)
        draw_hull();
    else if (stage == 6)
        show();
    stage++;
    if (stage >= 10)                    /* six pages a second are plenty */
        stage = 0;
}

main(argc, argv)
int argc;
char **argv;
{
    if (!starting(argc, argv, SIGN, SCREEN, "Bridge status$"))
        return 1;
    go_resident(SIGN, 0);
}
