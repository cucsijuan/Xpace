"""Makes the interior kit's modules (scenes/interiors/kit/<pack>/) out of tools/interiors/kit.json.

    python tools/interiors/make_kit.py            write the module scenes and scenes/interiors/kit/catalog.json
    python tools/interiors/make_kit.py --lists    write tools/interiors/models.cmake (what import_synty.cmake copies)

Each module is one Synty piece with its paint, what people on foot meet (WalkSurface) and, for a door, what opens it.
Synty's pieces have their origin in a corner of their cell; a module's is in the middle of the cell's floor, its wall
on the cell's far side (-Z half a cell away), so modules turn in place and snap to the cell's grid. kit.json holds,
for each piece: model, pack, function (wall, floor, door...), cell (m, 0: not on the grid), offset (of the model in
the module, m), surfaces (materials by slot, for pieces with several), glass (glass meshes), leaves (what slides, and
how far when open). A module scene is written over: change a piece here, or inherit the scene.
"""
import json, os, sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
OUT = os.path.join(ROOT, "scenes", "interiors", "kit")
ATLAS = {"space": "synty_atlas", "horror": "synty_horror_atlas", "generic": "synty_horror_atlas"}


def material(name, pack):
    if name == "atlas":
        name = ATLAS[pack]
    if name == "glass":
        name = "interior_glass"
    folder = "" if name in ("synty_atlas", "synty_horror_atlas", "interior_glass") else "interior/"
    return f"res://assets/materials/{folder}{name}.tres"


def module(p):
    ext, ids = [], {}

    def res(kind, path):
        if path not in ids:
            ids[path] = str(len(ids) + 1)
            ext.append(f'[ext_resource type="{kind}" path="{path}" id="{ids[path]}"]')
        return f'ExtResource("{ids[path]}")'

    root = "".join(w for w in p["model"].replace("SM_Bld_", "").split("_"))
    body = [f'[node name="{root}" type="Node3D"]',
            f'script = {res("Script", "res://scripts/Interiors/KitModule.cs")}',
            f'Kit = "{p["pack"]}"', f'Function = "{p["function"]}"', f'Cell = {float(p["cell"])}', ""]
    x, y, z = p["offset"]
    model = res("PackedScene", f'res://assets/synty/{p["model"]}.fbx')
    body += [f'[node name="Model" parent="." instance={model}]']
    if any(p["offset"]):
        body += [f"transform = Transform3D(1, 0, 0, 0, 1, 0, 0, 0, 1, {x:g}, {y:g}, {z:g})"]
    surfaces = p.get("surfaces", [])
    body += ["", '[node name="Paint" type="Node" parent="Model"]',
             f'script = {res("Script", "res://scripts/Space/ModelPaint.cs")}',
             f'Material = {res("Material", material(surfaces[0] if surfaces else "atlas", p["pack"]))}']
    if p.get("glass"):
        glass = res("Material", material("glass", p["pack"]))
        body += ["ByMesh = Dictionary[String, Material]({\n" + ",\n".join(f'"{g}": {glass}' for g in p["glass"]) + "\n})"]
    if len(set(surfaces)) > 1:
        rows = [f"{i}: {res('Material', material(s, p['pack']))}" for i, s in enumerate(surfaces)]
        body += ["BySurface = Dictionary[int, Material]({\n" + ",\n".join(rows) + "\n})"]
    leaves = p.get("leaves", {})
    if leaves:
        body += ["", '[node name="Door" type="Node" parent="Model"]',
                 f'script = {res("Script", "res://scripts/Interiors/AutoDoor.cs")}',
                 "Meshes = PackedStringArray(" + ", ".join(f'"{m}"' for m in leaves) + ")",
                 "Travels = PackedVector3Array(" + ", ".join(f"{a:g}, {b:g}, {c:g}" for a, b, c in leaves.values()) + ")",
                 "Open = 0.0", "Seconds = 0.6"]
    if p["function"] not in ("light", "leaf", "trim"):
        body += ["", '[node name="Walk" type="Node3D" parent="."]',
                 f'script = {res("Script", "res://scripts/OnFoot/WalkSurface.cs")}']
        if leaves:
            body += ["Except = PackedStringArray(" + ", ".join(f'"{m}"' for m in leaves) + ")"]
    return "[gd_scene format=3]\n\n" + "\n".join(ext) + "\n\n" + "\n".join(body) + "\n"


def scene(p):
    return f'{p["pack"]}/{p["model"].replace("SM_Bld_", "").lower()}.tscn'


def write(path, text):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)


pieces = json.load(open(os.path.join(ROOT, "tools", "interiors", "kit.json"), encoding="utf-8"))["pieces"]
if "--lists" in sys.argv:
    text = "# Written by tools/interiors/make_kit.py --lists: the kit's models, by pack\n"
    for pack in ("space", "horror", "generic"):
        text += f"set(KIT_{pack.upper()}\n" + "".join(f'  {p["model"]}\n' for p in pieces if p["pack"] == pack) + ")\n"
    write(os.path.join(ROOT, "tools", "interiors", "models.cmake"), text)
else:
    for p in pieces:
        write(os.path.join(OUT, scene(p)), module(p))
    catalog = {}
    for p in pieces:
        catalog.setdefault(p["function"], []).append(scene(p))
    write(os.path.join(OUT, "catalog.json"), json.dumps(catalog, indent=2) + "\n")
    print(f"{len(pieces)} modules in {OUT}")
