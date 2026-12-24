# Gives Synty's transport a hangar: cuts the starboard containers' lower halves out of the hull, makes them the leaves
# of its doors, and builds the hangar behind them.
#
#   blender -b --factory-startup -P tools/big_ship/build_transport.py
#
# Writes assets/synty/cut/SM_Ship_Transport_01_Hangar.glb, in the ship's frame as Godot has it (-Z the bow, +X
# starboard, metres, the middle of the ship at the origin):
#   Hull                 the ship, with the hangar's mouth in its starboard side
#   Leaf1 .. Leaf4       the doors' leaves, fore to aft, each with its inner face, its ribs and the anchors of its arms;
#                        their origins are on their hinges (LeafDoor turns them there)
#   Room, RoomGlass      the hangar: Synty's walls, made longer by repeating their middle (never stretched), a deck and
#                        a roof with beams and lamps of our own
#
# It checks its own work, and fails if it doesn't hold: no piece of the hull or of the shut leaves is in the hangar's
# room; no leaf goes into the hull on its way open; open, the leaves leave the mouth clear from the deck to CLEAR above it.

import bmesh, bpy, math, os, re, sys
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "station_bay"))
from atlas import SYNTY, CUT, export, uv

OUTPUT = os.path.join(CUT, "SM_Ship_Transport_01_Hangar.glb")

# The hangar, in metres of the ship: x starboard, y up, z towards the bow
FLOOR, TOP = -9.6, 1.9                  # its deck and the lintel of its mouth
INNER, MOUTH = -6.6, 21.0               # its inner wall; what of the containers is further out than this is a leaf
AFT, FORE = -24.4, 18.4
SKIN = 22.6                             # the leaves' inner face
LEAF = 11.0                             # a leaf's length, as a container's
SEAL = 1.34                             # how much of the gap to the next leaf each one covers
HINGE = 23.4                            # x of the leaves' hinges, at the lintel
# How a leaf opens (LeafDoor has the same): first out from the hull, then up as it turns
OUT, LIFT, TURN, OUT_BY = 1.6, 1.5, 90.0, 0.2
CLEAR = 11.3                            # the least the open mouth must leave clear above the deck

SWATCH = {"dark": (1140, 708), "steel": (1236, 660), "deck": (324, 36), "amber": (608, 1980), "lamp": (544, 1980)}


def at(x, y, z):
    """The ship's frame to Blender's."""
    return Vector((x, z, y))


def ship(p):
    return Vector((p.x, p.z, p.y))


# Synty's models look at Blender's -Y once imported; the ship's bow is at +Y here
TURNED = Matrix.Rotation(math.pi, 4, 'Z')
UNITY = Matrix(((-1, 0, 0, 0), (0, 0, -1, 0), (0, 1, 0, 0), (0, 0, 0, 1)))


def load(name):
    """The meshes of an FBX, their transforms applied, bow at +Y: [(name, mesh)]"""
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=os.path.join(SYNTY, name + ".fbx"))
    bpy.context.view_layer.update()
    new, out = [o for o in bpy.data.objects if o not in before], []
    for o in new:
        if o.type == 'MESH':
            mesh = o.data.copy()
            mesh.transform(o.matrix_world)
            out.append((o.name.split('.')[0], mesh))
    for o in new:
        bpy.data.objects.remove(o)
    return out


def bisect(bm, point, normal, clear=False):
    bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], plane_co=at(*point), plane_no=at(*normal), clear_outer=clear)


def middle(face):
    return ship(face.calc_center_median())


def drop(bm, faces):
    bmesh.ops.delete(bm, geom=faces, context='FACES')


def link(name, mesh):
    o = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(o)
    return o


def join(name, objects):
    for o in bpy.data.objects:
        o.select_set(False)
    for o in objects:
        o.select_set(True)
        layers = o.data.uv_layers               # one UV layer, named alike, or joining loses some
        while len(layers) > 1:
            layers.remove(layers[-1])
        layers[0].name = "UVMap"
    bpy.context.view_layer.objects.active = objects[0]
    if len(objects) > 1:
        bpy.ops.object.join()
    o = bpy.context.view_layer.objects.active
    o.name = o.data.name = name
    o.data.materials.clear()
    o.data.materials.append(bpy.data.materials.get("Synty") or bpy.data.materials.new("Synty"))
    for p in o.data.polygons:
        p.material_index = 0
    return o


def box(lo, hi, look):
    """A box between two corners of the ship's frame, of one colour of the atlas."""
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1)
    for v in bm.verts:
        v.co = at(*(l if c < 0 else h for l, h, c in zip(lo, hi, (v.co.x, v.co.z, v.co.y))))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    layer = bm.loops.layers.uv.new("UVMap")
    for f in bm.faces:
        for l in f.loops:
            l[layer].uv = uv(SWATCH[look])
    mesh = bpy.data.meshes.new("box")
    bm.to_mesh(mesh)
    bm.free()
    return link("box", mesh)


bpy.ops.wm.read_factory_settings(use_empty=True)

# ---------- the hull and its leaves ----------
hull, leaves = [], []
for name, mesh in load("SM_Ship_Transport_01"):
    mesh.transform(TURNED)
    bm = bmesh.new()
    bm.from_mesh(mesh)
    points = [ship(v.co) for v in bm.verts]
    z0, z1 = min(p.z for p in points), max(p.z for p in points)
    starboard = sum(p.x for p in points) > 0
    if "Pod" in name and starboard:
        fore, aft = z1 > 18, z0 < -24
        for y in (FLOOR, TOP):
            bisect(bm, (0, y, 0), (0, 1, 0))
        bisect(bm, (MOUTH, 0, 0), (1, 0, 0))
        leaf = bm.copy()
        is_leaf = lambda p: p.x > MOUTH and FLOOR < p.y < TOP
        drop(leaf, [f for f in leaf.faces if not is_leaf(middle(f))])
        # The containers' ends at the hangar's ends stay: they are its outer walls
        drop(bm, [f for f in bm.faces if is_leaf(middle(f)) or (FLOOR < middle(f).y < TOP and
             not (fore and middle(f).z > z1 - 1.7) and not (aft and middle(f).z < z0 + 1.7))])
        bisect(leaf, (SKIN, 0, 0), (-1, 0, 0), True)        # what is behind its inner face is not seen
        leaf_mesh = bpy.data.meshes.new("leaf")
        leaf.to_mesh(leaf_mesh)
        leaf.free()
        a, b = z0 + 0.15, z1 - 0.15
        lo, hi = FLOOR + 0.1, TOP - 0.15
        parts = [link("leaf", leaf_mesh), box((SKIN, lo, a), (SKIN + 0.4, hi, b), "steel")]
        for y in (lo, (lo + hi) / 2 - 0.25, hi - 0.5):
            parts.append(box((SKIN - 0.35, y, a), (SKIN, y + 0.5, b), "dark"))
        for z in (a, (a + b) / 2 - 0.25, b - 0.5):
            parts.append(box((SKIN - 0.3, lo, z), (SKIN, hi, z + 0.5), "dark"))
        parts.append(box((SKIN - 0.37, lo + 0.52, a + 0.6), (SKIN, lo + 0.62, b - 0.6), "amber"))
        if not aft:                     # the gap to the next one aft, shut by a strip of its own
            parts += [box((SKIN, lo, a - SEAL), (SKIN + 0.3, hi, a), "steel"), box((SKIN + 0.3, lo, a - SEAL + 0.3), (SKIN + 0.45, hi, a - 0.3), "dark")]
        leaves.append((-(z0 + z1) / 2, parts))
    elif "Pod" not in name:
        for y in (FLOOR - 0.6, TOP + 0.6):
            bisect(bm, (0, y, 0), (0, 1, 0))
        bisect(bm, (INNER - 0.2, 0, 0), (1, 0, 0))
        drop(bm, [f for f in bm.faces if AFT - 0.1 < middle(f).z < FORE + 0.1 and FLOOR - 0.6 < middle(f).y < TOP + 0.6 and middle(f).x > INNER - 0.2])
    bm.to_mesh(mesh)
    bm.free()
    hull.append(link(name, mesh))
hull = join("Hull", hull)
leaves.sort(key=lambda l: l[0])
doors = []
for i, (_, parts) in enumerate(leaves):
    o = join(f"Leaf{i + 1}", parts)
    zs = [ship(v.co).z for v in o.data.vertices]
    zs.append(max(zs) - LEAF)           # (its strip is no part of its length)
    zs = [z for z in zs if z >= max(zs) - LEAF - 0.01]
    hinge = at(HINGE, TOP, (min(zs) + max(zs)) / 2)
    o.data.transform(Matrix.Translation(-hinge))
    o.location = hinge
    doors.append(o)
    print(f"{o.name}: hinge at z {-(min(zs) + max(zs)) / 2:.2f} (Godot), {max(zs) - min(zs):.2f} m long")

# ---------- the hangar ----------
room, glass = [], []
hangar = load("SM_Bld_Hangar_01")
for sign in (-1, 1):
    # Two of it, each up to the middle, moved apart: its length grows, its walls don't stretch
    place = UNITY @ Matrix.Translation((8.6, FLOOR, -3.0 + 1.3 * sign)) @ Matrix.Rotation(math.radians(90), 4, (0, 1, 0)) @ UNITY.inverted()
    for name, source in hangar:
        if any(k in name for k in ("HangerDoor", "HangerFloor", "Ceiling")):
            continue
        mesh = source.copy()
        mesh.transform(TURNED @ place)
        bm = bmesh.new()
        bm.from_mesh(mesh)
        bisect(bm, (0, 0, -3.0), (0, 0, -sign), True)
        bisect(bm, (0, TOP, 0), (0, 1, 0), True)
        bisect(bm, (MOUTH - 1, 0, 0), (1, 0, 0), True)
        bm.to_mesh(mesh)
        bm.free()
        if not mesh.polygons:
            continue
        (glass if "Glass" in name else room).append(link(name, mesh))
        ps = [ship(v.co) for v in mesh.vertices]
        print(f"  {name} ({sign:+d}): x {min(p.x for p in ps):.1f}..{max(p.x for p in ps):.1f} "
              f"y {min(p.y for p in ps) - FLOOR:.1f}..{max(p.y for p in ps) - FLOOR:.1f} above the deck, z {-max(p.z for p in ps):.1f}..{-min(p.z for p in ps):.1f} (Godot)")
room += [box((INNER, FLOOR - 0.5, AFT), (SKIN - 0.4, FLOOR, FORE), "deck"), box((INNER, TOP, AFT), (SKIN, TOP + 0.5, FORE), "dark"),
         box((SKIN - 1.0, FLOOR - 0.45, AFT), (SKIN - 0.38, FLOOR + 0.03, FORE), "amber")]
for z in (AFT, FORE - 0.8):
    room.append(box((MOUTH - 1, FLOOR, z), (SKIN - 0.4, TOP, z + 0.8), "dark"))
for z in range(-23, 18, 8):
    room += [box((INNER, TOP - 0.5, z), (SKIN - 1.5, TOP, z + 0.6), "steel"), box((1, TOP - 0.56, z + 0.15), (17, TOP - 0.5, z + 0.45), "lamp")]
room, glass = join("Room", room), join("RoomGlass", glass)

# ---------- the checks ----------
bpy.context.view_layer.update()
failed = []


def triangles(o, m=None):
    m = m or o.matrix_world
    o.data.calc_loop_triangles()
    vs = [ship(m @ v.co) for v in o.data.vertices]
    return vs, [tuple(t.vertices) for t in o.data.loop_triangles]


def inside(o, lo, hi, m=None):
    """How many triangles of an object reach into a box."""
    vs, tris = triangles(o, m)
    n = 0
    for t in tris:
        poly = [vs[i] for i in t]
        for axis in range(3):
            for limit, side in ((lo[axis], 1), (hi[axis], -1)):
                cut = []
                for i, p in enumerate(poly):
                    q = poly[i - 1]
                    a, b = side * (q[axis] - limit), side * (p[axis] - limit)
                    if (a > 0) != (b > 0):
                        cut.append(q + (p - q) * (a / (a - b)))
                    if b > 0:
                        cut.append(p)
                poly = cut
                if not poly:
                    break
            if not poly:
                break
        n += len(poly) > 2
    return n


def pose(o, k):
    """Where a leaf is at k of its way open."""
    out = min(k / OUT_BY, 1) * OUT
    turn = max(k - OUT_BY, 0) / (1 - OUT_BY)
    s = turn * turn * (3 - 2 * turn)
    angle = math.radians(TURN) * s
    return Matrix.Translation(o.location + at(out, LIFT * (1 - math.cos(angle)), 0)) @ Matrix.Rotation(-angle, 4, 'Y')


e = 0.02
for o in [hull] + doors:
    n = inside(o, (INNER + e, FLOOR + e, AFT + e), (SKIN - 0.45, TOP - e, FORE - e))
    if n:
        ps = [p for p in triangles(o)[0] if INNER < p.x < SKIN - 0.45 and FLOOR < p.y < TOP and AFT < p.z < FORE]
        failed.append(f"{o.name}: {n} triangles inside the hangar, vertices such as {[tuple(round(c, 2) for c in p) for p in ps[:4]]}")
vs, tris = triangles(hull)
body = BVHTree.FromPolygons(vs, tris)
rvs, rtris = triangles(room)
walls = BVHTree.FromPolygons(rvs, rtris)
for o in doors:
    worst = {}
    for step in range(3, 21):
        lvs, ltris = triangles(o, pose(o, step / 20))
        tree = BVHTree.FromPolygons(lvs, ltris)
        for what, other in (("the hull", body), ("the hangar", walls)):
            hits = len(tree.overlap(other))
            if hits:
                worst.setdefault(what, []).append((step / 20, hits))
    for what, w in worst.items():
        failed.append(f"{o.name} goes into {what} at {w}")
    n = inside(o, (INNER, FLOOR, AFT), (60, FLOOR + CLEAR, FORE), pose(o, 1))
    if n:
        failed.append(f"{o.name}, open: {n} triangles under {CLEAR} m")
    low = min(p.y for p in triangles(o, pose(o, 1))[0])
    print(f"{o.name}, open: its lowest point {low - FLOOR:.2f} m above the deck")
for f in failed:
    print("FAILED", f)
if failed:
    sys.exit(1)
for o in (hull, room, glass, *doors):
    print(f"{o.name}: {len(o.data.loop_triangles) or len(o.data.polygons)} triangles")
export([hull, room, glass, *doors], OUTPUT)
print("Written", OUTPUT)
