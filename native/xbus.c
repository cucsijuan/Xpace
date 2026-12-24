/*
 * xbus - the ship's expansion bus as one ISA card for pc86.
 *
 * A window of I/O ports (16 per device slot) backed by plain registers that
 * the game reads and writes between machine steps: the game puts sensor
 * values in, the program reads them with IN; the program writes commands
 * with OUT, the game picks them up. Every access is also flagged, so the
 * game can see what was read (an acknowledge) or written since it last
 * looked. One IRQ line serves the whole bus.
 *
 * No callbacks into the game: port accesses stay inside this DLL.
 */
#include <math.h>
#include <stdlib.h>
#include <string.h>
#include "pc.h"

#ifdef _WIN32
#  define XBUS_API __declspec(dllexport)
#else
#  define XBUS_API
#endif

#define XBUS_MAX_PORTS 512

typedef struct xbus {
    pc_card_t card;
    uint16_t base, size;
    int irq_line;
    int irq_pending;
    uint8_t regs[XBUS_MAX_PORTS];
    uint8_t read[XBUS_MAX_PORTS];       /* 1 once IN read the port */
    uint8_t written[XBUS_MAX_PORTS];    /* 1 once OUT wrote the port */
} xbus_t;

/* What a saved state holds: everything after the card header. */
#define XBUS_STATE_OFFSET offsetof(xbus_t, irq_pending)
#define XBUS_STATE_SIZE   (sizeof(xbus_t) - XBUS_STATE_OFFSET)

static int x_in(void *user, uint16_t port, uint8_t *value)
{
    xbus_t *x = (xbus_t *)user;
    uint16_t i = (uint16_t)(port - x->base);
    if (port < x->base || i >= x->size) return PC_PORT_NOT_MINE;
    *value = x->regs[i];
    x->read[i] = 1;
    return PC_PORT_HANDLED;
}

static int x_out(void *user, uint16_t port, uint8_t value)
{
    xbus_t *x = (xbus_t *)user;
    uint16_t i = (uint16_t)(port - x->base);
    if (port < x->base || i >= x->size) return PC_PORT_NOT_MINE;
    x->regs[i] = value;
    x->written[i] = 1;
    return PC_PORT_HANDLED;
}

static int x_take_irq(void *user)
{
    xbus_t *x = (xbus_t *)user;
    if (!x->irq_pending) return -1;
    x->irq_pending = 0;
    return x->irq_line;
}

static void x_power(void *user, int on)
{
    xbus_t *x = (xbus_t *)user;
    (void)on;
    x->irq_pending = 0;
}

static size_t x_state_size(void *user) { (void)user; return XBUS_STATE_SIZE; }

static size_t x_save_state(void *user, void *buf, size_t len)
{
    if (len < XBUS_STATE_SIZE) return 0;
    memcpy(buf, (uint8_t *)user + XBUS_STATE_OFFSET, XBUS_STATE_SIZE);
    return XBUS_STATE_SIZE;
}

static int x_load_state(void *user, const void *buf, size_t len)
{
    if (len != XBUS_STATE_SIZE) return -1;
    memcpy((uint8_t *)user + XBUS_STATE_OFFSET, buf, XBUS_STATE_SIZE);
    return 0;
}

/* Ports base .. base+size-1 (size up to 512), interrupts on IRQ irq_line (2-7). */
XBUS_API xbus_t *xbus_create(uint16_t base, uint16_t size, int irq_line)
{
    xbus_t *x;
    if (size == 0 || size > XBUS_MAX_PORTS || irq_line < 2 || irq_line > 7) return NULL;
    x = (xbus_t *)calloc(1, sizeof(xbus_t));
    if (!x) return NULL;
    x->base = base;
    x->size = size;
    x->irq_line = irq_line;
    x->card.name = "xbus";
    x->card.user = x;
    x->card.power = x_power;
    x->card.port_in = x_in;
    x->card.port_out = x_out;
    x->card.take_irq = x_take_irq;
    x->card.state_size = x_state_size;
    x->card.save_state = x_save_state;
    x->card.load_state = x_load_state;
    return x;
}

XBUS_API void       xbus_destroy(xbus_t *x) { free(x); }
XBUS_API pc_card_t *xbus_slot(xbus_t *x) { return &x->card; }

/* The registers and the access flags, size bytes each; the game reads and
 * writes them directly (and clears the flags it has seen). */
XBUS_API uint8_t *xbus_regs(xbus_t *x) { return x->regs; }
XBUS_API uint8_t *xbus_read_flags(xbus_t *x) { return x->read; }
XBUS_API uint8_t *xbus_written_flags(xbus_t *x) { return x->written; }

/* Asks for the bus's interrupt; the machine takes it on its next slice. */
XBUS_API void xbus_raise_irq(xbus_t *x) { x->irq_pending = 1; }

/* ---------- text displays ---------- */

#include "font_cp437.h"

static const uint8_t CGA[16][3] = {
    {0x00, 0x00, 0x00}, {0x00, 0x00, 0xAA}, {0x00, 0xAA, 0x00}, {0x00, 0xAA, 0xAA},
    {0xAA, 0x00, 0x00}, {0xAA, 0x00, 0xAA}, {0xAA, 0x55, 0x00}, {0xAA, 0xAA, 0xAA},
    {0x55, 0x55, 0x55}, {0x55, 0x55, 0xFF}, {0x55, 0xFF, 0x55}, {0x55, 0xFF, 0xFF},
    {0xFF, 0x55, 0x55}, {0xFF, 0x55, 0xFF}, {0xFF, 0xFF, 0x55}, {0xFF, 0xFF, 0xFF},
};

/* Character and attribute pairs, as in CGA text memory (cols x rows), to
 * RGB pixels with the 8x16 CP437 font: cols*8 x rows*16 x 3 bytes. */
XBUS_API void xbus_render_text(const uint8_t *cells, int cols, int rows, uint8_t *rgb)
{
    int row, col, y, x, width = cols * 8;
    for (row = 0; row < rows; row++)
        for (col = 0; col < cols; col++) {
            uint8_t ch = cells[(row * cols + col) * 2];
            uint8_t attr = cells[(row * cols + col) * 2 + 1];
            const uint8_t *fg = CGA[attr & 0x0F], *bg = CGA[(attr >> 4) & 0x07];
            for (y = 0; y < 16; y++) {
                uint8_t bits = vga_font_8x16[ch][y];
                uint8_t *p = rgb + (((size_t)row * 16 + y) * width + (size_t)col * 8) * 3;
                for (x = 0; x < 8; x++, p += 3) {
                    const uint8_t *c = (bits & (0x80 >> x)) ? fg : bg;
                    p[0] = c[0]; p[1] = c[1]; p[2] = c[2];
                }
            }
        }
}

/* ---------- graphics displays ---------- */

/* A graphics screen to RGB pixels (width x height x 3 bytes). Memory holds
 * 2 bits a pixel, four to a byte with the leftmost in the top bits, rows of
 * width/4 bytes. The phosphor keeps glowing after the beam leaves: each
 * channel of a pixel shows the brighter of what memory says now and its old
 * glow times fade (0-1). glow (width*height*3 floats) carries that from call
 * to call. palette is 4 RGB triples (0-1): what the dark tube shows, then
 * what the pixel values 1, 2 and 3 light. */
XBUS_API void xbus_render_graphics(const uint8_t *pixels, int width, int height,
                                   float *glow, float fade, const float *palette, uint8_t *rgb)
{
    int x, y, i;
    for (y = 0; y < height; y++)
        for (x = 0; x < width; x++) {
            uint8_t byte = pixels[y * (width / 4) + x / 4];
            int value = (byte >> ((3 - (x & 3)) * 2)) & 3;
            float *g = &glow[((size_t)y * width + x) * 3];
            uint8_t *p = rgb + ((size_t)y * width + x) * 3;
            for (i = 0; i < 3; i++) {
                float lit = value ? palette[value * 3 + i] : 0.0f;
                float v;
                g[i] = lit > g[i] * fade ? lit : g[i] * fade;
                v = (palette[i] + g[i]) * 255.0f;
                p[i] = (uint8_t)(v > 255.0f ? 255.0f : v);
            }
        }
}

/* ---------- drawing lists ---------- */

/* The better display card draws by itself: a program leaves it a list of
 * what to draw, and the card makes the picture, one palette colour (0-15) a
 * pixel. A list is commands of one byte and their arguments: words are 16
 * bits, little-endian, signed; angles 65536 to the turn, 0 up, clockwise;
 * a text ends with a 0.
 *
 *   0                          the end
 *   1  colour(b)               what follows is in it, 0 to 15
 *   2  x1 y1 x2 y2             a line
 *   3  x y w h                 a frame
 *   4  x y w h                 a filled box
 *   5  x y size(b) text        letters: size 0 8x8, 1 8x16, 2 16x32
 *   6  x y r                   a circle
 *   7  x y                     the middle of what the next ones draw round
 *   8  angle r1 r2             a line outward along an angle
 *   9  r angle1 angle2         an arc, clockwise from the first to the second
 *   10 r angle1 angle2         a wedge, filled
 *   11 angle r kind(b)         a mark: 0 a dot, 1 a diamond, 2 a circle,
 *                              3 a cross, 4 brackets, 5 a ship
 *   12 angle r dx(b) dy(b) text  8x8 letters that far from the point (signed)
 *
 * Anything else ends the list. Nothing is drawn outside the picture. */

typedef struct {
    uint8_t *px;
    int w, h;
    uint8_t ink;
} canvas_t;

static void dot(canvas_t *c, int x, int y)
{
    if (x >= 0 && y >= 0 && x < c->w && y < c->h)
        c->px[(size_t)y * c->w + x] = c->ink;
}

static void box_fill(canvas_t *c, int x, int y, int w, int h)
{
    int x1 = x + w, y1 = y + h;
    if (x < 0) x = 0;
    if (y < 0) y = 0;
    if (x1 > c->w) x1 = c->w;
    if (y1 > c->h) y1 = c->h;
    for (; y < y1 && x < x1; y++)
        memset(c->px + (size_t)y * c->w + x, c->ink, (size_t)(x1 - x));
}

static void line(canvas_t *c, int x0, int y0, int x1, int y1)
{
    int dx = abs(x1 - x0), sx = x0 < x1 ? 1 : -1, dy = -abs(y1 - y0), sy = y0 < y1 ? 1 : -1, e = dx + dy;
    for (;;) {
        int e2 = 2 * e;
        dot(c, x0, y0);
        if (x0 == x1 && y0 == y1)
            return;
        if (e2 >= dy) { e += dy; x0 += sx; }
        if (e2 <= dx) { e += dx; y0 += sy; }
    }
}

static void letters(canvas_t *c, int x, int y, int size, const uint8_t *text, int n)
{
    int i, r, b, scale = size == 2 ? 2 : 1, rows = size ? 16 : 8;
    for (i = 0; i < n; i++, x += 8 * scale)
        for (r = 0; r < rows; r++) {
            uint8_t bits = size ? vga_font_8x16[text[i]][r] : vga_font_8x8[text[i]][r];
            for (b = 0; b < 8; b++)
                if (bits & (0x80 >> b))
                    box_fill(c, x + b * scale, y + r * scale, scale, scale);
        }
}

static double turn(int a) { return (a & 0xFFFF) * (6.283185307179586 / 65536); }

static void polar(int cx, int cy, int a, int r, int *x, int *y)
{
    *x = cx + (int)lround(r * sin(turn(a)));
    *y = cy - (int)lround(r * cos(turn(a)));
}

/* An arc in short lines; a whole turn when both angles are the same */
static void arc(canvas_t *c, int cx, int cy, int r, int a1, int a2)
{
    int span = (a2 - a1) & 0xFFFF, steps, i, x0, y0, x1, y1;
    if (!span)
        span = 65536;
    if (r < 0 || r > 2000)
        return;
    steps = 2 + (int)((double)span / 65536 * (12 + r));
    polar(cx, cy, a1, r, &x0, &y0);
    for (i = 1; i <= steps; i++) {
        polar(cx, cy, a1 + (int)((double)span * i / steps), r, &x1, &y1);
        line(c, x0, y0, x1, y1);
        x0 = x1; y0 = y1;
    }
}

static void wedge(canvas_t *c, int cx, int cy, int r, int a1, int a2)
{
    int x, y, span = (a2 - a1) & 0xFFFF;
    if (r < 0 || r > 2000)
        return;
    for (y = -r; y <= r; y++)
        for (x = -r; x <= r; x++)
            if (x * x + y * y <= r * r &&
                (((int)(atan2(x, -y) * (65536 / 6.283185307179586)) - a1) & 0xFFFF) <= span)
                dot(c, cx + x, cy + y);
}

static void mark(canvas_t *c, int x, int y, int kind)
{
    int i;
    switch (kind) {
    case 1:
        for (i = 0; i < 2; i++) {
            line(c, x, y - 9 + i, x + 9 - i, y); line(c, x + 9 - i, y, x, y + 9 - i);
            line(c, x, y + 9 - i, x - 9 + i, y); line(c, x - 9 + i, y, x, y - 9 + i);
        }
        break;
    case 2: arc(c, x, y, 8, 0, 0); break;
    case 3: line(c, x - 5, y, x + 5, y); line(c, x, y - 5, x, y + 5); break;
    case 4:
        for (i = -1; i <= 1; i += 2) {
            line(c, x + 10 * i, y - 10, x + 5 * i, y - 10); line(c, x + 10 * i, y - 10, x + 10 * i, y - 5);
            line(c, x + 10 * i, y + 10, x + 5 * i, y + 10); line(c, x + 10 * i, y + 10, x + 10 * i, y + 5);
        }
        break;
    case 5:
        for (i = 0; i <= 10; i++)
            box_fill(c, x - i / 2, y - 6 + i, (i / 2) * 2 + 1, 1);
        break;
    default: box_fill(c, x - 3, y - 3, 7, 7); break;
    }
}

/* Draws a list (at most size bytes of it) on width x height pixels: rgb gets
 * the picture, pixels the colour numbers. palette is 16 RGB triples. Returns
 * how many bytes of the list it took. */
XBUS_API int xbus_render_list(const uint8_t *list, int size, int width, int height,
                              const uint8_t *palette, uint8_t *pixels, uint8_t *rgb)
{
    /* Bytes of arguments before any text, by command */
    static const int8_t args[13] = { 0, 1, 8, 8, 8, 5, 6, 4, 6, 6, 6, 5, 6 };
    canvas_t c;
    int at = 0, cx = width / 2, cy = height / 2, i, x, y;
    c.px = pixels; c.w = width; c.h = height; c.ink = 15;
    memset(pixels, 0, (size_t)width * height);
    while (at < size) {
        int op = list[at], n = 0;
        const uint8_t *p = list + at + 1;
        int16_t v[4] = { 0, 0, 0, 0 };
        if (op == 0 || op > 12 || at + 1 + args[op] > size)
            break;
        for (i = 0; i < 4 && i * 2 + 1 < args[op]; i++)
            v[i] = (int16_t)(p[i * 2] | p[i * 2 + 1] << 8);
        at += 1 + args[op];
        if (op == 5 || op == 12) {
            while (at + n < size && list[at + n])
                n++;
            if (at + n >= size)
                break;              /* no end to the text */
        }
        switch (op) {
        case 1: c.ink = p[0] & 15; break;
        case 2: line(&c, v[0], v[1], v[2], v[3]); break;
        case 3:
            box_fill(&c, v[0], v[1], v[2], 1); box_fill(&c, v[0], v[1] + v[3] - 1, v[2], 1);
            box_fill(&c, v[0], v[1], 1, v[3]); box_fill(&c, v[0] + v[2] - 1, v[1], 1, v[3]);
            break;
        case 4: box_fill(&c, v[0], v[1], v[2], v[3]); break;
        case 5: letters(&c, v[0], v[1], p[4], list + at, n); break;
        case 6: arc(&c, v[0], v[1], v[2], 0, 0); break;
        case 7: cx = v[0]; cy = v[1]; break;
        case 8: {
            int x1, y1;
            polar(cx, cy, v[0], v[1], &x, &y);
            polar(cx, cy, v[0], v[2], &x1, &y1);
            line(&c, x, y, x1, y1);
            break;
        }
        case 9: arc(&c, cx, cy, v[0], v[1], v[2]); break;
        case 10: wedge(&c, cx, cy, v[0], v[1], v[2]); break;
        case 11: polar(cx, cy, v[0], v[1], &x, &y); mark(&c, x, y, p[4]); break;
        case 12:
            polar(cx, cy, v[0], v[1], &x, &y);
            letters(&c, x + (int8_t)p[4], y + (int8_t)p[5], 0, list + at, n);
            break;
        }
        if (op == 5 || op == 12)
            at += n + 1;
    }
    for (i = 0; i < width * height; i++)
        memcpy(rgb + (size_t)i * 3, palette + pixels[i] * 3, 3);
    return at;
}
