"""The production modules as they are seen from outside a station:

    blender -b --factory-startup -P tools/station_modules/build_pieces.py

Writes one glb per kind to assets/stations/pieces/ (our own geometry; the faces point at
swatches and panels of Synty's atlas and carry no texture: the scene paints them with the
station's material, so they take each station's colours). Every piece hangs from the same
neck: in Godot its foot is at the origin, on the station's hull, and it reaches out along
-Z (a ModuleSlot's forward), at most 26 m to each side of it. In Blender that is +Y, up is +Z.
"""
import math
import os
import random
import bpy
from mathutils import Matrix, Vector

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
OUT = os.path.join(ROOT, "assets", "stations", "pieces")

# Atlas (PolygonSciFiSpace_Texture_*): flat swatches (u, v) and panels (u0, v0, u1, v1, metres across), v from the top
FLAT = {"dark": (.415, .60), "grey": (.415, .58), "accent": (.80, .64), "pale": (.93, .60), "leaf": (.155, .68), "copper": (.195, .56), "black": (.0645, .9834), "ochre": (.457, .6758),
        "white": (.265, .967), "orange": (.297, .967), "blue": (.328, .967), "amber": (.36, .967), "green": (.39, .967), "red": (.42, .967), "teal": (.45, .967)}
PANEL = {"plate": (.182, .085, .495, .305, 44), "tech": (.51, .33, .765, .98, 40), "mesh": (.507, .005, .705, .172, 26),
         "grate": (.83, .02, .99, .36, 20), "pipes": (.78, .78, .99, .99, 20), "hazard": (.44, .615, .495, .915, 6)}
LIT = (.516, .187, .598, .206)          # a row of lit windows
WEAR = 90.0                             # metres across the station's second mask (its panel lines and wear)

NECK, WIDE = 20.0, 13.0                 # the neck's length, half a body's width


class Mesh:
    def __init__(self):
        self.v, self.f, self.uv, self.wear = [], [], [], []

    @staticmethod
    def flat(pts):
        """A face's points on its own plane: along it, up it, and its normal."""
        n = (pts[1] - pts[0]).cross(pts[2] - pts[1]).normalized()
        side = Vector((0, 0, 1)).cross(n) if abs(n.z) < .9 else Vector((1, 0, 0))
        side.normalize()
        up = n.cross(side)
        return [p.dot(side) for p in pts], [p.dot(up) for p in pts], n

    def face(self, pts, skin, window=None):
        pts = [Vector(p) for p in pts]
        at = len(self.v)
        self.v += pts
        self.f.append(list(range(at, at + len(pts))))
        if window:
            u0, v0, u1, v1 = window
            uv = [(u0, v1), (u1, v1), (u1, v0), (u0, v0)]
        elif skin in FLAT:
            u, v = FLAT[skin]                   # not one point: light needs each face to have some extent on the atlas
            a, b, _ = self.flat(pts)
            k = .003 / max(max(a) - min(a), max(b) - min(b), .1)
            uv = [(u + (x - min(a)) * k, v + (max(b) - y) * k) for x, y in zip(a, b)]
        else:
            u0, v0, u1, v1, metres = PANEL[skin]
            a, b, _ = self.flat(pts)
            k = (u1 - u0) / metres
            k = min(k, (u1 - u0) / max(max(a) - min(a), .1), (v1 - v0) / max(max(b) - min(b), .1))
            random.seed(round(pts[0].x * 7 + pts[0].y * 13 + pts[0].z * 29))
            ou = u0 + random.random() * ((u1 - u0) - (max(a) - min(a)) * k)
            ov = v0 + random.random() * ((v1 - v0) - (max(b) - min(b)) * k)
            uv = [(ou + (x - min(a)) * k, ov + (max(b) - y) * k) for x, y in zip(a, b)]
        self.uv.append(uv)
        a, b, _ = self.flat(pts)
        self.wear.append([(x / WEAR, y / WEAR) for x, y in zip(a, b)])

    def loft(self, rings, skin, caps=True, cap=None, inside=False):
        """A skin through rings of points, closed at its ends or not, facing out (or in)."""
        made = []
        for a, b in zip(rings, rings[1:]):
            n = len(a)
            made += [([a[i], a[(i + 1) % n], b[(i + 1) % n], b[i]], skin) for i in range(n)]
        if caps:
            made += [(list(reversed(rings[0])), cap or skin), (list(rings[-1]), cap or skin)]
        volume = 0.0
        flat = [Vector(p) for r in rings for p in r]
        middle = sum(flat, Vector()) / len(flat)
        for pts, _ in made:
            q = [Vector(p) - middle for p in pts]
            for i in range(1, len(q) - 1):
                volume += q[0].dot(q[i].cross(q[i + 1]))
        for pts, s in made:
            self.face(pts if (volume > 0) != inside else list(reversed(pts)), s)

    def box(self, lo, hi, skin, bevel=0.0, cap=None):
        """A box along Y, its long edges cut."""
        x0, y0, z0 = lo
        x1, y1, z1 = hi
        b = bevel
        ring = [(x0 + b, z0), (x1 - b, z0), (x1, z0 + b), (x1, z1 - b), (x1 - b, z1), (x0 + b, z1), (x0, z1 - b), (x0, z0 + b)] if b else [(x0, z0), (x1, z0), (x1, z1), (x0, z1)]
        self.loft([[(x, y1, z) for x, z in ring], [(x, y0, z) for x, z in ring]], skin, cap=cap)

    def rod(self, a, b, r, skin, sides=8, r2=None, cap=None):
        a, b = Vector(a), Vector(b)
        d = (b - a).normalized()
        s = d.orthogonal().normalized()
        t = d.cross(s)
        def ring(c, q): return [c + (s * math.cos(2 * math.pi * i / sides) + t * math.sin(2 * math.pi * i / sides)) * q for i in range(sides)]
        self.loft([ring(a, r), ring(b, r if r2 is None else r2)], skin, cap=cap)

    def ball(self, c, r, skin, sides=12, rings=6, axis=(0, 0, 1), long=0.0):
        """A ball, or a capsule with that much straight between its ends."""
        d = Vector(axis).normalized()
        s = d.orthogonal().normalized()
        t = d.cross(s)
        c = Vector(c)
        out = []
        for k in range(rings + 1):
            a = -math.pi / 2 + math.pi * k / rings
            q, h = max(math.cos(a), .02) * r, math.sin(a) * r + (long / 2 if a > .01 else -long / 2 if a < -.01 else 0)
            if abs(a) <= .01 and long:
                for e in (-long / 2, long / 2):
                    out.append([c + d * e + (s * math.cos(2 * math.pi * i / sides) + t * math.sin(2 * math.pi * i / sides)) * q for i in range(sides)])
            else:
                out.append([c + d * h + (s * math.cos(2 * math.pi * i / sides) + t * math.sin(2 * math.pi * i / sides)) * q for i in range(sides)])
        self.loft(out, skin)

    def windows(self, y0, y1, x, z, tall=1.4):
        """A row of lit windows on both sides of a body."""
        n = max(1, round((y1 - y0) / 7))
        w = (y1 - y0) / n
        for s in (-1, 1):
            for i in range(n):
                a, b = y0 + i * w + .5, y0 + (i + 1) * w - .5
                p = [(s * (x + .15), a, z), (s * (x + .15), b, z), (s * (x + .15), b, z + tall), (s * (x + .15), a, z + tall)]
                self.face(p if s > 0 else [p[1], p[0], p[3], p[2]], None, LIT)

    def neck(self, to=NECK):
        self.rod((0, -8, 0), (0, to, 0), 4.2, "tech")
        for y in (0, to - 1.5):
            self.rod((0, y, 0), (0, y + 1.5, 0), 6.0, "grey")
        for a in range(4):
            x, z = 5 * math.cos(math.pi / 4 + a * math.pi / 2), 5 * math.sin(math.pi / 4 + a * math.pi / 2)
            self.rod((x, -4, z), (x, to, z), .5, "pale", 6)

    def body(self, y0, y1, w=WIDE, low=-9.0, high=9.0, skin="plate"):
        self.box((-w, y0, low), (w, y1, high), skin, 3.0, "tech")
        for y in (y0 + 1, (y0 + y1) / 2 - 1, y1 - 3):
            self.box((-w - .8, y, low - .8), (w + .8, y + 2, high + .8), "dark", 3.2)

    def light(self, at, skin="red"):
        x, y, z = at
        self.box((x - .5, y - .5, z), (x + .5, y + .5, z + 1), skin)

    def done(self, name):
        me = bpy.data.meshes.new(name)
        me.from_pydata([v[:] for v in self.v], [], self.f)
        a, b = me.uv_layers.new(name="UVMap"), me.uv_layers.new(name="Mask")
        i = 0
        for uv, wear in zip(self.uv, self.wear):
            for (u, v), w in zip(uv, wear):
                a.data[i].uv = (u, 1 - v)
                b.data[i].uv = w
                i += 1
        ob = bpy.data.objects.new(name, me)
        bpy.context.scene.collection.objects.link(ob)
        bpy.ops.object.select_all(action="DESELECT")
        ob.select_set(True)
        bpy.context.view_layer.objects.active = ob
        lo = [min(v[k] for v in self.v) for k in range(3)]
        hi = [max(v[k] for v in self.v) for k in range(3)]
        print(name, len(self.f), "faces", [round(x) for x in lo], [round(x) for x in hi])
        bpy.ops.export_scene.gltf(filepath=os.path.join(OUT, name + ".glb"), export_format="GLB", use_selection=True, export_materials="NONE", export_yup=True)


def solar():
    m = Mesh()
    m.neck(26)
    m.box((-6, 26, -6), (6, 38, 6), "plate", 2, "tech")
    m.rod((0, 38, 0), (0, 86, 0), 1.4, "grey")
    for y in (44, 58, 72):
        for s in (-1, 1):
            m.rod((0, y + 6, 0), (s * 25, y + 6, 0), .6, "pale", 6)
            tilt = 2.2
            a, b = (s * 3, s * 25)
            p = [(min(a, b), y, -tilt), (max(a, b), y, -tilt), (max(a, b), y + 12, tilt), (min(a, b), y + 12, tilt)]
            m.face(p, "mesh")
            m.face([Vector(q) - Vector((0, 0, .5)) for q in reversed(p)], "dark")
            for k in range(4):
                x0 = min(a, b) + k * 5.5 + .5
                f = lambda t: -tilt + 2 * tilt * t / 12 + .12
                m.face([(x0, y + 1, f(1)), (x0 + 4.5, y + 1, f(1)), (x0 + 4.5, y + 11, f(11)), (x0, y + 11, f(11))], "accent")
    m.light((0, 86, 0))
    m.done("solar")


def tanks(name, balls):
    m = Mesh()
    m.neck()
    m.body(20, 32, 11, -7, 7)
    m.windows(22, 30, 11.6, 1)
    m.rod((0, 32, 0), (0, 74, 0), 2.2, "tech")
    if balls:
        for y in (43, 65):
            for s in (-1, 1):
                m.ball((s * 12.5, y, 0), 10, "pale", 14, 8)
                m.rod((s * 12.5, y - .8, 0), (s * 12.5, y + .8, 0), 10.4, "accent", 14)
                m.rod((0, y, 0), (s * 4, y, 0), 1.4, "grey")
    else:
        for x, z in ((-8, -7), (8, -7), (-8, 7), (8, 7)):
            m.ball((x, 55, z), 6.6, "pale", 12, 6, (0, 1, 0), 24)
            for y in (45, 55, 65):
                m.rod((x, y - .7, z), (x, y + .7, z), 7, "accent" if y == 55 else "dark", 12)
    m.box((-5, 74, -5), (5, 80, 5), "tech", 1.5)
    m.light((0, 78, 5))
    m.done(name)


def greenhouse():
    m = Mesh()
    m.neck()
    m.body(20, 72, 14, -9, 1)
    m.windows(23, 69, 14.6, -5)
    n = 8
    arc = [(14 * math.cos(math.pi * i / n), 1 + 13 * math.sin(math.pi * i / n)) for i in range(n + 1)]
    for k in range(6):
        a, b = 21 + k * 8.4, 21 + (k + 1) * 8.4
        for i in range(n):
            (x0, z0), (x1, z1) = arc[i], arc[i + 1]
            m.face([(x0, a + .5, z0), (x0, b - .5, z0), (x1, b - .5, z1), (x1, a + .5, z1)], "white" if i in (3, 4) and k % 2 else "leaf")
        for y in (a, b):
            for i in range(n):
                (x0, z0), (x1, z1) = arc[i], arc[i + 1]
                m.rod((x0 * 1.02, y, z0), (x1 * 1.02, y, z1), .55, "pale", 5)
    for y in (20.6, 72):
        ring = [(x, y, z) for x, z in arc]
        m.face(ring if y > 50 else list(reversed(ring)), "plate")
        m.face(list(reversed(ring)) if y > 50 else ring, "plate")
    m.light((0, 46, 14.6))
    m.done("greenhouse")


def mine():
    m = Mesh()
    m.neck()
    m.body(20, 48, 13, -9, 9)
    m.windows(22, 46, 13.6, 3)
    # the hopper, its mouth open upwards, and the bucket conveyors that feed it
    lo = [(-5, 26, 9), (5, 26, 9), (5, 40, 9), (-5, 40, 9)]
    hi = [(-14, 20, 22), (14, 20, 22), (14, 47, 22), (-14, 47, 22)]
    m.loft([lo, hi], "hazard", False)
    m.loft([[(x * .93, 33.5 + (y - 33.5) * .93, z) for x, y, z in hi], [(x * .93, 33.5 + (y - 33.5) * .93, z) for x, y, z in lo]], "black", False, inside=True)
    for s in (-1, 1):
        a, b = Vector((s * 8, 46, -2)), Vector((s * 16, 86, -14))
        m.rod(a, b, 2.2, "tech", 4)
        for k in range(8):
            c = a.lerp(b, (k + .5) / 8)
            m.box((c.x - 2.6, c.y - 1.6, c.z + 1.6), (c.x + 2.6, c.y + 1.6, c.z + 3.6), "accent" if k % 2 else "dark", .5)
        m.rod(b, b + Vector((s * 1, 7, -2)), 5, "grey", 8, 1.5)
    m.light((0, 48, 9))
    m.done("mine")


def smelter():
    m = Mesh()
    m.neck()
    m.body(20, 58, 15, -10, 8, "tech")
    m.windows(22, 38, 15.6, 2)
    for s in (-1, 1):
        for k in range(5):
            y = 42 + k * 3
            m.face([(s * 15.3, y, -4), (s * 15.3, y + 1.8, -4), (s * 15.3, y + 1.8, 4), (s * 15.3, y, 4)][::s], "orange")
        for k in range(6):                               # radiators
            m.box((s * 20.5 - 4.5, 24 + k * 5.4, -9), (s * 20.5 + 4.5, 24.6 + k * 5.4, 5), "accent")
    for y in (28, 39, 50):                               # stacks
        m.rod((0, y, 8), (0, y, 26), 4.2, "plate", 10, 3.2, "black")
        m.rod((0, y, 24), (0, y, 25.2), 3.9, "dark", 10)
        m.rod((0, y, 26), (0, y, 26.1), 2.4, "orange", 10)
    m.box((-9, 58, -7), (9, 66, 4), "pipes", 2)
    m.light((9, 56, 8))
    m.done("smelter")


def factory(name, long, crane):
    m = Mesh()
    m.neck()
    end = 20 + long
    m.body(20, end, 16, -10, 7)
    m.windows(22, end - 2, 16.6, -1)
    m.windows(22, end - 2, 16.6, -6)
    n = round(long / 9)
    for k in range(n):                                   # a sawtooth roof, its glass to one side
        a, b = 21 + k * (long - 2) / n, 21 + (k + 1) * (long - 2) / n - .4
        m.face([(-13, a, 7), (13, a, 7), (13, b, 13), (-13, b, 13)], "accent" if k % 3 == 0 else "plate")
        m.face([(13, b, 7), (-13, b, 7), (-13, b, 13), (13, b, 13)], "dark")
        for x in (-9, 0, 9):
            m.face([(x + 4, b + .1, 8.2), (x - 4, b + .1, 8.2), (x - 4, b + .1, 11.8), (x + 4, b + .1, 11.8)], None, LIT)
        m.face([(13, a, 7), (13, b, 7), (13, b, 13)], "dark")
        m.face([(-13, b, 7), (-13, a, 7), (-13, b, 13)], "dark")
    for s in (-1, 1):
        m.rod((s * 11, 24, -10), (s * 11, end - 4, -10), 2, "pipes", 6)
    if crane:                                            # a travelling crane over an open dock
        for s in (-1, 1):
            m.box((s * 21 - 1.2, 24, -11), (s * 21 + 1.2, end + 22, -8.6), "grey")
            m.box((s * 21 - 1.5, end + 8, -11), (s * 21 + 1.5, end + 12, 16), "hazard")
            for y in (28, end - 6):
                m.box((min(s * 15, s * 21), y, -10.6), (max(s * 15, s * 21), y + 1.6, -9), "dark")
        m.box((-22, end + 8, 14), (22, end + 12, 18), "hazard")
        m.box((-3, end + 7, 9), (3, end + 13, 14), "dark")
        m.rod((0, end + 10, 9), (0, end + 10, 2), .4, "black", 5)
        m.box((-7, end + 3, -6), (7, end + 19, 2), "pale", 2, "tech")
    m.light((0, end - 1, 13))
    m.done(name)


def lab(name, dishes):
    m = Mesh()
    m.neck()
    def ring(y, r, n=12): return [(r * math.cos(2 * math.pi * (i + .5) / n), y, r * math.sin(2 * math.pi * (i + .5) / n)) for i in range(n)]
    for y0, y1, r, skin in ((20, 26, 12, "tech"), (26, 38, 15, "plate"), (40, 52, 15, "plate"), (52, 58, 12, "tech")):
        m.loft([ring(y1, r * (.8 if y1 == 58 else 1)), ring(y0, r * (.8 if y0 == 20 else 1))], skin, cap="dark")
    n = 12
    a, b = ring(38, 14.2), ring(40, 14.2)
    for i in range(n):
        j = (i + 1) % n
        m.face([b[i], b[j], a[j], a[i]], "teal" if dishes else "white")
    for y in (31, 45):
        a, b = ring(y, 15.15), ring(y + 1.6, 15.15)
        for i in range(n):
            if i % 3:
                j = (i + 1) % n
                m.face([b[i], b[j], a[j], a[i]], None, LIT)
    if dishes:
        for s, y, r in ((1, 30, 8), (-1, 46, 6)):
            c = Vector((s * 4, y, 13))
            m.rod(c, c + Vector((0, 0, 4)), 1, "grey", 6)
            q = c + Vector((0, 0, 4 + r * .4))
            m.rod(q - Vector((0, 0, r * .4)), q + Vector((s * r * .15, 0, r * .25)), r * .25, "pale", 12, r, "accent")
            m.rod(q, q + Vector((s * 1, 0, r * .9)), .3, "dark", 5)
        m.rod((0, 58, 0), (0, 80, 0), .5, "pale", 6)
        m.light((0, 80, 0))
    else:
        for x in (-5, 5):
            m.box((x - 3.5, 29, 13), (x + 3.5, 49, 17), "grate", 1)
        m.ball((0, 60, 0), 6, "accent", 10, 6)
        m.light((0, 54, 13), "teal")
    m.done(name)


def coils():
    m = Mesh()
    m.neck()
    m.body(20, 34, 12, -8, 8)
    m.windows(22, 32, 12.6, 1)
    m.rod((0, 34, 0), (0, 78, 0), 5, "tech", 10)
    for k in range(4):
        y = 41 + k * 9.5
        n, r, q = 14, 13.5, 2.6
        rings = []
        for i in range(n + 1):
            a = 2 * math.pi * i / n
            c, out = Vector((r * math.cos(a), y, r * math.sin(a))), Vector((math.cos(a), 0, math.sin(a)))
            rings.append([c + (out * math.cos(2 * math.pi * j / 6) + Vector((0, 1, 0)) * math.sin(2 * math.pi * j / 6)) * q for j in range(6)])
        m.loft(rings, "copper" if k % 2 else "accent", False)
        for a in range(3):
            t = 2 * math.pi * a / 3 + .5
            m.rod((4 * math.cos(t), y, 4 * math.sin(t)), (12 * math.cos(t), y, 12 * math.sin(t)), .9, "grey", 6)
    m.box((-6, 78, -6), (6, 83, 6), "dark", 2)
    m.light((0, 80, 6))
    m.done("coils")


def slipway():
    m = Mesh()
    m.neck()
    m.body(20, 36, 18, -10, 10)
    m.windows(22, 34, 18.6, 3)
    m.windows(22, 34, 18.6, -5)
    for x in (-22, 22):
        for z in (-15, 15):
            m.rod((x, 28, z), (x, 100, z), 1.5, "hazard", 4)
            m.rod((x * .75, 30, z * .6), (x, 34, z), 1.5, "dark", 4)
    for k in range(6):
        y = 40 + k * 12
        for z in (-15, 15):
            m.rod((-22, y, z), (22, y, z), .9, "grey", 4)
        for x in (-22, 22):
            m.rod((x, y, -15), (x, y, 15), .9, "grey", 4)
            if k < 5:
                m.rod((x, y, -15 if k % 2 else 15), (x, y + 12, 15 if k % 2 else -15), .6, "dark", 4)
            m.light((x, y, 15.6), "amber")
    # a hull on it: its frames, plated half way
    def rib(y, w, h): return [(-w, y, -h * .5), (-w * .6, y, -h), (w * .6, y, -h), (w, y, -h * .5), (w * .8, y, h * .6), (-w * .8, y, h * .6)]
    ribs = [rib(42 + i * 7, 9 - abs(i - 3) * .9, 7 - abs(i - 3) * .5) for i in range(8)]
    m.loft([list(r) for r in reversed(ribs[:4])], "pale", cap="dark")
    for r in ribs[4:]:
        for i in range(6):
            m.rod(r[i], r[(i + 1) % 6], .5, "pale", 4)
    for i in range(6):
        for a, b in zip(ribs[3:], ribs[4:]):
            m.rod(a[i], b[i], .35, "grey", 4)
    m.done("slipway")


STACKS = 12                             # how many loads of materials a yard shows


def yard():
    """What stands at a place while a module goes up there: a cage of trusses round where it will be, and the loads of
    materials that pile up beside it, one mesh each."""
    m = Mesh()
    posts = [(-19, -14), (19, -14), (19, 14), (-19, 14)]
    levels = [6, 20, 34, 48, 62]
    for x, z in posts:
        m.rod((x, 0, z), (x, 66, z), 1.0, "ochre", 6)
    for i, y in enumerate(levels):
        for k in range(4):
            a, b = posts[k], posts[(k + 1) % 4]
            m.rod((a[0], y, a[1]), (b[0], y, b[1]), .7, "ochre", 6)
            if i:
                p, q = (a, b) if (i + k) % 2 else (b, a)
                m.rod((p[0], levels[i - 1], p[1]), (q[0], y, q[1]), .4, "dark", 4)
    m.box((-26, 2, -19), (26, 4.5, 19), "grate", cap="dark")
    m.box((-40, 6, -17), (-22, 60, -15), "dark")        # the deck the loads lie on
    m.box((22, 6, -17), (40, 60, -15), "dark")
    for x, z in posts:
        m.light((x, 66, z), "red")
    # A crane over it
    m.box((-20, 40, 15), (20, 43, 18), "ochre")
    m.box((-4, 38, 14), (4, 45, 20), "dark")
    m.rod((0, 41.5, 14), (0, 41.5, 2), .3, "black", 4)
    m.done("yard")
    skins = ["pale", "copper", "plate", "dark", "leaf", "grey"]
    for n in range(STACKS):
        m = Mesh()
        side, row, high = (-1 if n % 2 else 1), n // 2 % 3, n // 6
        x0, y0, z0 = side * 31 - 7.5, 8 + row * 17, -15 + high * 8.2
        for i in range(2):
            m.box((x0 + i * 7.8, y0, z0), (x0 + i * 7.8 + 7.2, y0 + 15, z0 + 7.6), skins[(n + i * 2) % 6], .5, "dark")
        m.done(f"yard_load_{n + 1}")


def spine():
    """What carries a ring of modules below a station with no more hull to hang them from (up and down: Blender's Z)."""
    m = Mesh()
    m.rod((0, 0, 0), (0, 0, -52), 11, "tech", 12, cap="dark")
    for z in (0, -24, -48):
        m.rod((0, 0, z), (0, 0, z - 4), 14, "plate", 12)
    for i in range(6):
        a = math.pi / 3 * i
        m.rod((12.2 * math.cos(a), 12.2 * math.sin(a), -2), (12.2 * math.cos(a), 12.2 * math.sin(a), -50), 1, "pale", 6)
    m.rod((0, 0, -52), (0, 0, -60), 11, "accent", 12, 5)
    m.done("spine")


if __name__ == "__main__":
    os.makedirs(OUT, exist_ok=True)
    for ob in list(bpy.data.objects):
        bpy.data.objects.remove(ob)
    solar()
    tanks("tanks_gas", True)
    tanks("tanks_liquid", False)
    greenhouse()
    mine()
    smelter()
    factory("factory", 40, False)
    factory("factory_heavy", 52, True)
    lab("lab", False)
    lab("lab_dishes", True)
    coils()
    slipway()
    yard()
    spine()
