# Makes a construction ship out of Synty's massive transport: its middle is opened, and a frame with prefabricated
# sections, containers and four cranes takes its place.
#
#   blender -b --factory-startup -P tools/construction_ship/build_constructor.py
#
# Writes assets/synty/cut/SM_Ship_Constructor_01.glb, in the ship's frame as Godot has it (-Z the bow, metres), one mesh
# on Synty's atlas; and prints the boxes of its parts, for its hitboxes.

import bpy, bmesh, math, os, random, sys
from mathutils import Vector

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "station_bay"))
from atlas import SYNTY, CUT

OUTPUT = os.path.join(CUT, "SM_Ship_Constructor_01.glb")
AFT, FORE = -52, 60                     # the opening, along the hull
FLOOR, ROOF, SIDE = -44, 24, 27         # the frame's corners

# Flat places of the atlas, as its image has them (v down): the accent and the primary are the ones a livery repaints
SKIN = {"frame": (.287, .616), "hull": (.309, .623), "black": (.0645, .9834), "dark": (.415, .60), "grey": (.93, .60),
        "lamp": (.265, .967)}

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=os.path.join(SYNTY, "SM_Ship_Massive_Transport_01.fbx"))
hull = [o for o in bpy.data.objects if o.type == 'MESH'][0]
for o in bpy.data.objects:
    o.select_set(o == hull)
bpy.context.view_layer.objects.active = hull
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
while len(hull.data.uv_layers) > 1:
    hull.data.uv_layers.remove(hull.data.uv_layers[-1])
hull.data.uv_layers[0].name = "UV"
bpy.ops.object.mode_set(mode='EDIT')
bpy.ops.mesh.select_all(action='SELECT')
bpy.ops.mesh.separate(type='LOOSE')
bpy.ops.object.mode_set(mode='OBJECT')


def paint(mesh, skin):
    """Every face a small patch of that colour (light needs each face to have some extent on the atlas)."""
    layer = mesh.uv_layers[0] if mesh.uv_layers else mesh.uv_layers.new(name="UV")
    layer.name = "UV"
    u, v = SKIN[skin]
    for face in mesh.polygons:
        for n, i in enumerate(face.loop_indices):
            layer.data[i].uv = (u + .002 * (n in (1, 2)), 1 - v + .002 * (n in (2, 3)))


kept = []
for o in [o for o in bpy.data.objects if o.type == 'MESH']:
    p = [o.matrix_world @ Vector(c) for c in o.bound_box]
    lo, hi = [min(q[i] for q in p) for i in range(3)], [max(q[i] for q in p) for i in range(3)]
    middle = (lo[1] + hi[1]) / 2
    if hi[1] - lo[1] > 250:             # the hull itself: cut open between the two, under its spine
        bm = bmesh.new()
        bm.from_mesh(o.data)
        for y in (AFT, FORE):
            bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], plane_co=(0, y, 0), plane_no=(0, 1, 0))
        bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], plane_co=(0, 0, ROOF), plane_no=(0, 0, 1))
        gone = [f for f in bm.faces if AFT < f.calc_center_median().y < FORE and f.calc_center_median().z < ROOF]
        bmesh.ops.delete(bm, geom=gone, context='FACES')
        bmesh.ops.holes_fill(bm, edges=[e for e in bm.edges if e.is_boundary], sides=0)
        bm.to_mesh(o.data)
        bm.free()
    elif not (lo[2] >= ROOF and max(abs(lo[0]), abs(hi[0])) <= 16) and AFT - 4 < middle < FORE + 2:
        bpy.data.objects.remove(o)      # what hung on the part that is gone
        continue
    kept.append(o)


def done(o, skin):
    paint(o.data, skin)
    kept.append(o)
    return o


def box(a, b, skin):
    bpy.ops.mesh.primitive_cube_add(size=1, location=[(p + q) / 2 for p, q in zip(a, b)])
    o = bpy.context.object
    o.scale = [abs(q - p) for p, q in zip(a, b)]
    return done(o, skin)


def bar(p, q, width, skin):
    p, q = Vector(p), Vector(q)
    bpy.ops.mesh.primitive_cube_add(size=1, location=(p + q) / 2)
    o = bpy.context.object
    o.scale = (width, width, (q - p).length)
    o.rotation_mode = 'QUATERNION'
    o.rotation_quaternion = (q - p).to_track_quat('Z', 'Y')
    return done(o, skin)


# Bulkheads where it is opened
for y in (AFT, FORE):
    box((-30, y - 3, -46), (30, y + 3, 28), "dark")
for y in (AFT + 3.2, FORE - 3.2):
    box((-26, y - .3, -40), (26, y + .3, -38.5), "frame")
    box((-26, y - .3, 20), (26, y + .3, 21.5), "frame")

# The frame: four longerons and hoops, braced
for x, z in ((-SIDE, ROOF), (SIDE, ROOF), (-SIDE, FLOOR), (SIDE, FLOOR)):
    bar((x, AFT, z), (x, FORE, z), 3.2, "frame")
hoops = [AFT + i * (FORE - AFT) / 6 for i in range(7)]
for y in hoops[1:-1]:
    bar((-SIDE, y, FLOOR), (SIDE, y, FLOOR), 2.2, "frame")
    bar((-SIDE, y, ROOF), (SIDE, y, ROOF), 2.2, "frame")
    for s in (-1, 1):
        bar((s * SIDE, y, ROOF), (s * SIDE, y, FLOOR), 2.2, "frame")
for i in range(6):
    for s in (-1, 1):
        a, b = (ROOF, FLOOR) if i % 2 else (FLOOR, ROOF)
        bar((s * SIDE, hoops[i], a), (s * SIDE, hoops[i + 1], b), 1.1, "black")

# Prefabricated sections and containers held inside
random.seed(4)
for i in range(6):
    y0, y1 = hoops[i] + 2.5, hoops[i + 1] - 2.5
    for s in (-1, 1):
        for z in (-40, -22):
            box((s * 3, y0, z), (s * 24, y1, z + 15), random.choice(["grey", "grey", "hull", "dark", "frame"]))
            for k in range(4):
                y = y0 + 2 + k * (y1 - y0 - 4) / 3
                box((s * 24, y - .4, z + 1), (s * 24.6, y + .4, z + 14), "black")

# Gantry cranes on rails along the outside, folded in over the frame enough to pass
for s in (-1, 1):
    bar((s * 31, AFT + 4, 18), (s * 31, FORE - 4, 18), 2, "black")


def crane(s, y, reach, down, yaw):
    foot = Vector((s * 32, y, 18))
    box((foot.x - 4, y - 6, 13), (foot.x + 4, y + 6, 23), "frame")
    elbow = foot + Vector((s * reach * .62, yaw * .6, 20))
    hand = elbow + Vector((s * reach * .55, yaw, -down))
    for off in (-2, 2):
        bar(foot + Vector((0, off, 3)), elbow + Vector((0, off * .7, 0)), 1.6, "frame")
        bar(elbow + Vector((0, off * .7, 0)), hand + Vector((0, off * .4, 0)), 1.3, "frame")
    for p, r in ((foot + Vector((0, 0, 4)), 4), (elbow, 3.2), (hand, 2.4)):
        bpy.ops.mesh.primitive_cylinder_add(radius=r, depth=7, location=p, rotation=(math.pi / 2, 0, 0), vertices=12)
        done(bpy.context.object, "black")
    for a in (-1, 1):
        bar(hand, hand + Vector((s * 2, a * 4, -8)), 1.2, "black")
    return hand


held = crane(1, -28, 46, 26, -8)
crane(1, 34, 40, 34, 10)
crane(-1, -20, 44, 30, -6)
crane(-1, 40, 46, 22, 8)
box((held.x - 7, held.y - 11, held.z - 24), (held.x + 8, held.y + 11, held.z - 8), "grey")
for y in hoops:
    for s in (-1, 1):
        box((s * 28.8 - .5, y - .8, 24.5), (s * 28.8 + .5, y + .8, 26), "lamp")

for o in bpy.data.objects:
    o.select_set(o in kept)
bpy.context.view_layer.objects.active = kept[0]
bpy.ops.object.join()
ship = bpy.context.object
ship.name = "Hull"
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
# Its middle to the origin: the ship turns about it
p = [Vector(c) for c in ship.bound_box]
centre = Vector([(min(q[i] for q in p) + max(q[i] for q in p)) / 2 for i in range(3)])
centre.x = 0
for v in ship.data.vertices:
    v.co -= centre
    v.co.x, v.co.y = -v.co.x, -v.co.y       # the bow to Blender's +Y: Godot's -Z
ship.data.materials.clear()
ship.data.materials.append(bpy.data.materials.new("Hull"))
for face in ship.data.polygons:
    face.material_index = 0
    face.use_smooth = False
print("SIZE", [round(max(q[i] for q in p) - min(q[i] for q in p), 1) for i in range(3)], "CENTRE", [round(c, 1) for c in centre], "TRIANGLES", sum(len(f.vertices) - 2 for f in ship.data.polygons))
# How wide and tall it is along its length, for its boxes
for y in range(-160, 160, 20):          # as Godot has it, fore to aft
    near = [v.co for v in ship.data.vertices if y <= -v.co.y < y + 20]
    if near:
        print("SLICE", y, [round(f(c[i] for c in near)) for i in (0, 2) for f in (min, max)])
os.makedirs(CUT, exist_ok=True)
bpy.ops.export_scene.gltf(filepath=OUTPUT, export_format='GLB', use_selection=True, export_yup=True, export_materials='EXPORT', export_apply=True)
print("WROTE", OUTPUT)
