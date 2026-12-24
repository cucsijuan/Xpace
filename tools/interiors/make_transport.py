"""Makes the first draft of the transport's interior: scenes/interiors/transport_01_interior.tscn, from the kit's modules.

    python tools/interiors/make_transport.py [--force]

The scene is for designers to go on with: it is not written over without --force. Its frame is the ship's (-Z the bow,
metres), and its deck is DECK above the ship's middle. Rooms are Compartment nodes, their origin in the middle of their
floor; every module below is an instance of the kit (docs/ships.md, "Ships to walk in").
"""
import math, os, sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
OUT = os.path.join(ROOT, "scenes", "interiors", "transport_01_interior.tscn")
KIT = "res://scenes/interiors/kit/space/"
DECK, STERN = 3.2, 27.0             # the deck's height; the corridor's after end (z)
BRIDGE = -28.0                      # the bridge's after wall (z)
CELL = 5.0
AFT, PORT, FORE, STARBOARD = 180, 90, 0, -90      # a module's wall stands on its -Z side: which way that is turned

ext, ids = [], {}


def res(kind, path):
    if path not in ids:
        ids[path] = f"{len(ids) + 1}"
        ext.append(f'[ext_resource type="{kind}" path="{path}" id="{ids[path]}"]')
    return f'ExtResource("{ids[path]}")'


def pose(x, y, z, yaw=0):
    c, s = round(math.cos(math.radians(yaw)), 9) + 0.0, round(math.sin(math.radians(yaw)), 9) + 0.0
    return f"transform = Transform3D({c:g}, 0, {s:g}, 0, 1, 0, {-s:g}, 0, {c:g}, {x:g}, {y:g}, {z:g})"


body, names = [], {}


def name(parent, base):
    n = names[(parent, base)] = names.get((parent, base), 0) + 1
    return f"{base}{n}" if n > 1 else base


def node(parent, base, kind=None, scene=None, lines=()):
    n = name(parent, base)
    what = f'instance={res("PackedScene", scene)}' if scene else f'type="{kind}"'
    body.append("\n".join([f'[node name="{n}" parent="{parent}" {what}]' if scene else f'[node name="{n}" type="{kind}" parent="{parent}"]', *lines]) + "\n")
    return n if parent == "." else f"{parent}/{n}"


class Room:
    def __init__(self, node_name, ident, title, kind, x0, x1, z0, z1, height=4.5, further=0):
        """From x0 to x1 and z0 to z1 (z0 the fore end), its floor on the deck; its box goes that much further to starboard."""
        self.at = ((x0 + x1) / 2, (z0 + z1) / 2)
        w, d = x1 - x0, z1 - z0
        self.path = node(".", node_name, "Node3D", lines=[
            pose(self.at[0], DECK, self.at[1]), f'script = {res("Script", "res://scripts/Interiors/Compartment.cs")}',
            f'Id = "{ident}"', f'Title = "{title}"', f'Kind = "{kind}"',
            f"Box = AABB({-w / 2:g}, -1.2, {-d / 2:g}, {w + further:g}, {height + 1.2:g}, {d:g})"])

    def put(self, module, x, z, yaw=0, y=0.0):
        """A module in the cell whose middle is at x, z (the ship's frame)."""
        base = "".join(w.capitalize() for w in module.split("_"))
        return node(self.path, base, scene=KIT + module + ".tscn", lines=[pose(x - self.at[0], y, z - self.at[1], yaw)])

    def marker(self, base, x, y, z, yaw=0, parent=None):
        return node(parent or self.path, base, "Marker3D", lines=[pose(x - self.at[0], y, z - self.at[1], yaw)])

    def lamp(self, x, y, z, energy, reach, colour="0.86, 0.93, 1"):
        node(self.path, "Lamp", "OmniLight3D", lines=[
            pose(x - self.at[0], y, z - self.at[1]), f"light_color = Color({colour}, 1)", f"light_energy = {energy:g}",
            "light_size = 0.4", f"omni_range = {reach:g}", "omni_attenuation = 1.2"])

    def places(self, points):
        parent = node(self.path, "Places", "Node3D")
        for i, (x, z, yaw) in enumerate(points):
            node(parent, "Place", "Marker3D", lines=[pose(x - self.at[0], 0, z - self.at[1], yaw)])


def cz(j):
    """The middle of the j-th cell of the corridor, from the stern."""
    return STERN - CELL * j - CELL / 2


# ---------- the corridor, with a cross passage behind the bridge ----------
c = Room("Corridor", "corridor", "Main corridor", "corridor", -7.5, 7.5, BRIDGE, STERN)
for j in range(11):
    c.put("floor_011", 0, cz(j))
    c.put("ceiling_01", 0, cz(j))
    if j % 3 == 2:
        c.put("corridor_single_arch_01", 0, cz(j) - CELL / 2)
c.put("wall_01", 0, cz(0), AFT)          # (nothing behind it: no door)
for s in (-1, 1):
    c.put("floor_011", 5 * s, cz(10))
    c.put("ceiling_01", 5 * s, cz(10))
    c.put("wall_01", 5 * s, cz(10), STARBOARD if s > 0 else PORT)
for j in (1, 4, 7, 10):
    c.lamp(0, 3.2, cz(j), 1.6, 9)

# ---------- the rooms: side (-1 port), cells of the corridor, its door's, outer wall, floor ----------
ROOMS = [
    ("Engineering", "engineering", "Engineering", "engineering", -1, 0, 2, 1, "wall_mechanical_01", "floor_05"),
    ("Quarters", "quarters", "Crew quarters", "quarters", -1, 3, 5, 4, "crew_beds_01", "floor_07"),
    ("Galley", "galley", "Galley", "galley", -1, 6, 7, 6, "crew_kitchen_01", "floor_02"),
    ("Mess", "mess", "Mess", "mess", -1, 8, 9, 9, "wall_02", "floor_01"),
    ("Pods", "pods", "Escape pods", "pods", 1, 0, 2, 1, "wall_pods_01", "floor_06"),
    ("Medbay", "medbay", "Medbay", "medbay", 1, 3, 5, 4, "wall_06", "floor_09"),
    ("Lift", "lift", "Hangar lift", "lift", 1, 6, 7, 6, "lift_wall_01", "floor_08"),
    ("ComputerRoom", "computer", "Ship computer", "computer", 1, 8, 9, 9, "wall_04", "floor_03"),
]
for node_name, ident, title, kind, s, a, b, door, wall, floor in ROOMS:
    r = Room(node_name, ident, title, kind, min(2.5 * s, 12.5 * s), max(2.5 * s, 12.5 * s), STERN - CELL * (b + 1), STERN - CELL * a,
             further=3 if ident == "lift" else 0)      # (the lift's cabin is behind its wall)
    out, back = (STARBOARD, PORT) if s > 0 else (PORT, STARBOARD)     # the turn of its outer wall, and of the corridor's
    for j in range(a, b + 1):
        z = cz(j)
        c.put("wall_doorframe_02" if j == door else "wall_05", 0, z, out)
        for x in (5 * s, 10 * s):
            r.put(floor, x, z)
            r.put("ceiling_03", x, z)
            if j == a:
                r.put("wall_01", x, z, AFT)
            if j == b:
                r.put("wall_01", x, z, FORE)
        if j != door:
            r.put("wall_03", 5 * s, z, back)
        r.put("wall_01" if wall == "lift_wall_01" and j != a else wall, 10 * s, z, out)
    for x, j in ((5 * s, a), (10 * s, b)):
        r.lamp(x, 3.1, cz(j), 1.3, 9)
    if ident == "lift":
        # Its cabin, behind the lift's wall, and the way down in it
        r.put("lift_01", 10, cz(a), STARBOARD)
        passage = r.marker("Down", 14.2, 0.05, cz(a), PORT)
        body[-1] = body[-1].replace('type="Marker3D"', 'type="Node3D"').rstrip() + "\n" + \
            f'script = {res("Script", "res://scripts/Interiors/Passage.cs")}\nOffering = "take the lift down to the hangar"\n'
    else:
        r.places([(10 * s, cz(j), STARBOARD if s > 0 else PORT) for j in range(a, b + 1)])
    if ident == "pods":
        # A hatch at each of the wall's openings, three to a cell, for the hull's bays pod_1 to pod_9
        n = 0
        for j in range(a, b + 1):
            for off in (0, 1.6, -1.6):
                n += 1
                node(r.path, f"Hatch{n}", "Node3D", lines=[pose(2.4, 0, cz(j) - r.at[1] + off),
                     f'script = {res("Script", "res://scripts/Interiors/PodHatch.cs")}\nBay = "pod_{n}"'])

# ---------- the bridge ----------
b = Room("Bridge", "bridge", "Bridge", "bridge", -9, 9, BRIDGE - 15.5, BRIDGE, 4.6)
walls = None
for m in ("walls_01", "floor_01", "platform_01", "rear_wall_01", "wall_details_01", "console_01", "console_02", "console_corner_01",
          "console_corner_02", "ceiling_01"):
    n = b.put("bridge_" + m, 7.5, BRIDGE, 180)
    # Synty's frame looks the other way about (its bow is +Z): turned round, x from the starboard corner
    walls = walls or n
node(walls, "Outside", "Node3D", lines=[f'script = {res("Script", "res://scripts/Interiors/SpaceWindow.cs")}', 'Mesh = "SM_Bld_Bridge_Walls_Glass_01"'])
b.lamp(-4.5, 3.2, BRIDGE - 4, 0.7, 9)
b.lamp(4.5, 3.2, BRIDGE - 4, 0.7, 9)
SEAT = (0.0, 1.0, BRIDGE - 1.5)              # on the captain's platform
seat = node(b.path, "Helm", scene="res://scenes/interiors/captain_seat.tscn", lines=[pose(SEAT[0] - b.at[0], SEAT[1], SEAT[2] - b.at[1])])
b.places([(-6, BRIDGE - 5, PORT), (6, BRIDGE - 5, STARBOARD), (-3, BRIDGE - 11, FORE), (3, BRIDGE - 11, FORE)])

# ---------- light ----------
body.append(f'''[node name="Environment" type="WorldEnvironment" parent="."]
environment = SubResource("Environment")
''')
body.append(f'''[node name="Sun" type="DirectionalLight3D" parent="." node_paths=PackedStringArray("Rooms")]
script = {res("Script", "res://scripts/Interiors/InteriorSun.cs")}
Rooms = [NodePath("../Bridge")]
directional_shadow_mode = 0
directional_shadow_max_distance = 40.0
''')

text = "[gd_scene format=3]\n\n" + "\n".join(ext) + '''

[sub_resource type="Environment" id="Environment"]
background_mode = 1
background_color = Color(0, 0, 0, 0)
ambient_light_source = 2
ambient_light_color = Color(0.62, 0.72, 0.85, 1)
ambient_light_energy = 0.3

[node name="TransportInterior" type="Node3D"]

''' + "\n".join(body)
if os.path.exists(OUT) and "--force" not in sys.argv:
    sys.exit(f"{OUT} is there already: --force writes over it")
with open(OUT, "w", encoding="utf-8", newline="\n") as f:
    f.write(text)
print(f"{len(body)} nodes in {OUT}")
