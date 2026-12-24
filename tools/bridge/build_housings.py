# The housings of the bridge's monitors: solid humps that grow out of the desk, each with its monitor set in its
# slanted face:
#
#   blender -b --factory-startup -P tools/bridge/build_housings.py
#
# MONITORS has where scenes/interiors/bridge_helm.tscn puts each monitor (the bridge's frame, Y up): change both
# together. The shapes are our own; their colours are swatches of the desk's atlas. Writes
# assets/ship/bridge/housings.glb, a mesh for each monitor.
#
# The two at the sides stand on the ends of the desk's wings. The wing's dark panel would run on under them, so each end
# is a stand of its own (STAND): a level top as wide as the wing, a grey rim along its edge, the panel's dark grey inside
# it, and the housing in the middle with a low grey collar round its foot. The dark panel ends where the stand begins.

import bmesh, bpy, math, os
from mathutils import Matrix, Vector

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
OUTPUT = os.path.join(ROOT, "assets", "ship", "bridge", "housings.glb")

# name: centre, tilt and yaw (degrees), picture's width, whether it has a row of keys, the desk's height under it
MONITORS = {
    "Scope": ((-0.68, 1.98, 3.08), -22, 0, 0.50, True, 1.64),
    "Status": ((0, 1.97, 3.04), -22, 0, 0.40, False, 1.78),
    "Threats": ((0.68, 1.98, 3.08), -22, 0, 0.50, True, 1.64),
    "Computer": ((-1.627, 1.92, 4.144), -38, 55, 0.32, False, 1.67),
    "Comms": ((1.627, 1.92, 4.144), -38, -55, 0.32, True, 1.67),
}
RIM = 0.025                         # the monitor's own rim, round the picture
BORDER = 0.022                      # of the housing, round the monitor
KEYS = 0.068                        # the row of keys under the picture
FACE = -0.022                       # the housing's face behind the monitor's, so that it stands a little out of it
BEHIND = 0.05                       # how far the back goes beyond the monitor's top edge
FLARE = 0.02                        # the foot is wider than the face
BEVEL = 0.012
# The left wing's end from above (x, z), a hair wider than the wing itself; the right one is its mirror
STAND = ((-1.921, 3.93), (-1.309, 3.93), (-1.309, 4.241), (-1.382, 4.477), (-1.847, 4.477), (-1.921, 4.241))
STANDS = {"Computer": 1, "Comms": -1}
STAND_TOP, STAND_FOOT = 1.714, 1.578
# The housing's foot on it: middle, half its width and depth, turned as the monitor, whose middle is straight behind it
# (so are the diskette drives, in front)
FOOT = ((-1.59, 4.17), 0.15, 0.09)
RIM_WIDTH, RIM_HEIGHT = 0.028, 0.012
COLLAR_WIDTH, COLLAR_HEIGHT = 0.016, 0.010
DARK_PAINT = (0.234, 0.695)                                   # the wing's panel
FACE_PAINT, SIDE_PAINT = (0.246, 0.674), (0.248, 0.698)       # the desk's two greys in the atlas


def corners(centre, tilt, yaw, width, keys):
    half_w, top = width / 2 + RIM + BORDER, width * 0.375 + RIM + BORDER
    bottom = -(width * 0.375 + RIM + BORDER + (KEYS if keys else 0))
    pose = Matrix.Translation(centre) @ Matrix.Rotation(math.radians(yaw), 4, "Y") @ Matrix.Rotation(math.radians(tilt), 4, "X")
    return pose, [pose @ Vector((x, y, FACE)) for x, y in ((-half_w, bottom), (half_w, bottom), (half_w, top), (-half_w, top))]


def housing(name, centre, tilt, yaw, width, keys, desk):
    pose, face = corners(centre, tilt, yaw, width, keys)
    ahead = Matrix.Rotation(math.radians(yaw), 3, "Y") @ Vector((0, 0, 1))      # towards who looks at it, level
    side = Matrix.Rotation(math.radians(yaw), 3, "Y") @ Vector((1, 0, 0))
    points = list(face)
    points += [p - ahead * BEHIND for p in face[2:]]
    for i, p in enumerate(face):
        out = side * (FLARE if i in (1, 2) else -FLARE) + ahead * (FLARE * 0.5 if i < 2 else -BEHIND - FLARE)
        points.append(Vector((p.x, desk, p.z)) + out)
        if name in STANDS:
            (x, z), half_w, half_d = FOOT
            points[-1] = Vector((x * STANDS[name], desk, z)) + side * (half_w if i in (1, 2) else -half_w) + ahead * (half_d if i < 2 else -half_d)
    mesh = bmesh.new()
    for p in points:
        mesh.verts.new((p.x, -p.z, p.y))
    bmesh.ops.convex_hull(mesh, input=mesh.verts)
    bmesh.ops.dissolve_limit(mesh, angle_limit=math.radians(1), verts=mesh.verts, edges=mesh.edges)
    bmesh.ops.bevel(mesh, geom=list(mesh.edges), offset=BEVEL, segments=1, affect="EDGES", clamp_overlap=True)
    if name in STANDS:
        stand(name, [(p.x, p.z) for p in points[6:]])
    bmesh.ops.recalc_face_normals(mesh, faces=mesh.faces)
    uv = mesh.loops.layers.uv.new("UVMap")
    normal = pose.to_3x3() @ Vector((0, 0, 1))
    normal = Vector((normal.x, -normal.z, normal.y))
    for f in mesh.faces:
        u, v = FACE_PAINT if f.normal.dot(normal) > 0.98 else SIDE_PAINT
        for loop in f.loops:
            loop[uv].uv = (u, 1 - v)
    data = bpy.data.meshes.new(name)
    mesh.to_mesh(data)
    bpy.context.collection.objects.link(bpy.data.objects.new(name, data))


def inside(outline, by):
    """An outline (x, z) with each side moved in by that much (out, if negative)."""
    middle = sum((Vector(p) for p in outline), Vector((0, 0))) / len(outline)
    sides = []
    for i, p in enumerate(outline):
        p, q = Vector(p), Vector(outline[(i + 1) % len(outline)])
        n = Vector((-(q - p).y, (q - p).x)).normalized()
        if n.dot(middle - p) < 0:
            n = -n
        sides.append((p + n * by, q - p))
    moved = []
    for i in range(len(sides)):
        (a, d), (b, e) = sides[i - 1], sides[i]
        moved.append(a + d * ((b - a).cross(e) / d.cross(e)))
    return moved


def stand(name, foot):
    side = STANDS[name]
    outline = [(x * side, z) for x, z in STAND]
    # The housing's foot, in order round its middle
    middle = sum((Vector(p) for p in foot), Vector((0, 0))) / len(foot)
    foot = sorted((Vector(p) for p in foot), key=lambda p: math.atan2(p.y - middle.y, p.x - middle.x))
    floor = STAND_TOP - RIM_HEIGHT
    mesh = bmesh.new()
    uv = mesh.loops.layers.uv.new("UVMap")

    def ring(points, y):
        return [mesh.verts.new((p[0], -p[1], y)) for p in points]

    def face(corners, paint, up=None):
        f = mesh.faces.new(corners)
        f.normal_update()
        if up is not None and f.normal.dot(up) < 0:
            f.normal_flip()
        for loop in f.loops:
            loop[uv].uv = (paint[0], 1 - paint[1])

    def band(a, b, paint, centre, outwards):
        for i in range(len(a)):
            j = (i + 1) % len(a)
            way = (a[i].co + a[j].co) / 2 - Vector((centre.x, -centre.y, 0))
            way.z = 0
            face((a[i], a[j], b[j], b[i]), paint, (way if outwards else -way).normalized() + Vector((0, 0, 0.8)))

    centre = sum((Vector(p) for p in outline), Vector((0, 0))) / len(outline)
    chamfer = 0.006
    low, edge = ring(outline, STAND_FOOT), ring(outline, STAND_TOP - chamfer)
    top, lip = ring(inside(outline, chamfer), STAND_TOP), ring(inside(outline, RIM_WIDTH), STAND_TOP)
    well = ring(inside(outline, RIM_WIDTH + chamfer), floor)
    band(low, edge, FACE_PAINT, centre, True)
    band(edge, top, FACE_PAINT, centre, True)
    band(top, lip, FACE_PAINT, centre, True)
    band(lip, well, SIDE_PAINT, centre, False)
    face(well, DARK_PAINT, Vector((0, 0, 1)))
    collar = inside(foot, -COLLAR_WIDTH)
    low, edge = ring(collar, floor), ring(collar, floor + COLLAR_HEIGHT - 0.004)
    top = ring(inside(collar, 0.004), floor + COLLAR_HEIGHT)
    band(low, edge, SIDE_PAINT, middle, True)
    band(edge, top, FACE_PAINT, middle, True)
    face(top, FACE_PAINT, Vector((0, 0, 1)))
    well = inside(outline, RIM_WIDTH + chamfer)
    for p in collar:                                          # it must stand inside the rim
        for i in range(len(well)):
            a, b = well[i], well[(i + 1) % len(well)]
            n = Vector((-(b - a).y, (b - a).x)).normalized()
            if n.dot(centre - a) < 0:
                n = -n
            if n.dot(p - a) < 0.005:
                print(f"error: {name}'s collar crosses the rim by {0.005 - n.dot(p - a):.3f} m at {tuple(round(c, 3) for c in p)}")
    data = bpy.data.meshes.new(name + "Stand")
    mesh.to_mesh(data)
    bpy.context.collection.objects.link(bpy.data.objects.new(name + "Stand", data))


for o in list(bpy.data.objects):
    bpy.data.objects.remove(o)
for name, monitor in MONITORS.items():
    housing(name, *monitor)
os.makedirs(os.path.dirname(OUTPUT), exist_ok=True)
bpy.ops.export_scene.gltf(filepath=OUTPUT, export_format="GLB", export_yup=True, export_materials="NONE")
print("wrote", OUTPUT)
