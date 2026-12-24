/* fleet.c - StubCorp Fleet 1.0 (FLEET.COM)
 *
 *   FLEET       aboard a ship: stays resident, an application of the desktop
 *   FLEET OFF   takes it out of memory
 *   FLEET       on a station's terminal (no display card): runs on its screen
 *
 * The ships and people that work for you, as they were last heard: the list,
 * a page for each ship with the orders it can be given, the map of each
 * sector, the people and the news. The same program and the same four keys on
 * both: UP, DOWN, SELECT and BACK; on a keyboard the arrows, Enter and Esc.
 *
 * The fleet card (16 ports at 250h): +0 type 23  +2 status (bit 0 answered,
 * 1 waiting, 2 a station's, 3 the radio is off)  +3 counts answers  +4 write,
 * a command: 1 look, 2 orders in +6 for the ship in +5 with the place in +7,
 * 3 the person in +8 aboard the ship in +5, 4 that ship's pilot off, 5 let
 * the person in +8 go, 6 keep back +10 times 500 credits more, 7 copy the
 * diskette for the crews  +12 segment and +14 offset of its window, laid out
 * as the defines below say.
 *
 * It draws one row, or one piece of the map, a step.
 *
 * Build: SMALLC FLEET.C
 */
#include <conio.h>
#include "tsr.h"
#include "small.h"
#include "flticon.h"

#define SCREEN      "COMMS "
#define SIGN        "XPFT10"
#define MARK        'L'
#define CARD        0x250
#define TYPE_FLEET  23
#define ANSWERED    1
#define WAITING     2
#define STATION     4
#define NO_RADIO    8

#define LOOK        1
#define ORDER       2
#define ABOARD      3
#define PILOT_OFF   4
#define LET_GO      5
#define KEEP_BACK   6
#define DISKETTE    7

/* The window */
#define SHIPS       0
#define HANDS       1
#define PLACES      2
#define NOTICES     3
#define SECTORS     4
#define SECTOR      5
#define FLAGS       6
#define SAID        7
#define CREDITS     16
#define PAYROLL     28
#define KEPT        40
#define OWN_X       56
#define OWN_Z       60
#define MESSAGE     88
#define SECTOR_NAMES 160
#define SHIPS_AT    0x100
#define SHIP_SIZE   96
#define HANDS_AT    0xA00
#define HAND_SIZE   48
#define PLACES_AT   0x1000
#define PLACE_SIZE  32
#define NEWS_AT     0x1600
#define NEWS_SIZE   128
#define MOST_SHIPS  24
#define NONE        255

/* A ship */
#define S_MODEL     8
#define S_PILOT     24
#define S_BITS      44
#define S_PHASE     45
#define S_SECTOR    46
#define S_PLACE     47
#define S_ORDERS    48
#define S_ORDERS_AT 49
#define S_HULL      50
#define S_CARGO     52
#define S_X         54
#define S_Z         58
#define S_AGE       60
#define S_GOOD      62
#define S_EARNED    74
#define S_TELLING   84

/* A place */
#define P_NAME      8
#define P_KIND      24
#define P_SECTOR    25
#define P_X         26
#define P_Z         30
#define IS_STATION  1
#define IS_GATE     2

/* Pages */
#define LIST        0
#define SHIP        1
#define MAP         2
#define CREW        3
#define PERSON      4
#define NEWS        5

/* What is on the list after the ships */
#define TO_MAP      0
#define TO_CREW     1
#define TO_NEWS     2
#define TO_KEPT     3
#define TO_DISKETTE 4

/* A ship's options: 1 to 4 are the orders */
#define OPT_MAP     5
#define OPT_OFF     6
#define OPT_ABOARD  7
#define MOST_OPTS   16

#define ATTR_LABEL  0x03
#define ATTR_VALUE  0x0F
#define ATTR_TITLE  0x1F
#define ATTR_GOOD   0x0A
#define ATTR_WARN   0x0C
#define ATTR_CHOSEN 0x70

#define LOOK_TICKS  90                  /* the BIOS clock's: 18 a second */
#define SAID_TICKS  90

/* Marks on the map, 8 x 8 */
char mark_station[] = { 0, 126, 126, 102, 102, 126, 126, 0 };
char mark_gate[]    = { 60, 66, 129, 129, 129, 129, 66, 60 };
char mark_beacon[]  = { 0, 16, 16, 124, 16, 16, 0, 0 };
char mark_own[]     = { 24, 24, 24, 231, 231, 24, 24, 24 };
char mark_ship[]    = { 0, 16, 56, 56, 124, 254, 0, 0 };
char corners[]      = { 192, 128, 0, 0, 0, 0, 128, 192 };
char corners_r[]    = { 6, 2, 0, 0, 0, 0, 2, 6 };

char keep_at[] = { 0x3F, 0xCF, 0xF3, 0xFC };
char ink_at[4];
char pc_inks[] = { 0, 3, 9, 15 };

int pc;                                 /* on a station's terminal: its own screen and keyboard */
int alone;                              /* no desktop: the screen is always ours */
int open;
int cols;
int rows;
unsigned win_seg;
unsigned win;
char line[160];                         /* the row being made */

int page;
int row;                                /* the next row to draw */
int cursor;                             /* on the list, the people, the options, the news */
int top;                                /* the first of them on the screen */
int list_cursor;                        /* where the list was left */
int ship;                               /* the ship and the person whose page it is */
char ship_sign[8];
int hand;
int sure;                               /* SELECT once more lets them go */
int keeping;                            /* UP and DOWN change what is kept back */
int opts[MOST_OPTS];
int opt_arg[MOST_OPTS];
int opt_count;
int changes;                            /* answers seen */
int messages;
int saying;
int said_at;
int looked_at;
int news_n;                             /* where the news is, drawing them */
int news_off;

int width;                              /* the map */
int height;
int stage;
int sector;
int item;                               /* chosen on it: a ship, or the ships' count and a place */
int picking;                            /* orders waiting for a place */
int map_from;                           /* the page it was opened on */
int centre_x;
int centre_y;
int radius;
unsigned extent;
int turn;                               /* the ship looked at next */
int ships_known;
int drawn[MOST_SHIPS];
int drawn_x[MOST_SHIPS];
int drawn_y[MOST_SHIPS];
int box;
int box_x;
int box_y;
int foot;                               /* lines of the foot left to write */
char queue[44];                         /* letters left to write, at */
char *text;
int text_x;
int text_y;
int text_ink;

/* a times b over c, with room in the middle */
scaled(a, b, c)
int a, b, c;
{
#asm
    mov ax, [bp+4]
    imul word [bp+6]
    idiv word [bp+8]
#endasm
}

now()
{
    return peek(0x40, 0x6C);
}

byte(off)
unsigned off;
{
    return peekb(win_seg, win + off);
}

word(off)
unsigned off;
{
    return peek(win_seg, win + off);
}

unsigned ship_at(n)
int n;
{
    return SHIPS_AT + n * SHIP_SIZE;
}

unsigned hand_at(n)
int n;
{
    return HANDS_AT + n * HAND_SIZE;
}

unsigned place_at(n)
int n;
{
    return PLACES_AT + n * PLACE_SIZE;
}

command(c)
int c;
{
    outp(CARD + 4, c);
    looked_at = now();                  /* its answer is as good as a look, and one a step */
}

/* ---------- a row of text ---------- */

put(col, words, attr)
int col, attr;
char *words;
{
    while (*words && col < cols) {
        line[col * 2] = *words;
        line[col * 2 + 1] = attr;
        words++;
        col++;
    }
    return col;
}

/* Words from the window, at most n */
put_win(col, off, n, attr)
int col, n, attr;
unsigned off;
{
    int c;
    while (n && col < cols && (c = byte(off))) {
        line[col * 2] = c;
        line[col * 2 + 1] = attr;
        off++;
        col++;
        n--;
    }
    return col;
}

put_number(col, n, attr)
int col, attr;
unsigned n;
{
    char digits[6];
    int i;
    i = 5;
    digits[5] = 0;
    do {
        i--;
        digits[i] = '0' + n % 10;
        n = n / 10;
    } while (n && i);
    return put(col, digits + i, attr);
}

/* A row's background: an attribute all along */
wash(attr)
int attr;
{
    int i;
    for (i = 0; i < cols; i++) {
        line[i * 2] = ' ';
        line[i * 2 + 1] = attr;
    }
}

show_line(r)
int r;
{
    far_copy(screen_seg, r * cols * 2, getds(), line, cols * 2);
}

/* How long ago, from seconds */
put_age(col, seconds, attr)
int col, attr;
unsigned seconds;
{
    if (seconds < 60)
        return put(col, "NOW", attr);
    if (seconds < 3600) {
        col = put_number(col, seconds / 60, attr);
        return put(col, " MIN", attr);
    }
    col = put_number(col, seconds / 3600, attr);
    return put(col, " H", attr);
}

/* A place's callsign */
put_place(col, n, attr)
int col, n, attr;
{
    if (n == NONE)
        return put(col, "?", attr);
    return put_win(col, place_at(n), 8, attr);
}

/* Orders, with where; a long name if there is room */
put_orders(col, orders, place, attr)
int col, orders, place, attr;
{
    if (orders == 1)
        return put(col, "STAY PUT", attr);
    if (orders == 2)
        return put(col, "TRADE ANYWHERE", attr);
    if (orders == 0)
        return put(col, "STATION'S FLEET", attr);
    col = put(col, orders == 3 ? "TRADE FOR " : "GO TO ", attr);
    return put_place(col, place, attr);
}

put_cargo(col, at, attr)
int col, attr;
unsigned at;
{
    if (word(at + S_CARGO) == 0)
        return put(col, "EMPTY", attr);
    col = put_number(col, word(at + S_CARGO), attr);
    col = put(col, " T ", attr);
    return put_win(col, at + S_GOOD, 12, attr);
}

/* What a ship is doing */
put_doing(col, at, attr)
int col, attr;
unsigned at;
{
    int phase;
    phase = byte(at + S_PHASE);
    if (phase == 4)
        return put(col, "IN A FIGHT", ATTR_WARN);
    col = put(col, phase == 0 ? "AT " : phase == 1 ? "TO " : phase == 2 ? "WAITS AT " : "LANDS AT ", attr);
    return put_place(col, byte(at + S_PLACE), attr);
}

/* ---------- the pages ---------- */

title(words)
char *words;
{
    wash(ATTR_TITLE);
    return put(1, words, ATTR_TITLE);
}

/* The last row a page may use: the two under it are for messages and help */
last()
{
    return rows - 3;
}

/* Things on the list */
list_count()
{
    return byte(SHIPS) + (pc ? 5 : 4);
}

draw_list(r)
int r;
{
    int n, col, attr, chosen;
    unsigned at;
    if (r == 0) {
        col = title("FLEET 1.0");
        if (pc) {
            col = put(24, "CREDITS ", ATTR_TITLE);
            put_win(col, CREDITS, 12, ATTR_TITLE);
            col = 48;
        } else
            col = 14;
        col = put(col, "PAY ", ATTR_TITLE);
        col = put_win(col, PAYROLL, 12, ATTR_TITLE);
        put(col, " AN HOUR", ATTR_TITLE);
        return;
    }
    n = top + r - 1;
    if (n >= list_count())
        return;
    chosen = n == cursor;
    attr = chosen ? ATTR_CHOSEN : ATTR_LABEL;
    wash(attr);
    if (n < byte(SHIPS)) {
        at = ship_at(n);
        put_win(1, at, 8, chosen ? attr : ATTR_VALUE);
        if (byte(at + S_PILOT) == 0)
            put(10, "NO PILOT", chosen ? attr : ATTR_WARN);
        else
            put_doing(10, at, attr);
        put_age(pc ? 32 : 25, word(at + S_AGE), attr);
        if (pc) {
            put_win(40, at + S_PILOT, 16, attr);
            put_cargo(58, at, attr);
        } else if (byte(at + S_BITS) & 4)
            put(31, "*", attr);
        return;
    }
    n = n - byte(SHIPS);
    if (n == TO_MAP)
        put(1, "MAP", attr);
    else if (n == TO_CREW) {
        col = put(1, "PEOPLE ", attr);
        put_number(col, byte(HANDS), attr);
    } else if (n == TO_NEWS) {
        col = put(1, "NEWS ", attr);
        put_number(col, byte(NOTICES), attr);
    } else if (n == TO_KEPT) {
        col = put(1, keeping ? "KEEP BACK < " : "KEEP BACK ", attr);
        col = put_win(col, KEPT, 12, attr);
        put(col, keeping ? " CR >" : " CR", attr);
    } else {
        col = put(1, "GIVE THE CREWS MY DISKETTE", attr);
        if (byte(FLAGS) & 2)
            put(col, "  (THEY HAVE ONE)", attr);
    }
}

option(code, arg)
int code, arg;
{
    if (opt_count < MOST_OPTS) {
        opts[opt_count] = code;
        opt_arg[opt_count] = arg;
        opt_count++;
    }
}

/* What can be done with the ship now */
options()
{
    int i, bits;
    bits = byte(ship_at(ship) + S_BITS);
    opt_count = 0;
    if (bits & 1)
        for (i = 1; i <= 4; i++)
            option(i, 0);
    option(OPT_MAP, 0);
    if ((bits & 3) == 3) {
        if (byte(ship_at(ship) + S_PILOT))
            option(OPT_OFF, 0);
        else
            for (i = 0; i < byte(HANDS); i++)
                if (byte(hand_at(i) + 30) & 1)
                    option(OPT_ABOARD, i);
    }
    if (page == SHIP && cursor >= opt_count)
        cursor = opt_count - 1;
}

#define OPTS_ROW 6

draw_ship(r)
int r;
{
    int n, col, attr;
    unsigned at;
    at = ship_at(ship);
    if (r == 0) {
        wash(ATTR_TITLE);
        put_win(1, at, 8, ATTR_TITLE);
        put_win(11, at + S_MODEL, 16, ATTR_TITLE);
    } else if (r == 1) {
        put(1, "PILOT", ATTR_LABEL);
        if (byte(at + S_PILOT))
            put_win(8, at + S_PILOT, 20, ATTR_VALUE);
        else
            put(8, "NOBODY", ATTR_WARN);
    } else if (r == 2) {
        put_doing(1, at, ATTR_VALUE);
        col = put(22, "HULL ", ATTR_LABEL);
        put_number(col, byte(at + S_HULL), byte(at + S_HULL) < 70 ? ATTR_WARN : ATTR_VALUE);
    } else if (r == 3) {
        put_cargo(1, at, ATTR_VALUE);
        if (byte(at + S_BITS) & 1) {
            col = put(18, "MADE ", ATTR_LABEL);
            put_win(col, at + S_EARNED, 10, ATTR_VALUE);
        }
    } else if (r == 4) {
        col = put(1, "HEARD ", ATTR_LABEL);
        put_age(col, word(at + S_AGE), ATTR_VALUE);
        if (byte(at + S_BITS) & 4) {
            col = put(15, "TOLD IN ", ATTR_LABEL);
            put_age(col, word(at + S_TELLING), ATTR_GOOD);
        }
    } else if (r >= OPTS_ROW) {
        n = top + r - OPTS_ROW;
        if (n >= opt_count)
            return;
        attr = n == cursor ? ATTR_CHOSEN : ATTR_LABEL;
        wash(attr);
        if (opts[n] <= 4) {
            if (opts[n] == byte(at + S_ORDERS)) {
                put(1, ">", attr);
                put_orders(3, opts[n], byte(at + S_ORDERS_AT), attr);
            } else
                put(3, opts[n] == 1 ? "STAY PUT" : opts[n] == 2 ? "TRADE ANYWHERE" : opts[n] == 3 ? "TRADE FOR..." : "GO TO...", attr);
        } else if (opts[n] == OPT_MAP)
            put(3, "SHOW IT ON THE MAP", attr);
        else if (opts[n] == OPT_OFF)
            put(3, "TAKE THE PILOT OFF", attr);
        else {
            col = put_win(3, hand_at(opt_arg[n]), 20, attr);
            put(col, " ABOARD", attr);
        }
    }
}

/* Where someone is */
put_where(col, at, attr)
int col, attr;
unsigned at;
{
    if (byte(at + 28) != NONE) {
        col = put(col, "IN ", attr);
        return put_win(col, ship_at(byte(at + 28)), 8, attr);
    }
    col = put(col, "AT ", attr);
    return put_place(col, byte(at + 29), attr);
}

draw_crew(r)
int r;
{
    int n, attr, col;
    unsigned at;
    if (r == 0) {
        title("PEOPLE");
        return;
    }
    n = top + r - 1;
    if (n >= byte(HANDS)) {
        if (r == 1)
            put(1, "NOBODY WORKS FOR YOU", ATTR_LABEL);
        return;
    }
    at = hand_at(n);
    attr = n == cursor ? ATTR_CHOSEN : ATTR_LABEL;
    wash(attr);
    put_win(1, at, pc ? 20 : 18, n == cursor ? attr : ATTR_VALUE);
    put_where(pc ? 24 : 20, at, attr);
    if (pc) {
        col = put_number(40, word(at + 24), attr);
        put(col, " CR AN HOUR", attr);
    }
}

draw_person(r)
int r;
{
    int i, col, level;
    unsigned at;
    at = hand_at(hand);
    if (r == 0) {
        wash(ATTR_TITLE);
        put_win(1, at, 20, ATTR_TITLE);
    } else if (r == 1)
        put_win(1, at + 32, 16, ATTR_VALUE);
    else if (r <= 5) {
        put(1, r == 2 ? "PILOTING" : r == 3 ? "COMBAT" : r == 4 ? "ENGINEERING" : "TRADING", ATTR_LABEL);
        level = byte(at + 18 + r);
        col = put_number(13, level, ATTR_VALUE);
        for (i = 0; i < 10; i++)
            put(18 + i, i * 10 < level ? "=" : ".", ATTR_GOOD);
    } else if (r == 6) {
        put(1, "EARNS", ATTR_LABEL);
        col = put_number(13, word(at + 24), ATTR_VALUE);
        put(col, " AN HOUR", ATTR_LABEL);
    } else if (r == 7) {
        put_where(1, at, ATTR_VALUE);
        if (word(at + 26)) {
            col = put(16, "OWED ", ATTR_WARN);
            put_number(col, word(at + 26), ATTR_WARN);
        }
    } else if (r == 9) {
        wash(ATTR_CHOSEN);
        put(1, sure ? "SURE? SELECT LETS THEM GO" : "LET THEM GO", ATTR_CHOSEN);
    }
}

/* Drawn in order, each row from where the last one ended */
draw_news(r)
int r;
{
    int i, end, c, minutes, col;
    unsigned at;
    if (r == 0) {
        title("NEWS");
        news_n = cursor;
        news_off = -1;
        return;
    }
    if (news_n >= byte(NOTICES)) {
        if (r == 1)
            put(1, "NOTHING NEW", ATTR_LABEL);
        return;
    }
    at = NEWS_AT + news_n * NEWS_SIZE;
    if (news_off < 0) {
        minutes = word(at);
        if (minutes == 0)
            put(1, "JUST NOW", ATTR_LABEL);
        else {
            col = put_number(1, minutes < 60 ? minutes : minutes / 60, ATTR_LABEL);
            put(col, minutes < 60 ? " MIN AGO" : " H AGO", ATTR_LABEL);
        }
        news_off = 2;
        return;
    }
    /* As many whole words as fit */
    end = 0;
    for (i = 0; i <= cols - 2; i++) {
        c = byte(at + news_off + i);
        if (c == 0 || c == ' ')
            end = i;
        if (c == 0)
            break;
    }
    if (end == 0)
        end = cols - 2;
    put_win(1, at + news_off, end, ATTR_VALUE);
    if (byte(at + news_off + end) == 0) {
        news_n++;
        news_off = -1;
    } else
        news_off = news_off + end + 1;
}

/* The two rows at the bottom: what was answered, or what the keys do */
draw_foot(r)
int r;
{
    int s;
    s = inp(CARD + 2);
    if (s & NO_RADIO) {
        if (r == rows - 1)
            put(1, "THE RADIO IS OFF", ATTR_WARN);
    } else if (!(s & ANSWERED)) {
        if (r == rows - 1)
            put(1, "CALLING...", ATTR_LABEL);
    } else if (saying) {
        if (r == rows - 2)
            put_win(1, MESSAGE, cols - 2, ATTR_GOOD);
        else if (!pc)
            put_win(1, MESSAGE + cols - 2, cols - 2, ATTR_GOOD);
    } else if (r == rows - 1) {
        if (page == LIST)
            put(1, keeping ? "UP DOWN: CHANGE  SELECT: DONE" : pc ? "ARROWS MOVE   ENTER OPENS" : alone ? "SELECT: OPEN" : "SELECT: OPEN  BACK: DESK", ATTR_LABEL);
        else if (page == NEWS)
            put(1, pc ? "ESC GOES BACK" : "UP DOWN: MORE  BACK: LIST", ATTR_LABEL);
        else
            put(1, pc ? "ENTER CHOOSES   ESC GOES BACK" : "SELECT: CHOOSE  BACK: BACK", ATTR_LABEL);
    }
}

/* The things on the page the cursor goes over, and how many fit */
page_count()
{
    if (page == LIST)
        return list_count();
    if (page == SHIP)
        return opt_count;
    if (page == CREW)
        return byte(HANDS);
    if (page == NEWS)
        return byte(NOTICES);
    return 0;
}

page_fits()
{
    return page == SHIP ? last() - OPTS_ROW + 1 : last();
}

draw_row(r)
int r;
{
    wash(ATTR_LABEL);
    if (r > last())
        draw_foot(r);
    else if (r > 0 && !(inp(CARD + 2) & ANSWERED))
        ;
    else if (page == LIST)
        draw_list(r);
    else if (page == SHIP)
        draw_ship(r);
    else if (page == CREW)
        draw_crew(r);
    else if (page == PERSON)
        draw_person(r);
    else
        draw_news(r);
    show_line(r);
}

/* Keeps the cursor on the page and in sight */
in_sight()
{
    int n;
    n = page_count();
    if (cursor >= n)
        cursor = n ? n - 1 : 0;
    if (page == NEWS)
        return;
    if (cursor < top)
        top = cursor;
    if (cursor >= top + page_fits())
        top = cursor - page_fits() + 1;
}

go_page(to)
int to;
{
    if (page == LIST)
        list_cursor = cursor;
    page = to;
    cursor = to == LIST ? list_cursor : 0;
    top = 0;
    sure = 0;
    keeping = 0;
    if (to == SHIP)
        options();
    in_sight();
    row = 0;
}

/* ---------- the map ---------- */

graphics(on)
int on;
{
    struct REGS in, out;
    if (pc) {
        in.ax = on ? 0x13 : 3;
        int86(0x10, &in, &out);
        screen_seg = on ? 0xA000 : 0xB800;
    } else
        screen_mode(on);
}

/* A mark or a letter of 8 rows, over what is there; or turning its pixels over, so the same again takes it off */
far_stamp(seg, off, pos, shape, turned)
unsigned seg, off, pos;
char *shape;
int turned;
{
#asm
    push es
    push si
    push di
    mov es, [bp+4]
    mov di, [bp+6]
    mov si, [bp+10]
    mov dl, 8
.stamp_row:
    lodsb
    mov ah, al
    push di
    mov cl, [bp+8]
.stamp_pixel:
    test ah, ah
    jz .stamp_next
    shl ah, 1
    jnc .stamp_on
    mov bl, cl
    xor bh, bh
    mov dh, [_ink_at-__dbase+bx]
    cmp word [bp+12], 0
    jne .stamp_turn
    mov ch, [es:di]
    and ch, [_keep_at-__dbase+bx]
    or dh, ch
    mov [es:di], dh
    jmp .stamp_on
.stamp_turn:
    xor [es:di], dh
.stamp_on:
    inc cl
    cmp cl, 4
    jne .stamp_pixel
    xor cl, cl
    inc di
    jmp .stamp_pixel
.stamp_next:
    pop di
    add di, 64
    dec dl
    jnz .stamp_row
    pop di
    pop si
    pop es
#endasm
}

stamp(x, y, shape, ink, turned)
int x, y, ink, turned;
char *shape;
{
    int r, i, bits;
    unsigned off;
    if (!pc) {
        ink_at[0] = ink << 6;
        ink_at[1] = ink << 4;
        ink_at[2] = ink << 2;
        ink_at[3] = ink;
        far_stamp(screen_seg, (y << 6) + (x >> 2), x & 3, shape, turned);
        return;
    }
    ink = pc_inks[ink];
    for (r = 0; r < 8; r++) {
        off = (y + r) * 320 + x;
        bits = shape[r] & 255;
        for (i = 0; bits & 255; i++) {
            if (bits & 128)
                pokeb(screen_seg, off + i, turned ? peekb(screen_seg, off + i) ^ ink : ink);
            bits = bits << 1;
        }
    }
}

/* Rows of the map's picture to black */
blank(y, count)
int y, count;
{
    if (pc)
        far_fill(screen_seg, y * 320, 0, count * 160);
    else
        far_fill(screen_seg, y << 6, 0, count << 5);
}

/* Words made in the row buffer, to write on the map a letter at a time */
write_at(x, y, ink)
int x, y, ink;
{
    int i;
    for (i = 0; i < 42 && i < cols && line[i * 2]; i++)
        queue[i] = line[i * 2];
    while (i && queue[i - 1] == ' ')
        i--;
    queue[i] = 0;
    text = queue;
    text_x = x;
    text_y = y;
    text_ink = ink;
}

clear_line()
{
    int i;
    for (i = 0; i < cols * 2; i++)
        line[i] = 0;
}

map_x(x)
int x;
{
    return centre_x + scaled(x, radius, extent) - 4;
}

map_y(z)
int z;
{
    return centre_y + scaled(z, radius, extent) - 4;
}

/* The sector fits: the farthest thing in it is at the edge */
measure()
{
    int i, v, k, far;
    unsigned at;
    far = 100;
    for (i = 0; i < byte(PLACES); i++) {
        at = place_at(i);
        if (byte(at + P_SECTOR) != sector)
            continue;
        for (k = P_X; k <= P_Z; k = k + 4) {
            v = word(at + k);
            if (v < 0)
                v = -v;
            if (v > far)
                far = v;
        }
    }
    extent = far;
}

open_sector(n)
int n;
{
    int i;
    sector = n;
    measure();
    stage = 0;
    text = 0;
    box = 0;
    turn = 0;
    foot = 0;
    for (i = 0; i < MOST_SHIPS; i++)
        drawn[i] = 0;
}

item_sector(n)
int n;
{
    if (n < byte(SHIPS))
        return byte(ship_at(n) + S_SECTOR);
    return byte(place_at(n - byte(SHIPS)) + P_SECTOR);
}

/* It can be chosen: picking a place, only stations */
can_choose(n)
int n;
{
    return !picking || n >= byte(SHIPS) && byte(place_at(n - byte(SHIPS)) + P_KIND) == IS_STATION;
}

/* The next thing of a sector from n, by one or back by one: -1 if there is none */
next_in(where, n, by)
int where, n, by;
{
    int count;
    count = byte(SHIPS) + byte(PLACES);
    n = n + by;
    while (n >= 0 && n < count) {
        if (item_sector(n) == where && can_choose(n))
            return n;
        n = n + by;
    }
    return -1;
}

/* The next one, in the next sector after the last of this */
step_item(by)
int by;
{
    int n, where, tries;
    n = next_in(sector, item, by);
    where = sector;
    for (tries = 0; n < 0 && tries < byte(SECTORS); tries++) {
        where = where + by;
        if (where < 0)
            where = byte(SECTORS) - 1;
        if (where >= byte(SECTORS))
            where = 0;
        n = next_in(where, by > 0 ? -1 : byte(SHIPS) + byte(PLACES), by);
    }
    if (n < 0)
        return;
    item = n;
    foot = 2;
    if (where != sector)
        open_sector(where);
}

/* chosen: what it starts on, or -1: something where we are */
open_map(orders, chosen)
int orders, chosen;
{
    int where;
    map_from = page;
    picking = orders;
    if (page == LIST)
        list_cursor = cursor;
    page = MAP;
    where = chosen >= 0 ? item_sector(chosen) : byte(SECTOR);
    if (where >= byte(SECTORS))
        where = 0;
    item = chosen;
    if (chosen < 0)
        item = next_in(where, -1, 1);
    if (item < 0) {
        item = 0;
        step_item(1);
        where = sector;
    }
    width = pc ? 320 : 256;
    height = pc ? 200 : 192;
    centre_x = width / 2;
    centre_y = height / 2 - 4;
    radius = height / 2 - 26;
    graphics(1);
    open_sector(where);
}

close_map()
{
    graphics(0);
    text = 0;
    go_page(map_from);
}

/* The map's fixed part, a piece a step: 1 when it is done */
ground()
{
    int n, y, kind, x;
    unsigned at;
    if (stage < 4) {
        blank(stage * (height / 4), height / 4);
    } else if (stage == 4) {
        far_fill(screen_seg, pc ? centre_y * 320 : centre_y << 6, pc ? 0x0008 : 0x4040, pc ? 160 : 32);
        for (y = 12; y < height - 24; y = y + 4)
            pokeb(screen_seg, pc ? y * 320 + centre_x : (y << 6) + (centre_x >> 2), pc ? 8 : 0x40);
    } else if (stage == 5) {
        clear_line();
        put_win(0, SECTOR_NAMES + sector * 16, 16, 0);
        write_at(4, 1, 3);
    } else if (stage == 6) {
        clear_line();
        if (picking)
            put(0, picking == 3 ? "TRADE FOR?" : "GO TO?", 0);
        write_at(width - 88, 1, 3);
        if (byte(SECTOR) == sector && (byte(FLAGS) & 4))
            stamp(map_x(word(OWN_X)), map_y(word(OWN_Z)), mark_own, 1, 0);
    } else {
        n = stage - 7;
        if (n >= byte(PLACES)) {
            foot = 2;
            return 1;
        }
        at = place_at(n);
        if (byte(at + P_SECTOR) == sector) {
            kind = byte(at + P_KIND);
            x = map_x(word(at + P_X));
            y = map_y(word(at + P_Z));
            stamp(x, y, kind == IS_STATION ? mark_station : kind == IS_GATE ? mark_gate : mark_beacon, kind == IS_STATION ? 3 : 1, 0);
            if (kind != 3) {
                clear_line();
                n = put_win(0, at, 8, 0);
                x = x + 10 + n * 8 > width ? x - 2 - n * 8 : x + 10;
                write_at(x, y, 1);
            }
        }
    }
    stage++;
    return 0;
}

/* The brackets round what is chosen */
brackets()
{
    stamp(box_x - 3, box_y - 3, corners, 3, 1);
    stamp(box_x + 4, box_y - 3, corners_r, 3, 1);
    stamp(box_x - 3, box_y + 3, corners, 3, 1);
    stamp(box_x + 4, box_y + 3, corners_r, 3, 1);
}

/* The foot's two lines: what is chosen, and where or what it is */
write_foot(second)
int second;
{
    int col;
    unsigned at;
    blank(height - (second ? 9 : 18), 8);
    clear_line();
    if (item < byte(SHIPS)) {
        at = ship_at(item);
        if (!second) {
            col = put_win(0, at, 8, 0);
            col = put(col, " ", 0);
            put_doing(col, at, 0);
        } else {
            col = put_cargo(0, at, 0);
            col = put(col, ", HEARD ", 0);
            put_age(col, word(at + S_AGE), 0);
        }
    } else {
        at = place_at(item - byte(SHIPS));
        put_win(0, second ? at + P_NAME : at, second ? 16 : 8, 0);
    }
    write_at(4, height - (second ? 9 : 18), second ? 1 : 3);
}

/* A ship where it was last heard: put, moved or taken off */
place_ship(n)
int n;
{
    int x, y, on;
    unsigned at;
    at = ship_at(n);
    on = n < byte(SHIPS) && byte(at + S_SECTOR) == sector;
    x = 0;
    y = 0;
    if (on) {
        x = map_x(word(at + S_X));
        y = map_y(word(at + S_Z));
        if (x < 0 || x > width - 8 || y < 10 || y > height - 28)
            on = 0;
    }
    if (on == drawn[n] && x == drawn_x[n] && y == drawn_y[n])
        return;
    if (drawn[n])
        stamp(drawn_x[n], drawn_y[n], mark_ship, 3, 1);
    drawn[n] = on;
    drawn_x[n] = x;
    drawn_y[n] = y;
    if (on)
        stamp(x, y, mark_ship, 3, 1);
}

place_box()
{
    int x, y;
    unsigned at;
    if (item < byte(SHIPS)) {
        at = ship_at(item);
        x = map_x(word(at + S_X));
        y = map_y(word(at + S_Z));
    } else {
        at = place_at(item - byte(SHIPS));
        x = map_x(word(at + P_X));
        y = map_y(word(at + P_Z));
    }
    if (box && x == box_x && y == box_y)
        return;
    if (box)
        brackets();
    box_x = x;
    box_y = y;
    box = x >= 3 && x < width - 12 && y >= 3 && y < height - 20;
    if (box)
        brackets();
}

draw_map()
{
    if (text && *text) {
        stamp(text_x, text_y, small + ((*text & 255) - 32) * 8, text_ink, 0);
        text_x = text_x + 8;
        text++;
        return;
    }
    if (stage < 7 + byte(PLACES) + 1) {
        if (ground())
            stage = 7 + byte(PLACES) + 1;
        return;
    }
    if (foot) {
        write_foot(foot == 1);
        foot--;
        return;
    }
    place_box();
    place_ship(turn);
    turn++;
    if (turn == MOST_SHIPS)
        turn = 0;
}

/* ---------- the keys ---------- */

/* Its callsign, to find it again when the list changes */
open_ship(n)
int n;
{
    int i;
    ship = n;
    for (i = 0; i < 8; i++)
        ship_sign[i] = byte(ship_at(n) + i);
    go_page(SHIP);
}

choose_ship()
{
    int code;
    code = opts[cursor];
    outp(CARD + 5, ship);
    if (code <= 2) {
        outp(CARD + 6, code);
        outp(CARD + 7, NONE);
        command(ORDER);
    } else if (code <= 4)
        open_map(code, -1);
    else if (code == OPT_MAP)
        open_map(0, ship);
    else if (code == OPT_OFF)
        command(PILOT_OFF);
    else {
        outp(CARD + 8, opt_arg[cursor]);
        command(ABOARD);
    }
}

choose_list()
{
    int n;
    if (cursor < byte(SHIPS)) {
        open_ship(cursor);
        return;
    }
    n = cursor - byte(SHIPS);
    if (n == TO_MAP)
        open_map(0, -1);
    else if (n == TO_CREW)
        go_page(CREW);
    else if (n == TO_NEWS)
        go_page(NEWS);
    else if (n == TO_KEPT)
        keeping = 1;
    else
        command(DISKETTE);
}

press_map(key)
int key;
{
    if (key == KEY_UP)
        step_item(-1);
    else if (key == KEY_DOWN)
        step_item(1);
    else if (key == KEY_BACK)
        close_map();
    else if (picking) {
        outp(CARD + 5, ship);
        outp(CARD + 6, picking);
        outp(CARD + 7, item - byte(SHIPS));
        command(ORDER);
        close_map();
    } else if (item < byte(SHIPS)) {
        graphics(0);
        text = 0;
        page = LIST;
        cursor = list_cursor;
        open_ship(item);
    }
}

press(key)
int key;
{
    if (page == MAP) {
        press_map(key);
        return;
    }
    if (!(inp(CARD + 2) & ANSWERED)) {
        if (key == KEY_BACK && !alone && !pc)
            give_to(0);
        return;
    }
    if (keeping) {
        if (key == KEY_UP || key == KEY_DOWN) {
            outpw(CARD + 10, key == KEY_UP ? 1 : -1);
            command(KEEP_BACK);
        } else
            keeping = 0;
    } else if (page == PERSON) {
        if (key == KEY_SELECT && sure) {
            outp(CARD + 8, hand);
            command(LET_GO);
            go_page(CREW);
        } else if (key == KEY_SELECT)
            sure = 1;
        else if (key == KEY_BACK && !sure)
            go_page(CREW);
        else
            sure = 0;
    } else if (key == KEY_UP) {
        if (cursor > 0)
            cursor--;
    } else if (key == KEY_DOWN) {
        if (cursor + 1 < page_count())
            cursor++;
    } else if (key == KEY_BACK) {
        if (page != LIST)
            go_page(LIST);
        else if (!alone && !pc)
            give_to(0);
    } else if (page == LIST)
        choose_list();
    else if (page == SHIP && opt_count)
        choose_ship();
    else if (page == CREW && byte(HANDS)) {
        hand = cursor;
        go_page(PERSON);
    }
    if (page != MAP) {
        in_sight();
        row = 0;
    }
}

/* A new answer: what was numbered may have moved */
changed()
{
    int i, k, was;
    was = ships_known;
    ships_known = byte(SHIPS);
    if (byte(SAID) != messages) {
        messages = byte(SAID);
        saying = 1;
        said_at = now();
    }
    if (page == MAP) {
        if (was != ships_known) {
            if (item >= was)
                item = item + ships_known - was;
            else if (item >= ships_known)
                item = ships_known;     /* the ship is gone: the first place */
        }
        if (stage > 6 && !foot)
            foot = 2;
    }
    if (page == SHIP || page == MAP && map_from == SHIP) {
        for (i = 0; i < ships_known; i++) {
            for (k = 0; k < 8 && byte(ship_at(i) + k) == (ship_sign[k] & 255); k++)
                ;
            if (k == 8)
                break;
        }
        if (i < ships_known) {
            ship = i;
            options();
        } else if (page == SHIP)
            go_page(LIST);
        else
            map_from = LIST;
    }
    if (page == PERSON && hand >= byte(HANDS))
        go_page(CREW);
    if (page != MAP)
        in_sight();
}

/* A step of the program: a key, and a piece of the picture */
work(key)
int key;
{
    if (key)
        press(key);
    else if (now() - looked_at >= LOOK_TICKS || now() - looked_at < 0)
        command(LOOK);
    if (saying && now() - said_at >= SAID_TICKS)
        saying = 0;
    if ((inp(CARD + 2) & ANSWERED) && inp(CARD + 3) != changes) {
        changes = inp(CARD + 3);
        changed();
    }
    if (page == MAP) {
        draw_map();
        return;
    }
    draw_row(row);
    row++;
    if (row == rows)
        row = 0;
}

start_page()
{
    page = LIST;
    keeping = 0;
    row = 0;
    in_sight();
    messages = byte(SAID);
    looked_at = now() - LOOK_TICKS;
}

/* ---------- aboard a ship ---------- */

tick()
{
    int key;
    key = next_key();
    if (owner() != MARK) {
        open = 0;
        return;
    }
    if (!open) {
        open = 1;
        screen_mode(0);
        start_page();
        return;
    }
    work(key);
}

/* ---------- on a station's terminal ---------- */

/* A key of the keyboard as one of the four */
typed()
{
    struct REGS in, out;
    int scan, c;
    if (!kbhit())
        return 0;
    in.ax = 0;
    int86(0x16, &in, &out);
    c = out.ax & 255;
    scan = (out.ax >> 8) & 255;
    if (c == 13 || scan == 0x4D)
        return KEY_SELECT;
    if (c == 27 || c == 8 || scan == 0x4B)
        return KEY_BACK;
    if (scan == 0x48)
        return KEY_UP;
    if (scan == 0x50)
        return KEY_DOWN;
    return 0;
}

terminal()
{
    pc = 1;
    cols = 80;
    rows = 25;
    graphics(0);
    start_page();
    for (;;)
        work(typed());
}

main(argc, argv)
int argc;
char **argv;
{
    unsigned seg;
    if (argc > 1 && (argv[1][0] == 'O' || argv[1][0] == 'o')) {
        seg = find_resident(SIGN);
        if (seg == 0) {
            say("Fleet is not resident.\r\n$");
            return 1;
        }
        leave_desk(MARK);
        if (find_screen(SCREEN) && owner() == MARK)
            give_to(0);
        find_resident(SIGN);
        unlink(seg);
        free_program(seg);
        say("Fleet removed.\r\n$");
        return 0;
    }
    if (inp(CARD) != TYPE_FLEET) {
        say("FLEET: there is no fleet card here.\r\n$");
        return 1;
    }
    win_seg = inpw(CARD + 12);
    win = inpw(CARD + 14);
    if (inp(CARD + 2) & STATION)
        terminal();
    if (find_resident(SIGN)) {
        say("Fleet is already resident.\r\n$");
        return 1;
    }
    if (!find_screen(SCREEN) || peekb(card_seg, entry + 7) != 32 || peekb(card_seg, entry + 8) < 12) {
        say("FLEET: the ship has no COMMS screen (32 x 12).\r\n$");
        return 1;
    }
    cols = 32;
    rows = 12;
    if (!join_desk(MARK, "Fleet", icon_fleet)) {
        alone = 1;
        give_to(MARK);
    }
    say("Fleet resident.\r\n$");
    go_resident(SIGN, 0);
}
