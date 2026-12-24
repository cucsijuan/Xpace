/* glass.h - pages for a display card with a drawing processor, in Small-C
 *
 * The card (version 5) draws by itself, in sixteen colours, a list of what to
 * draw that the program leaves in its screen's memory: lines, boxes, letters,
 * circles, and whatever lies at an angle and a distance round a point, so the
 * program needs no sines. The screen's first word says where the list shown
 * starts. A page is made here, in near memory, a piece on each step; show()
 * copies it beside the one on the screen and changes the word, so nobody
 * sees it half made.
 *
 * Angles are 65536 to the turn, 0 up, clockwise, as the devices give bearings.
 */
#include "tsr.h"

#define LIST_CARD   5                   /* the card's version that takes lists */
#define PAGE_BYTES  2032
#define DEGREE      182

#define DIM         1                   /* the screens' colours */
#define FAINT       2
#define PLAIN       3
#define CYAN        4
#define WHITE       5
#define AMBER       6
#define RED         7
#define GREEN       8
#define BLUE        9
#define BAR         10                  /* dark grounds: the title, alarm, good, warning */
#define RED_GROUND  11
#define GREEN_GROUND 12
#define AMBER_GROUND 13

#define SMALL       0                   /* letters: 8 x 8, 8 x 16, 16 x 32 */
#define TALL        1
#define BIG         2

#define A_DOT       0                   /* marks */
#define A_DIAMOND   1
#define A_CIRCLE    2
#define A_CROSS     3
#define BRACKETS    4
#define A_SHIP      5

char page[PAGE_BYTES + 40];
char *pen;
int other;                              /* which half of the screen's memory is next */
char digits[8];

/* A screen of ours that takes lists: 1 if the ship has it */
open_glass(name)
char *name;
{
    if (!find_screen(name) || inp(DISPLAYS + 1) < LIST_CARD)
        return 0;
    poke(screen_seg, 0, 0);
    screen_mode(2);
    pen = page;
    return 1;
}

word(w)
int w;
{
    *pen++ = w;
    *pen++ = w >> 8;
}

/* Room for another command: past the page's end what comes is left out */
room(command)
int command;
{
    if (pen > page + PAGE_BYTES - 40)
        pen = page + PAGE_BYTES - 40;
    *pen++ = command;
}

letters(text)
char *text;
{
    int n;
    n = 0;
    while (*text && n < 30) {
        *pen++ = *text++;
        n++;
    }
    *pen++ = 0;
}

ink(colour)
int colour;
{
    room(1);
    *pen++ = colour;
}

four(command, a, b, c, d)
int command, a, b, c, d;
{
    room(command);
    word(a);
    word(b);
    word(c);
    word(d);
}

line(x1, y1, x2, y2)
int x1, y1, x2, y2;
{
    four(2, x1, y1, x2, y2);
}

frame(x, y, w, h)
int x, y, w, h;
{
    four(3, x, y, w, h);
}

fill(x, y, w, h)
int x, y, w, h;
{
    if (w > 0)
        four(4, x, y, w, h);
}

text(x, y, size, what)
int x, y, size;
char *what;
{
    room(5);
    word(x);
    word(y);
    *pen++ = size;
    letters(what);
}

/* Ending at x */
text_to(x, y, size, what)
int x, y, size;
char *what;
{
    text(x - strlen(what) * (size == BIG ? 16 : 8), y, size, what);
}

/* What the next ones are drawn round */
middle(x, y)
int x, y;
{
    room(7);
    word(x);
    word(y);
}

three(command, a, b, c)
int command, a, b, c;
{
    room(command);
    word(a);
    word(b);
    word(c);
}

ring(r)
int r;
{
    three(9, r, 0, 0);
}

ray(angle, from, to)
int angle, from, to;
{
    three(8, angle, from, to);
}

arc(r, from, to)
int r, from, to;
{
    three(9, r, from, to);
}

wedge(r, from, to)
int r, from, to;
{
    three(10, r, from, to);
}

mark(angle, r, kind)
int angle, r, kind;
{
    room(11);
    word(angle);
    word(r);
    *pen++ = kind;
}

/* Small letters dx, dy from the point at an angle and a distance */
tag(angle, r, dx, dy, what)
int angle, r, dx, dy;
char *what;
{
    room(12);
    word(angle);
    word(r);
    *pen++ = dx;
    *pen++ = dy;
    letters(what);
}

/* The page on the screen, and a new one started */
show()
{
    unsigned at;
    *pen++ = 0;
    at = other ? 16 : 16 + PAGE_BYTES;
    far_copy(screen_seg, at, getds(), page, pen - page);
    poke(screen_seg, 0, at);
    other = !other;
    pen = page;
}

/* The screen dark again */
close_glass()
{
    poke(screen_seg, 0, 0);
    screen_mode(0);
}

/* A number in words of its own: the next one takes their place */
char *dec(n)
unsigned n;
{
    char *p;
    p = digits + 7;
    *p = 0;
    do {
        *--p = '0' + n % 10;
        n = n / 10;
    } while (n);
    return p;
}

/* Tenths: 92 is 9.2 */
char *tenths(n)
unsigned n;
{
    char *p;
    p = digits + 7;
    *p = 0;
    *--p = '0' + n % 10;
    *--p = '.';
    n = n / 10;
    do {
        *--p = '0' + n % 10;
        n = n / 10;
    } while (n);
    return p;
}

/* A bearing in degrees, three figures */
char *bearing(angle)
unsigned angle;
{
    unsigned n;
    int i;
    n = angle / DEGREE;
    if (n >= 360)
        n = n - 360;
    digits[3] = 0;
    for (i = 2; i >= 0; i--) {
        digits[i] = '0' + n % 10;
        n = n / 10;
    }
    return digits;
}

/* How far apart two angles are, without the sign */
unsigned apart(a, b)
unsigned a, b;
{
    a = a - b;
    return a > 32767 ? 0 - a : a;
}

title(name, right)
char *name, *right;
{
    ink(BAR);
    fill(0, 0, 512, 20);
    ink(CYAN);
    text(6, 2, TALL, name);
    ink(PLAIN);
    text_to(506, 2, TALL, right);
}

/* A box with its name on the edge */
panel(x, y, w, h, name)
int x, y, w, h;
char *name;
{
    ink(DIM);
    frame(x, y, w, h);
    ink(FAINT);
    text(x + 6, y + 5, SMALL, name);
}

/* What every page does with OFF and on starting: 1 to go on */
starting(argc, argv, sign, screen, name)
int argc;
char **argv, *sign, *screen, *name;
{
    unsigned seg;
    seg = find_resident(sign);
    if (argc > 1 && (argv[1][0] == 'O' || argv[1][0] == 'o')) {
        say(name);
        if (seg == 0) {
            say(" is not resident.\r\n$");
            return 0;
        }
        unlink(seg);
        if (find_screen(screen))
            close_glass();
        free_program(seg);
        say(" removed.\r\n$");
        return 0;
    }
    if (seg) {
        say(name);
        say(" is already resident.\r\n$");
        return 0;
    }
    if (!open_glass(screen)) {
        say(name);
        say(": the ship has no screen for it.\r\n$");
        return 0;
    }
    say(name);
    say(" resident.\r\n$");
    return 1;
}
