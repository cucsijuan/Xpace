"""The hulls stations are put together from, for the bases that do not come in a pack:

    blender -b --factory-startup -P tools/station_modules/build_bodies.py [-- name ...]

Writes to assets/stations/bodies/ a glb of looks and one of collision (name_collision) for each part, on the station's
atlas as build_pieces.py does, so a station's PaintTheme paints them. Three kinds of part, any of one goes with any of
the others, all on the station's own axis (Blender's Z, Godot's Y):

    body    at the station's origin: from -25 (where the crown stands) to -196 (where the foot, or a spine, hangs);
            round and 17 m in radius from -150 down, which is where the modules' places are (y -170)
    crown   its foot at its origin, going up
    foot    its top at its origin, going down

A body has faces for the hangar pods' backs, FACES below: how far from the axis, and which ways (degrees, Blender's).
"""
import math
import os
import sys
import bpy
from mathutils import Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import build_pieces as pieces
from build_pieces import LIT, Mesh

pieces.OUT = os.path.join(pieces.ROOT, "assets", "stations", "bodies")

THREE = (-60, 60, 180)                  # a body with room for a pod every 120 degrees
SQUARE = (0, 180, 90)                   # a square one: its fourth side is its front
FACES = {"drum": (62, THREE), "cabinet": (46, SQUARE), "triad": (56, THREE), "coil": (60, THREE), "gantry": (44, SQUARE), "rig": (58, THREE)}
DOCK_LOW, DOCK_HIGH = -103, -71         # the height of a pod's back

TOP, WAIST, END = -25, -150, -196


def polar(angle, r, z=0.0, side=0.0):
    a = math.radians(angle)
    return Vector((r * math.cos(a) - side * math.sin(a), r * math.sin(a) + side * math.cos(a), z))


class Part(Mesh):
    """A mesh and, beside it, the simple one ships meet."""

    def __init__(self):
        super().__init__()
        self.solid = Mesh()

    def turned(self, profile, n=24, solid=8, phase=0.0, at=(0, 0)):
        """A turned body: (radius, z, skin of the band down to the next), from its top down; coming back up it is an inside."""
        def into(m, prof, n):
            ring = lambda r, z: [Vector((at[0] + max(r, .05) * math.cos(phase + 2 * math.pi * i / n), at[1] + max(r, .05) * math.sin(phase + 2 * math.pi * i / n), z)) for i in range(n)]
            for (r0, z0, skin), (r1, z1, _) in zip(prof, prof[1:]):
                a, b = ring(r0, z0), ring(r1, z1)
                for i in range(n):
                    j = (i + 1) % n
                    if r1 <= .05:
                        m.face([a[i], b[i], a[j]], skin)
                    elif r0 <= .05:
                        m.face([a[i], b[i], b[j]], skin)
                    else:
                        m.face([a[i], b[i], b[j], a[j]], skin)
        into(self, profile, n)
        if solid:
            outside = [profile[0]]
            for p in profile[1:]:
                if p[1] <= outside[-1][1]:
                    outside.append(p)
            into(self.solid, [(0, outside[0][1], "dark")] + outside + [(0, outside[-1][1], "dark")], solid)

    def block(self, angle, r0, r1, half, z0, z1, skin, bevel=0.0, cap=None, solid=False, side=0.0):
        """A box standing out from the axis, r0 to r1 along an angle, half its width to each side."""
        b = bevel
        o = [(-half + b, z0), (half - b, z0), (half, z0 + b), (half, z1 - b), (half - b, z1), (-half + b, z1), (-half, z1 - b), (-half, z0 + b)] if b else [(-half, z0), (half, z0), (half, z1), (-half, z1)]
        rings = [[polar(angle, r, z, side + s) for s, z in o] for r in (r1, r0)]
        self.loft(rings, skin, cap=cap)
        if solid:
            self.solid.loft([[polar(angle, r, z, side + s) for s, z in ((-half, z0), (half, z0), (half, z1), (-half, z1))] for r in (r1, r0)], "dark")

    def upright(self, angle, r, half, z0, z1, skin, out=.15, side=0.0, window=False):
        """A flat piece on a wall that faces an angle."""
        p = [polar(angle, r + out, z, side + s) for s, z in ((-half, z0), (half, z0), (half, z1), (-half, z1))]
        self.face(p, skin, LIT if window else None)

    def panes(self, angle, r, half, z0, z1, wide=5.0, gap=1.0, side=0.0):
        """A row of lit windows on a wall."""
        n = max(1, round(2 * half / wide))
        w = 2 * half / n
        for i in range(n):
            self.upright(angle, r, w / 2 - gap / 2, z0, z1, None, side=side - half + w * (i + .5), window=True)

    def ring_panes(self, r, z0, z1, n=24, phase=0.0, skip=0, out=.2):
        """Lit windows round a turned body."""
        r += out
        for i in range(n):
            if skip and i % skip == 0:
                continue
            a, b = phase + 2 * math.pi * (i + .06) / n, phase + 2 * math.pi * (i + .94) / n
            c = r * math.cos(math.pi / n) / math.cos(math.pi / n * .88)
            self.face([(c * math.cos(a), c * math.sin(a), z0), (c * math.cos(b), c * math.sin(b), z0), (c * math.cos(b), c * math.sin(b), z1), (c * math.cos(a), c * math.sin(a), z1)], None, LIT)

    def tube(self, points, r, skin, sides=8):
        for a, b in zip(points, points[1:]):
            self.rod(a, b, r, skin, sides)

    def hoop(self, big, small, z, skin, n=24, sides=6, at=(0, 0)):
        rings = []
        for i in range(n + 1):
            a = 2 * math.pi * i / n
            out = Vector((math.cos(a), math.sin(a), 0))
            rings.append([Vector((at[0], at[1], z)) + out * (big + small * math.cos(2 * math.pi * j / sides)) + Vector((0, 0, small * math.sin(2 * math.pi * j / sides))) for j in range(sides)])
        self.loft(rings, skin, False)

    def lattice(self, foot, top, z0, z1, floors, r, skin, brace=None, thin=None):
        """A square truss between two heights: its half width at each, in so many floors."""
        def corner(k, z):
            h = foot + (top - foot) * (z - z0) / (z1 - z0)
            return Vector(((-h, h, h, -h)[k], (-h, -h, h, h)[k], z))
        for k in range(4):
            self.rod(corner(k, z0), corner(k, z1), r, skin, 6)
        for f in range(floors + 1):
            z = z0 + (z1 - z0) * f / floors
            for k in range(4):
                self.rod(corner(k, z), corner((k + 1) % 4, z), r * .7, skin, 4)
                if f < floors:
                    up = z0 + (z1 - z0) * (f + 1) / floors
                    a, b = (k, (k + 1) % 4) if (f + k) % 2 else ((k + 1) % 4, k)
                    self.rod(corner(a, z), corner(b, up), thin or r * .45, brace or "dark", 4)

    def docks(self, name, inner, skin="plate", trim="dark"):
        """The faces the pods' backs stand against: what a pod does not cover shows round it."""
        r, ways = FACES[name]
        for a in ways:
            self.block(a, inner, r, 35, DOCK_LOW, DOCK_HIGH, skin, 4, "tech", True)
            self.block(a, r - 5, r - 2, 36.2, DOCK_LOW - 1.2, DOCK_HIGH + 1.2, trim, 4.4)
            self.block(a, r - 12, r - 10, 36, DOCK_LOW - 1, DOCK_HIGH + 1, "accent", 4.3)

    def waist(self, r, skin="tech"):
        """From a body's underside to where the foot hangs, with the modules' places round it."""
        self.turned([(r, WAIST + 6, "dark"), (17, WAIST, skin), (17, -160, "dark"), (18.2, -160.5, "dark"), (18.2, -162, "dark"), (17, -162.5, skin),
                     (17, -178, "dark"), (18.2, -178.5, "dark"), (18.2, -180, "dark"), (17, -180.5, skin), (17, -192, "plate"), (14, END, "dark"), (0, END, "dark")], 12)
        for i in range(6):
            p = polar(30 + 60 * i, 17.4)
            self.rod((p.x, p.y, -152), (p.x, p.y, -191), .8, "pale", 6)

    def done(self, name):
        super().done(name)
        if self.solid.f:
            self.solid.done(name + "_collision")


# A main engine maker's: a cowling, its stripes thinning as they go, swept fins, and an engine on its test stand

def drum():
    m = Part()
    stripes, z = [], -37
    for wide in (9, 6.5, 4.5, 3, 1.8):
        stripes += [(52, z, "pale"), (52, z - wide, "dark"), (51, z - wide - .3, "dark"), (51, z - wide - 1.5, "dark")]
        z -= wide + 1.8
    m.turned([(20, TOP, "dark"), (44, -28, "plate"), (50, -32, "plate")] + stripes + [(52, z, "plate"), (52, -108, "plate"), (47, -118, "tech"), (40, -124, "dark"), (40, -128, "tech"), (30, -138, "tech"), (24, WAIST + 6, "tech")], 30, 10)
    m.docks("drum", 40)
    for a in (0, 120, 240):
        edge = [(50, -34), (52, -112), (70, -128), (76, -128), (76, -104)]
        fin = [[polar(a, r, z, s) for r, z in edge] for s in (-1.6, 1.6)]
        m.loft(fin, "plate")
        m.solid.loft(fin, "dark")
        m.loft([[polar(a, r + .6, z, s) for r, z in ((69.5, -129), (77, -129), (77, -103), (74, -98))] for s in (-2, 2)], "accent")
        m.light(polar(a, 76, -103))
    m.ring_panes(46, -122.5, -119.5, 30, out=-1.2)
    for i in range(18):                                   # pipes from the cowling down into the neck
        p, q = polar(i * 20 + 10, 39, -126), polar(i * 20 + 10, 25, -143)
        m.rod(p, q, .9, "copper" if i % 3 == 0 else "pale", 6)
    m.waist(24)
    m.done("drum")


def nose():
    m = Part()
    ogive = [(15.5 * math.sqrt(max(0, 1 - (h / 52) ** 1.6)), 34 + h) for h in (44, 36, 28, 20, 12, 5, 0)]
    m.turned([(1.6, 84, "pale"), (1.6, 80, "accent")] + [(r, z, "pale" if i < 2 else "plate") for i, (r, z) in enumerate(ogive)] +
             [(15.5, 33, "dark"), (14.8, 32.5, "dark"), (14.8, 28, "dark"), (17, 26, "plate"), (17, 18, "pale"), (17, 16, "dark"), (17, 15, "pale"), (17, 14, "plate"), (18, 4, "dark"), (22, 0, "dark")], 24, 8)
    m.ring_panes(14.8, 28.6, 31.8, 24)
    m.ring_panes(17.4, 7, 9.5, 24, skip=4)
    m.rod((0, 0, 83), (0, 0, 104), .5, "pale", 6)
    m.light((0, 0, 104))
    for a in (60, 180, 300):
        m.loft([[polar(a, r, z, s) for r, z in ((16, 30), (17, 3), (30, -1), (30, 8))] for s in (-.8, .8)], "accent")
    m.done("crown_nose")


def bell():
    m = Part()
    m.turned([(17, 0, "plate"), (17, -8, "dark"), (12, -10, "tech"), (12, -26, "dark"), (15, -28, "plate"), (15, -40, "accent"), (15, -42, "dark"), (15, -43.5, "accent"), (15, -44.5, "plate"), (12, -50, "copper"), (8, -56, "tech"),
              (9, -59, "pale"), (17, -68, "tech"), (24, -80, "pale"), (29, -93, "tech"), (32, -106, "dark"), (32.6, -106, "dark"), (31, -106.2, "black"),
              (28, -93, "black"), (22.5, -80, "dark"), (15.5, -68, "dark"), (7, -59, "orange"), (0, -57, "orange")], 24, 8)
    for z, r in ((-66, 15.8), (-73, 20.6), (-80, 24.6), (-87, 27.2), (-94, 29.8), (-101, 31.6)):
        m.hoop(r, .7, z, "grey", 24, 5)
    for i in range(4):
        a = 45 + 90 * i
        m.rod(polar(a, 14, -4), polar(a, 27, -30), 1.3, "grey", 6)
        m.rod(polar(a, 27, -30), polar(a, 31, -70), 1.3, "grey", 6)
        m.rod(polar(a, 27, -30), polar(a, 13, -40), 1.0, "grey", 6)
        m.rod(polar(a, 31, -70), polar(a, 22, -78), .8, "grey", 6)
        m.rod(polar(a, 27, -30), polar(a + 90, 27, -30), .9, "grey", 6)
        m.rod(polar(a, 31, -70), polar(a + 90, 31, -70), .9, "grey", 6)
        m.rod(polar(a, 27, -30), polar(a + 90, 31, -70), .5, "dark", 4)
        m.light(polar(a, 31, -70), "amber")
        m.tube([polar(a + 40, 15, -30), polar(a + 40, 19, -44), polar(a + 40, 13, -57)], 1.1, "copper", 6)
    m.done("foot_bell")


# A computer maker's: cabinets in a stack, their vents, drives and lamps, and a terminal on top

def rack(m, half, deep, z0, z1, skin, front=-90, kind=0):
    """One cabinet: its case, a dark gap under it, and what is on its front and its back."""
    m.loft([[Vector((x, y, z)) for x, y in ((-half + 2, -deep), (half - 2, -deep), (half, -deep + 2), (half, deep - 2), (half - 2, deep), (-half + 2, deep), (-half, deep - 2), (-half, -deep + 2))] for z in (z1, z0 + 1.6)], skin, cap="dark")
    m.loft([[Vector((x, y, z)) for x, y in ((-half + 2.5, -deep + 2.5), (half - 2.5, -deep + 2.5), (half - 2.5, deep - 2.5), (-half + 2.5, deep - 2.5))] for z in (z0 + 1.6, z0)], "black")
    m.solid.loft([[Vector((x, y, z)) for x, y in ((-half, -deep), (half, -deep), (half, deep), (-half, deep))] for z in (z1, z0)], "dark")
    a, tall = front, z1 - z0 - 1.6
    z = z0 + 1.6
    m.upright(a, deep, half - 3, z1 - 2.6, z1 - 1.4, "accent")
    if kind == 0:                                         # vents
        for k in range(int((tall - 6) / 2)):
            m.block(a, deep - .5, deep + .7, half * .42, z + 2 + k * 2, z + 3.1 + k * 2, "dark", side=-half * .5)
        for r in range(2):
            m.panes(a, deep, half * .38, z + 3 + r * (tall - 9) / 1.6, z + 5.4 + r * (tall - 9) / 1.6, 5, 1.2, half * .48)
    elif kind == 1:                                       # drives: a slot, its latch and its lamp
        for s in (-1, 1):
            for r in range(max(1, int((tall - 4) / 8))):
                zz = z + 2 + r * 8
                m.block(a, deep - .5, deep + .8, half * .4, zz, zz + 6, "dark", .6, side=s * half * .47)
                m.upright(a, deep + .8, half * .34, zz + 3, zz + 4, "black", side=s * half * .47)
                m.block(a, deep, deep + 1.6, 1.6, zz + 1.6, zz + 3.6, "grey", side=s * half * .47)
                m.upright(a, deep + .8, .7, zz + 1, zz + 1.9, "red" if (r + s) % 2 else "green", side=s * half * .47 - half * .3)
    else:                                                 # lamps in rows
        m.block(a, deep - .5, deep + .5, half - 5, z + 2, z + tall - 4, "black")
        rows = max(2, int((tall - 7) / 2.4))
        for r in range(rows):
            for c in range(16):
                if (r * 7 + c * 5 + r * c) % 4 != 1:
                    m.upright(a, deep + .5, .55, z + 3 + r * 2.4, z + 4.1 + r * 2.4, "amber" if (r + c) % 5 else "red", side=(c - 7.5) * (2 * half - 14) / 16)


def cabinet():
    m = Part()
    m.turned([(20, TOP, "dark"), (20, TOP - 2, "dark")], 12, 0)
    for z0, z1, half, deep, skin, kind in ((-46, -27, 38, 31, "plate", 1), (-70, -46, 40, 33, "pale", 0), (-105, -70, 40, 33, "plate", 2), (-128, -105, 38, 31, "pale", 1), (-144, -128, 28, 24, "plate", 0)):
        rack(m, half, deep, z0, z1, skin, -90, kind)
        for a, r, w in ((0, half, deep), (180, half, deep), (90, deep, half)):
            if not DOCK_LOW - 5 < (z0 + z1) / 2 < DOCK_HIGH + 5:
                for k in range(3):
                    m.block(a, r - .5, r + .6, w * .6, z0 + 5 + k * 3.4, z0 + 7 + k * 3.4, "dark")
                m.upright(a, r, 1, z1 - 4.4, z1 - 3.4, "green", side=w * .7)
    m.docks("cabinet", 28)
    for x in (-36, 36):                                   # cable ducts down the back's corners
        m.rod((x * .9, 33.5, -30), (x * .9, 33.5, -68), 1.6, "tech", 6)
    m.waist(20)
    m.done("cabinet")


def terminal():
    m = Part()
    m.turned([(12, 8, "tech"), (12, 1, "dark"), (22, 0, "dark"), (22, -.5, "dark")], 16, 8)
    # the case, its front leaning back, and its screen: rows of green text on black
    case = lambda x, y0, y1, z: [Vector((-x, y0, z)), Vector((x, y0, z)), Vector((x, y1, z)), Vector((-x, y1, z))]
    rings = [case(19, -10, 13, 44), case(21, -14, 17, 40), case(21, -20, 19, 10), case(18, -19, 17, 7)]
    m.loft(rings, "pale")
    m.solid.loft([rings[0], rings[1], rings[2], rings[3]], "dark")
    front = lambda x, z, out: Vector((x, -14 - (40 - z) * .2 - out, z))
    def pane(x0, x1, z0, z1, out, skin): m.face([front(x0, z0, out), front(x1, z0, out), front(x1, z1, out), front(x0, z1, out)], skin)
    pane(-18, 18, 13, 38, .25, "dark")
    pane(-15.5, 15.5, 15, 36, .5, "black")
    for r, long in enumerate((9, 21, 14, 26, 24, 6, 3)):
        pane(-14, -14 + long, 33.4 - r * 2.7, 34.9 - r * 2.7, .7, "green")
    for k in range(6):
        for s in (-1, 1):
            m.block(0 if s > 0 else 180, 20.6, 21.6, 10, 17 + k * 3.4, 19 + k * 3.4, "dark")
    # the keyboard, on its shelf
    m.loft([[Vector((x, y, z)) for x, y, z in ((s * 19, -20, 9), (s * 19, -36, 5), (s * 19, -36, 3), (s * 19, -20, 3))] for s in (-1, 1)], "plate")
    m.solid.loft([[Vector((x, y, z)) for x, y, z in ((s * 19, -20, 9), (s * 19, -36, 5), (s * 19, -36, 3), (s * 19, -20, 3))] for s in (-1, 1)], "dark")
    for r in range(4):
        for c in range(12):
            y, x = -22.5 - r * 3.2, (c - 5.5) * 3
            z = 9 + (y + 20) * .25
            m.loft([[Vector((x + a, y + b, z + h)) for a, b in ((-1.2, -1.2), (1.2, -1.2), (1.2, 1.2), (-1.2, 1.2))] for h in (1, 0)], "accent" if r == 0 and c % 11 == 0 else "grey")
    for x, tall in ((-13, 34), (13, 24)):
        m.rod((x, 8, 44), (x, 8, 44 + tall), .5, "pale", 6)
        m.light((x, 8, 44 + tall))
    m.done("crown_terminal")


def racks():
    m = Part()
    m.turned([(17, 0, "dark"), (17, -4, "dark")], 12, 0)
    z = -4
    for i, (half, tall, kind) in enumerate(((22, 20, 2), (18, 16, 0), (14, 18, 1), (9, 12, 0))):
        rack(m, half, half * .8, z - tall, z, "plate" if i % 2 else "pale", -90, kind)
        for k in range(3):
            m.block(90, half * .8 - .5, half * .8 + .6, half * .7, z - tall + 5 + k * 3, z - tall + 6.8 + k * 3, "dark")
        z -= tall
    m.rod((0, 0, z), (0, 0, z - 30), 1, "tech", 6, .3)
    m.light((0, 0, z - 31))
    m.done("foot_racks")


# A picture maker's: three towers, a tone each, a picture tube on a mast and a lens looking down

TONES = ("red", "amber", "teal")


def triad():
    m = Part()
    m.turned([(20, TOP, "dark"), (26, -27, "tech"), (26, -122, "dark"), (30, -124, "dark"), (30, -128, "plate"), (20, WAIST + 6, "dark")], 12)
    for a, tone, top, low in ((0, "red", 18, -132), (120, "amber", 0, -126), (240, "teal", -18, -120)):
        c = polar(a, 40)
        at = (c.x, c.y)
        bands = []
        for z in (top - 10, top - 19, top - 28):          # three thick bars of its tone
            bands += [(17, z, "dark"), (17.4, z - .4, tone), (17.4, z - 5.4, "dark"), (17, z - 5.8, "plate")]
        m.turned([(0, top, "dark"), (11, top, "dark"), (11, top - 1, "plate"), (17, top - 5, "plate")] + bands + [(17, -58, "accent"), (17, -60, "plate"), (17, low + 10, "tech"), (10, low, "dark"), (0, low, "dark")], 16, 8, math.pi / 16, at)
        for z in range(int(top - 42), -64, -9):
            for k in range(-1, 2):
                w = polar(a + k * 45, 17.1)
                q = polar(a + k * 45, 1)
                s = Vector((-q.y, q.x, 0))
                p = Vector((c.x + w.x, c.y + w.y, z))
                m.face([p - s * 2.9, p + s * 2.9, p + s * 2.9 + Vector((0, 0, 2.4)), p - s * 2.9 + Vector((0, 0, 2.4))], None, LIT)
        m.rod((c.x, c.y, top), (c.x, c.y, top + 12), .5, "pale", 6)
        m.light((c.x, c.y, top + 12), tone)
        for z in (-34, -112):
            m.block(a, 20, 34, 6, z, z + 6, "tech", 1)
    m.docks("triad", 22)
    m.waist(20)
    m.done("triad")


def tube():
    m = Part()
    m.turned([(4, 72, "dark"), (4, 40, "pale"), (4.6, 39, "dark"), (4.6, 36, "tech"), (6, 10, "dark"), (14, 6, "plate"), (18, 0, "dark"), (20, 0, "dark")], 12, 8)
    # the tube, on its back: neck, cone and a square, bulging face
    d = Vector((0, -math.cos(math.radians(35)), math.sin(math.radians(35))))
    up = Vector((1, 0, 0)).cross(d) * -1
    side = Vector((1, 0, 0))
    base = Vector((0, 0, 78))
    def sq(t, w, h, r, n=16):
        out = []
        for i in range(n):
            a = 2 * math.pi * (i + .5) / n
            c, s = math.cos(a), math.sin(a)
            k = 1 / max(abs(c), abs(s)) if r else 1
            k = 1 + (k - 1) * r
            out.append(base + d * t + side * (c * k * w) + up * (s * k * h))
        return out
    m.loft([sq(-34, 4.5, 4.5, 0), sq(-14, 4.5, 4.5, 0)], "pale", cap="copper")
    m.loft([sq(-14, 7.5, 7.5, 0), sq(-9, 9, 9, 0)], "copper", cap="copper")
    m.loft([sq(-9, 6, 6, 0), sq(14, 26, 20, .75), sq(22, 28, 21.5, .8)], "plate")
    m.loft([sq(22, 29, 22.5, .8), sq(25, 29, 22.5, .8)], "dark")
    m.solid.loft([sq(-34, 5, 5, 0, 8), sq(-9, 8, 8, 0, 8), sq(14, 26, 20, .75, 8), sq(26, 28, 21.5, .8, 8)], "dark")
    # the picture: bars of the three tones
    for i, tone in enumerate(TONES):
        x0 = -21 + i * 14.4
        for k in range(5):
            y0 = -15 + k * 6.1
            bulge = lambda x, y: base + d * (27.5 - (x * x / 400 + y * y / 280) * 1.6) + side * x + up * y
            q = [bulge(x0, y0), bulge(x0 + 13.2, y0), bulge(x0 + 13.2, y0 + 5.7), bulge(x0, y0 + 5.7)]
            n = (q[1] - q[0]).cross(q[2] - q[0])
            m.face(q if n.dot(d) > 0 else list(reversed(q)), tone if (k + i) % 5 != 4 else "white")
    for s in (-1, 1):
        m.tube([Vector((0, 0, 66)), Vector((s * 20, 4, 72)), base + d * 13 + side * s * 26], 1.6, "grey", 6)
    m.done("crown_tube")


def lens():
    m = Part()
    m.turned([(17, 0, "plate"), (17, -6, "dark"), (13, -8, "tech"), (13, -18, "dark"), (19, -20, "plate"), (19, -40, "accent"), (19, -42, "dark"), (18, -42.5, "dark"), (18, -45, "plate"),
              (24, -48, "plate"), (24, -70, "accent"), (24, -72, "dark"), (25.5, -73, "dark"), (25.5, -80, "dark"), (22.5, -80, "black"), (21.5, -72, "teal"), (12, -74.5, "teal"), (0, -75.5, "teal")], 24, 8)
    for z, r, tone in ((-24, 19, "red"), (-29, 19, "amber"), (-34, 19, "teal")):
        m.turned([(r, z, tone), (r + .4, z - .2, tone), (r + .4, z - 2.6, tone), (r, z - 2.8, tone)], 24, 0)
    for i in range(24):                                   # the focus ring's grip
        m.block(i * 15, 23.6, 25, 1.4, -66, -52, "dark")
    m.done("foot_lens")


# An old electric company's: a powerhouse with tall windows, a core in insulators, and the lines of a field round it

def coil():
    m = Part()
    sheds = [(14, TOP, "dark")]
    for k in range(6):
        z = -28 - k * 5.6
        sheds += [(12, z, "pale"), (24, z - 2, "pale"), (24, z - 3, "dark"), (12, z - 4, "pale")]
    m.turned(sheds + [(12, -62, "copper"), (44, -64, "copper"), (48, -68, "plate"), (48, -112, "accent"), (50, -113, "accent"), (50, -116, "dark"), (44, -118, "tech"), (30, -134, "copper"), (30, -136, "dark"), (24, WAIST + 6, "dark")], 24, 10)
    for i in range(24):                                   # tall windows between buttresses
        a = 15 * i + 7.5
        if min(abs((a - w + 180) % 360 - 180) for w in THREE) > 38:
            m.upright(a, 47.4, 3.6, -106, -76, None, .3, window=True)
            m.block(a + 7.5, 46, 51, 1.1, -112, -66, "copper")
    m.docks("coil", 38, trim="copper")
    m.hoop(37, 4.2, -46, "copper", 30, 8)
    m.hoop(37, 1.6, -40, "accent", 30, 6)
    m.hoop(37, 1.6, -52, "accent", 30, 6)
    for i in range(6):
        m.rod(polar(60 * i + 30, 12, -46), polar(60 * i + 30, 34, -46), 1.3, "grey", 6)
    for a in (0, 120, 240):                               # the field's lines
        for off, out, high, low, r in ((-16, 74, 22, -146, 1.3), (0, 88, 34, -148, 1.8), (16, 74, 22, -146, 1.3)):
            line = []
            for k in range(17):
                t = math.pi * k / 16
                line.append(polar(a + off, 12 + (out - 12) * math.sin(t) ** .8, (high + low) / 2 + (high - low) / 2 * math.cos(t)))
            m.tube(line, r, "copper" if off else "accent", 6)
            for p, q in zip(line[::4], line[4::4]):
                m.solid.rod(p, q, r + .4, "dark", 4)
            if off == 0:
                m.light(line[8] + Vector((0, 0, 1)), "green")
    m.waist(24)
    m.done("coil")


def lantern():
    m = Part()
    dome = [(18 * math.cos(math.radians(a)), 44 + 15 * math.sin(math.radians(a))) for a in (80, 62, 44, 24, 0)]
    m.turned([(0, 80, "copper"), (.8, 79, "copper"), (.8, 71, "copper"), (3, 69.5, "copper"), (4, 67, "copper"), (3, 64.5, "copper"), (1.4, 63, "copper"), (1.4, 60, "copper")] + [(r, z, "copper") for r, z in dome] +
             [(20, 43, "pale"), (20, 41, "dark"), (16, 40, "plate"), (16, 20, "dark"), (20, 18, "accent"), (20, 14, "plate"), (18, 10, "plate"), (18, 2, "copper"), (22, 0, "dark"), (22, -1, "dark")], 16, 8)
    for i in range(16):
        a = 22.5 * i + 11.25
        m.upright(a, 15.7, 2.2, 22, 38.5, None, .3, window=True)
        m.block(a + 11.25, 15, 18.4, .7, 20, 41, "copper")
    m.light((0, 0, 80), "amber")
    m.done("crown_lantern")


def insulator():
    m = Part()
    prof = [(17, 0, "copper"), (17, -5, "dark"), (8, -8, "pale")]
    for k in range(9):
        z, r = -10 - k * 7.5, 20 - k * 1.1
        prof += [(6, z, "pale"), (r, z - 2.6, "pale"), (r, z - 3.8, "dark"), (6, z - 5.4, "pale")]
    z = -80
    ball = [(11 * math.sin(math.radians(a)), z - 12 + 11 * math.cos(math.radians(a))) for a in (25, 50, 75, 90, 105, 130, 155, 180)]
    m.turned(prof + [(4, z + 2, "copper")] + [(r, h, "copper") for r, h in ball], 20, 8)
    for zz, r in ((-14, 25), (-74, 18)):
        m.hoop(r, 1.4, zz, "copper", 24, 6)
        for i in range(4):
            m.rod(polar(90 * i, 5, zz), polar(90 * i, r, zz), .7, "grey", 5)
    m.done("foot_insulator")


# Builders': a truss with everything in it in sight, cranes over it and a load on the hook

def gantry():
    m = Part()
    m.turned([(20, TOP, "ochre"), (20, -28, "dark"), (13, -29, "tech"), (13, -132, "dark"), (30, -136, "ochre"), (30, -140, "dark"), (20, WAIST + 6, "dark")], 12)
    m.lattice(33, 33, -132, -28, 4, 1.7, "ochre", "grey", .9)
    for z in (-28, -54, -106, -132):
        m.box((-34, -34, z - .8), (34, 34, z + .8), "grate", cap="ochre")
        m.solid.box((-34, -34, z - 1), (34, 34, z + 1), "dark")
    skins = ("plate", "pale", "copper", "accent", "leaf", "grey")
    n = 0
    for z in (-53, -131):                                 # cabins and stores on the decks
        for x, y, w, d, tall in ((-22, -23, 9, 7, 10), (0, -24, 8, 7, 8), (21, -22, 9, 8, 14), (-23, 0, 7, 9, 12), (23, 2, 7, 9, 9), (-20, 23, 10, 7, 15), (3, 24, 9, 7, 9), (23, 24, 7, 7, 11)):
            m.box((x - w, y - d, z), (x + w, y + d, z + tall), skins[n % 6], .8, "dark")
            m.solid.box((x - w, y - d, z), (x + w, y + d, z + tall), "dark")
            if y < -10:
                m.panes(-90, -y + d, w - 1.5, z + tall - 4.5, z + tall - 2, 4, 1, x)
            n += 1
    for r in range(3):                                    # the site's offices, on its front
        m.box((-24, -36, -103 + r * 11), (24, -14, -93.4 + r * 11), "plate" if r % 2 else "pale", .8, "dark")
        m.panes(-90, 36, 22, -99 + r * 11, -95.6 + r * 11, 6, 1.4)
        m.solid.box((-24, -36, -103 + r * 11), (24, -14, -93.4 + r * 11), "dark")
    m.docks("gantry", 14, "tech", "ochre")
    for x in (-34, 34):
        for y in (-34, 34):
            m.light((x, y, -27), "amber")
    for z in (-31, -134):
        m.upright(-90, 34.4, 33, z, z + 2.5, "hazard")
    m.waist(20)
    m.done("gantry")


def crane(m, at, mast, reach, angle, load):
    """A tower crane: its mast, jib, counterweight and hook."""
    x, y = at
    def go(r, z, side=0.0): return polar(angle, r, z, side) + Vector((x, y, 0))
    h = 2.6
    for k in range(4):
        a, b = ((-h, h, h, -h)[k], (-h, -h, h, h)[k])
        m.rod((x + a, y + b, 0), (x + a, y + b, mast), .6, "ochre", 4)
        for f in range(int(mast / 8)):
            c, d = ((h, h, -h, -h)[k], (-h, h, h, -h)[k])
            m.rod((x + a, y + b, f * 8), (x + c, y + d, f * 8 + 8), .3, "ochre", 4)
    m.box((x - 3.6, y - 3.6, mast), (x + 3.6, y + 3.6, mast + 3), "dark")
    m.loft([[go(r, z, s) for r, z in ((3, mast + 3), (8, mast + 3), (8, mast + 9), (3, mast + 9))] for s in (3.2, 8)], "pale")
    m.face([go(8.2, mast + 5, 3.6), go(8.2, mast + 5, 7.6), go(8.2, mast + 8.4, 7.6), go(8.2, mast + 8.4, 3.6)], None, LIT)
    apex = go(0, mast + 18)
    m.rod(go(0, mast + 3), apex, 1, "ochre", 4)
    for r0, r1 in ((-20, reach),):
        for s, z in ((-1.8, mast + 4), (1.8, mast + 4), (0, mast + 7.4)):
            m.rod(go(r0, z, s), go(r1, z, s), .5, "ochre", 4)
        n = int((r1 - r0) / 5)
        for k in range(n):
            r = r0 + k * (r1 - r0) / n
            q = r + (r1 - r0) / n
            m.rod(go(r, mast + 4, -1.8), go(q, mast + 7.4), .25, "ochre", 4)
            m.rod(go(r, mast + 7.4), go(q, mast + 4, 1.8), .25, "ochre", 4)
            m.rod(go(r, mast + 4, -1.8), go(r, mast + 4, 1.8), .25, "ochre", 4)
    m.rod(apex, go(reach * .7, mast + 7.4), .25, "black", 4)
    m.rod(apex, go(-18, mast + 7.4), .25, "black", 4)
    m.loft([[go(r, z, s) for r, z in ((-20, mast - 3), (-14, mast - 3), (-14, mast + 4), (-20, mast + 4))] for s in (-3, 3)], "grey")
    m.loft([[go(r, z, s) for r, z in ((load - 2, mast + 2.4), (load + 2, mast + 2.4), (load + 2, mast + 4), (load - 2, mast + 4))] for s in (-2, 2)], "dark")
    m.rod(go(load, mast + 3), go(load, mast - 16), .2, "black", 4)
    m.box(tuple(go(load, mast - 18) - Vector((1.2, 1.2, 0))), tuple(go(load, mast - 15.5) + Vector((1.2, 1.2, 0))), "hazard")
    m.light(apex)
    m.light(go(reach, mast + 7))
    m.solid.rod((x, y, 0), (x, y, mast + 18), 3.6, "dark", 4)
    m.solid.rod(go(-20, mast + 4), go(reach, mast + 4), 2.6, "dark", 4)


def cranes():
    m = Part()
    m.box((-22, -22, 0), (22, 22, 3), "grate", cap="ochre")
    m.solid.box((-22, -22, 0), (22, 22, 3), "dark")
    m.box((-9, -9, 3), (9, 9, 19), "plate", 1.5, "dark")
    m.solid.box((-9, -9, 3), (9, 9, 26), "dark")
    m.box((-11, -11, 19), (11, 11, 26), "pale", 1, "dark")
    for a in (0, 90, 180, 270):
        m.panes(a, 11, 9, 21, 24.4, 4.5, 1)
    crane(m, (-16, -14), 56, 62, -25, 44)
    crane(m, (15, 14), 36, 50, 150, 32)
    m.rod((0, 0, 26), (0, 0, 44), .5, "pale", 6)
    m.done("crown_cranes")


def hook():
    m = Part()
    m.turned([(17, 0, "ochre"), (17, -5, "dark"), (12, -6, "dark")], 12, 0)
    m.lattice(5, 13, -70, -5, 4, 1.2, "ochre", "grey", .6)
    m.solid.loft([[Vector((x * 13, y * 13, 0)) for x, y in ((-1, -1), (1, -1), (1, 1), (-1, 1))], [Vector((x * 5, y * 5, -70)) for x, y in ((-1, -1), (1, -1), (1, 1), (-1, 1))]], "dark")
    m.box((-8, -8, -78), (8, 8, -70), "dark", 1)
    m.box((-12, -10, -46), (12, 10, -34), "grey", 1, "hazard")
    m.solid.box((-12, -10, -46), (12, 10, -34), "dark")
    for x, y in ((-6, 0), (6, 0)):
        m.rod((x, y, -78), (x * 2.6, y, -98), .3, "black", 4)
    for k in range(3):                                    # the next sections to go up, slung
        for i in range(3 - k):
            x = (i - (2 - k) / 2) * 11
            m.box((x - 5, -28, -110 + k * 6.2 - 2), (x + 5, 28, -104.4 + k * 6.2 - 2), ("ochre", "pale", "accent")[k], .8, "dark")
    m.solid.box((-17, -28, -112), (17, 28, -94), "dark")
    m.rod((-15.6, 0, -98), (15.6, 0, -98), .6, "grey", 4)
    m.light((0, 0, -79))
    m.done("foot_hook")


# Miners': a squat rig with its tanks and pipes outside, a derrick over it, and a drill string into the rock

def rig():
    m = Part()
    m.turned([(24, TOP, "grate"), (42, -26, "dark"), (42, -29, "tech"), (34, -40, "tech"), (34, -58, "dark"), (46, -62, "plate"), (48, -66, "plate"), (48, -82, "hazard"), (48, -86, "plate"), (48, -106, "dark"), (40, -114, "tech"), (34, -132, "dark"), (24, WAIST + 6, "dark")], 6, 6, math.pi / 6)
    for i in range(6):
        a = 60 * i
        m.panes(a, 41.6, 16, -80, -77.4, 6, 1.4)
        for z in (-46, -52):
            m.panes(a, 29.4, 12, z, z + 2.2, 5, 1.2)
    m.docks("rig", 36, "tech")
    for a in (0, 120, 240):
        c = polar(a, 52, -84)
        m.ball(tuple(c), 13, "pale", 14, 6, (0, 0, 1), 26)
        m.solid.rod(tuple(c + Vector((0, 0, 26))), tuple(c - Vector((0, 0, 26))), 13, "dark", 6)
        for z in (-97, -84, -71):
            m.rod((c.x, c.y, z - 1), (c.x, c.y, z + 1), 13.5, "accent" if z == -84 else "dark", 14)
        m.tube([c + Vector((0, 0, 26)), c + Vector((0, 0, 32)), polar(a, 32, -50)], 1.6, "copper", 6)
        m.tube([c - Vector((0, 0, 26)), polar(a, 50, -118), polar(a, 30, -130)], 1.6, "copper", 6)
        for s in (-1, 1):
            m.tube([polar(a, 38, -30, s * 12), polar(a, 44, -40, s * 14), polar(a, 44, -60, s * 14), polar(a, 40, -112, s * 17), polar(a, 24, -138, s * 8)], 1.3, "grey", 6)
        m.light(tuple(c + Vector((0, 0, 32))), "amber")
    m.waist(24)
    m.done("rig")


def derrick():
    m = Part()
    m.box((-20, -20, 0), (20, 20, 3), "grate", cap="dark")
    m.solid.box((-20, -20, 0), (20, 20, 3), "dark")
    m.lattice(16, 4, 3, 86, 7, 1.2, "accent", "grey", .5)
    m.solid.loft([[Vector((x * 4, y * 4, 88)) for x, y in ((-1, -1), (1, -1), (1, 1), (-1, 1))], [Vector((x * 16, y * 16, 3)) for x, y in ((-1, -1), (1, -1), (1, 1), (-1, 1))]], "dark")
    m.box((-6, -6, 86), (6, 6, 90), "dark", 1)
    m.rod((0, 0, 86), (0, 0, 46), .3, "black", 4)
    m.box((-3, -3, 36), (3, 3, 46), "hazard", .8)
    m.rod((0, 0, 36), (0, 0, 0), 1.2, "grey", 8)
    m.box((-19, 6, 3), (-6, 19, 13), "plate", 1, "dark")
    m.panes(180, 19, 5, 7, 10, 5, 1, -12.5)
    m.box((7, -19, 3), (19, -6, 11), "pale", 1, "dark")
    m.panes(-90, 19, 5, 6, 8.6, 5, 1, 13)
    # a flare on its boom
    m.rod((18, 18, 3), (34, 34, 44), .9, "grey", 6)
    m.rod((34, 34, 44), (34, 34, 48), 1.6, "dark", 8)
    m.rod((34, 34, 48), (34, 34, 56), 1.5, "orange", 8, .2)
    m.light((0, 0, 90))
    m.done("crown_derrick")


def drill():
    m = Part()
    m.turned([(17, 0, "plate"), (17, -8, "hazard"), (17, -12, "dark"), (11, -14, "tech"), (11, -30, "dark"), (14, -31, "accent"), (14, -36, "dark"), (5, -38, "grey"), (5, -118, "dark"), (9, -120, "copper"), (9, -128, "dark"), (0, -138, "dark")], 14, 8)
    for z in range(-50, -116, -14):
        m.turned([(5, z, "dark"), (6.4, z - .5, "dark"), (6.4, z - 3, "dark"), (5, z - 3.5, "dark")], 14, 0)
    for i in range(3):                                    # legs, down to the rock
        a = 120 * i + 60
        m.tube([polar(a, 14, -6), polar(a, 40, -58), polar(a, 46, -112)], 2.2, "accent", 6)
        m.rod(polar(a, 40, -58), polar(a, 6, -44), 1.2, "grey", 6)
        m.rod(polar(a, 40, -58), polar(a + 120, 40, -58), .9, "grey", 6)
        m.solid.rod(polar(a, 14, -6), polar(a, 40, -58), 2.6, "dark", 4)
        m.solid.rod(polar(a, 40, -58), polar(a, 46, -112), 2.6, "dark", 4)
        m.rod(polar(a, 46, -108), polar(a, 46, -116), 6, "dark", 8, 8)
        m.light(polar(a, 41, -57), "amber")
    m.done("foot_drill")


ALL = {"drum": drum, "nose": nose, "bell": bell, "cabinet": cabinet, "terminal": terminal, "racks": racks, "triad": triad, "tube": tube, "lens": lens,
       "coil": coil, "lantern": lantern, "insulator": insulator, "gantry": gantry, "cranes": cranes, "hook": hook, "rig": rig, "derrick": derrick, "drill": drill}

if __name__ == "__main__":
    os.makedirs(pieces.OUT, exist_ok=True)
    for ob in list(bpy.data.objects):
        bpy.data.objects.remove(ob)
    wanted = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else list(ALL)
    for name in wanted:
        ALL[name]()
