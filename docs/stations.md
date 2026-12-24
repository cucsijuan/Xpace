# Stations: modules, solids and avoidance capsules

A station is a scene of **modules** and **parts**, each a scene of its own. Put them together in the editor to build a station; nothing about a station is in code.

| Scene | What it is |
|---|---|
| `scenes/stations/synty_station.tscn` | The station from Synty's `Demo_Exterior` (the one in `scenes/main.tscn`) |
| `scenes/stations/keel_station.tscn` | A small station: the keel and the tower, with two hangar pods on the outside and colours of its own (Quartz, in the first sector) |
| `scenes/stations/modules/station_01_ring.tscn` | The big ring with spokes and the central drum (SM_Ship_Station_01, 566 m across) |
| `scenes/stations/modules/station_02_outer_ring.tscn` | A thin ring with arms, round the big one (SM_Ship_Station_02, 500 m) |
| `scenes/stations/modules/station_03_inner_ring.tscn` | A ring with spokes, inside the big one (SM_Ship_Station_03, 270 m) |
| `scenes/stations/modules/station_04_hub.tscn` | The hub under the ring (SM_Ship_Station_04, 258 m wide, 149 m tall) |
| `scenes/stations/modules/station_05_keel.tscn` | The keel and antenna below the hub (SM_Ship_Station_05, 292 m long) |
| `scenes/stations/modules/station_06_tower.tscn` | The control tower on top (SM_Ship_Station_06, 101 m tall) |
| `scenes/stations/props/turret_laser_double.tscn` | Laser turret (SM_Prop_Turret_Base_Double_06; the demo scales it 7.09) |
| `scenes/stations/props/turret_missile_double.tscn` | Missile turret (SM_Prop_Turret_Base_Double_08; scaled 9.67) |
| `scenes/stations/props/spacewalk_tube.tscn` | Spacewalk tube (SM_Prop_SpaceWalk_Tube_01; scaled 4.8) |
| `scenes/stations/modules/station_01_ring_hangar.tscn` | The big ring with the hangar's room cut out of its outer band |
| `scenes/stations/props/hangar_big.tscn` | The big hangar: a room for every ship short of a capital one, made out of Synty's SM_Bld_Hangar_01 |
| `scenes/stations/props/hangar_pod.tscn` | The big hangar as a module to bolt onto anything: hull all round and a housing the door rises into, nothing to cut |
| `scenes/stations/props/landing_pad.tscn` | Landing platform, looks and solid only (SM_Bld_Landing_Platform_01, 13.2 m, deck on `assets/surfaces`, joints and dimples in normal maps: `tools/station_bay/build_pad.py`, `pad_maps.py`) |
| `scenes/stations/props/landing_pad_small.tscn` | A working landing pad for small ships (fighters): the platform at twice its size, clamps, glow and beacon (see Landing pads) |
| `scenes/stations/props/hangar_watch.tscn` | The eyes at a hangar's mouth (`HangarWatch`): an approach radar and a heat camera looking out along its -Z; put one under each `HangarDock`, turned to look out of the door and a little outside the hull (see docs/universe.md, The law) |
| `scenes/stations/props/fleet_terminal.tscn` | A fleet terminal, a `StationTerminal` too: boots disks/fleet.img (FLEET.COM) and has a `FleetDevice`, which knows the user's ships and people (docs/universe.md, A pilot's own ships) |
| `scenes/stations/props/registry_terminal.tscn` | A registry terminal (`StationTerminal`): a pc86 of the station's own on a desk, with its screen, booting disks/terminal.img (REGISTRY.COM) and linked to the station's `StationRegistry` by its `RegistryDevice`; it serves the station above it. Its front is +Z; walkers stand at `Front`. It runs while a walker is within `PowerRange` (see docs/universe.md, False callsigns) |
| `scenes/stations/props/hull_panel_a.tscn`, `_b`, `_c` | Hull panels, 30 x 30 m, cut from the ring's own skin and flattened |
| `scenes/stations/props/hull_trim.tscn` | A 1 m beam, to scale over panels' edges and joints |
| `scenes/stations/props/hangar_casing.tscn` | The hull round a big hangar's back, made of panels and trims |
| `scenes/stations/props/steam_vent.tscn` | Synty's FX_Steam: grey puffs rising from a vent |

The modules fit together at their origins, as in the demo: ring, outer ring, inner ring and tower all at (0, 0, 0), the hub at (0, -115.5, 0), the keel at (0, -228.9, 0). The turrets are only looks for now: they do not aim or fire.

The station modules use `assets/materials/synty_station.tres`, Synty's `PolygonScifiSpace_SpaceStation_01` material: the 01_B colour atlas multiplied by the station's wear mask (`PolygonSciFiSpace_Ship_Mask_Station_01`, on the second UV channel) and the emissive map for the windows. To paint a station another colour, duplicate the material and change its albedo texture to another of Synty's atlases (`Textures/Alts` in the pack: 01_A to 04_F). Add the atlas to the `TEXTURES` list in `tools/import_synty.cmake`, which copies it in, and to the private art repository.

## The big hangar

`scenes/stations/props/hangar_big.tscn` is a hangar 67 m wide, 98.5 m long and 23 m high inside, with a door 54 m wide and 22 m high: every ship short of a capital one parks on its floor (Synty's widest cruiser, Cruiser_03, is 37 x 50 m). It is Synty's SM_Bld_Hangar_01 (40 x 31 m, a door for fighters) built bigger by `tools/station_bay/build_hangar.py`, a Blender script (`tools/import_synty.cmake` runs it when given `-DBLENDER=...`):

- The walls are repeated, not stretched: along the room the side walls repeat a bay (a rib and its panel: they are laid out on a 3.75 m grid); across it the door wall repeats a 7 m length through the door. The back wall grows at two seams beside its corners instead, so its control room and small doors keep their size and stay in the middle. Up, the walls grow through a band where they are plain.
- Small loose parts (rails, pipes, ribs) crossing a seam move whole instead of stretching.
- Synty's floor (with a pit) and ceiling give way to ours, `assets/stations/bay/hangar_floor.glb` (diamond plate with a hazard border; panels and beams with strips of light; a roof and an underside outside): it is our own geometry on the station's atlas, so it is in the repository; the stretched Synty meshes go to `assets/synty/cut/`.
- The door's halves are raised by a `MeshSlide` node; the control room's glass has its own material through `ModelPaint.ByMesh`.
- The back wall is dressed (node `Dressing`, every piece an instance to move or delete in the editor): a run of pipes, vents, hanging and sagging cables, wire boxes, a pipe down to the control room's roof and machines and an antenna on it. The floor is left clear for pads.

In the demo station four hangars go through the big ring's outer band (226.5 to 279.5 m from the axis, -50 to -140 m high), midway between the ring's arms: 45 degrees either side of the spacewalk tubes and opposite them. Each one's door is in the band's outer face, its back stands clear in the ring's hollow (clad, see below); the missile turrets on the band stand well above them. `tools/station_bay/cut_station.py` cuts their rooms out of the ring (and the ring's collision mesh) and prints their transforms: the `HangarBig1` to `HangarBig4` nodes in `synty_station.tscn` must have the same ones (`ANGLES` in the script).

Where a hangar stands out of the ring, `hangar_casing.tscn` (instanced in `hangar_big.tscn`, so all four have it) clads it in the station's own hull: `Panels` and `Trims`, every one an instance to move, scale, add or delete in the editor (to make room for a corridor or a lift later). The raised door slides up into a pocket cut in the ring above the door, lined with plates, so the band's plates that stand out don't go through it.

## The hangar pod

`hangar_pod.tscn` is `hangar_big.tscn` standing out in the open: the casing's panels carried forward to the mouth, jambs beside the door, and above it a housing the raised door goes into (`HousingSolid` is what ships meet there). Nothing has to be cut, so any station can have one: put the pod's back into the body, its door outwards. Its origin is the hangar's. It has its own `AvoidCapsule`.

## Places for modules

A station's places are `ModuleSlot` markers under its `Modules` node (`StationModules`), filled in order; -Z points out of the hull. Each module of the station shows its piece there (`StationModule.Piece`, scenes/stations/pieces). The pieces are our own geometry, made by `tools/station_modules/build_pieces.py` (Blender) on the station's atlas, so a station's `PaintTheme` paints them too; `tools/station_modules/preview.tscn` shows them side by side. A base with more room is a scene with more markers.

While something is being built, `pieces/yard.tscn` stands at the next free place (`BuildYard`): a cage, and under `Loads` the materials, shown one by one as they come in.

## Shapes

Small and large stations come in several shapes, so that a company's station can be told from another's a long way off. What a station does is the same in all of them: `scenes/stations/bases/small_base.tscn` (two hangar pods, six places for modules, radio, market, security...) and `large_base.tscn` (three pods, twelve places). A shape is a scene that inherits one of them and adds a hull:

| Shape | Small, large | Hull | Who builds so |
|---|---|---|---|
| Keel | `keel_station`, `keel_station_three` | Synty's keel and tower | Quartz Works, Kestrel Mining |
| Drum | `drum_station`, `drum_station_three` | A cowling with stripes and swept fins, a nose cone, an engine bell on a test stand | HKP |
| Cabinet | `cabinet_station`, ... | Computer cabinets in a stack, a terminal, racks | CucsiCorp |
| Triad | `triad_station`, ... | Three towers, a tone each, a picture tube, a lens | Tritone |
| Coil | `coil_station`, ... | A powerhouse and its insulators inside the lines of a field, a lantern | Ostrander |
| Gantry | `gantry_station`, ... | A truss with cabins on its decks, tower cranes, a load on the hook | Dunmore |
| Rig | `rig_station`, ... | A six-sided rig with its tanks outside, a derrick, a drill down into a rock | Stillwater |

Any owner can have any shape in any colours. The hulls are made of parts in `scenes/stations/bodies/`, and any part goes with any other:

- a **body** at the station's origin: 25 m below it is where the crown stands, 196 m below where the foot hangs, and from 150 m down it is a neck 17 m in radius, where the modules' places are;
- a **crown**, its foot at its origin (put it at y -25);
- a **foot**, its top at its origin (at y -196; -256 on a large base, below its spine).

They are our own geometry on the station's atlas, so the `Theme` paints them: `tools/station_modules/build_bodies.py` (Blender) writes each part's looks and its collision mesh to `assets/stations/bodies/`. `tools/station_modules/shapes_preview.tscn` takes pictures of all the shapes.

### Making a shape

1. New inherited scene from `small_base.tscn`, and another from `large_base.tscn`.
2. Instance a body, a crown and a foot, ours or others, at the heights above.
3. Move the pods to the body's faces: a pod's back is 83.2 m behind its origin, and its origin is 100 m below the station's. `FACES` in the script says how far out each body's faces are and which way they look.
4. Choose the hull's colours in `Theme`.
5. Make its `StationShape` (`assets/stations/shapes`: name, a line about it, the small scene, and the scene of each `StationPlan`), and add it to `Shapes` in `assets/stations/catalog.tres`.
6. Run `tests/station_shapes_test.tscn`: it checks every shape in the catalog, its hangars' rooms and ways in, and the modules in all its places.

### Whose style

An organisation has its own `Shape` and `Hull` (the paint), and every base it builds in play is in them. A company born in play has one of each, always the same (`StationShape.StyleOf`). A pilot picks them at the works terminal when ordering a bigger base, with the station turning in a picture beside the lists (`StationPreview`); the lists start at what the station has. The paints on offer are `Hulls` in the catalog. The ring base comes in one shape, in any colours. A station that is sold keeps its shape and colours.

### The owner's sign

Over the door of every hangar pod there is an `OwnerSign` (`scenes/stations/props/owner_sign.tscn`): the logo of whoever owns the station now (`Organisation.Logo`), or their name if they have none. It changes when the station changes hands, on every machine.

## Colours

A station keeps the modules as they are and adds a `PaintTheme` node named `Theme`: `Swaps` says which material takes the place of which, for every `ModelPaint` below the node's parent, in the editor too. `keel_station.tscn` swaps `synty_station.tres` for `synty_station_works.tres`, the same material on another atlas. The hangar's inside and door are on the plain atlas, so they keep their colours unless that is swapped too.

## Landing pads

A hangar's door lets ships in; a **landing pad** inside takes them. `scenes/stations/props/landing_pad_small.tscn` is the one for small ships: its root node has the `LandingPad` script, everything else in the scene is looks (the platform, its solid, the glow). A pad for big ships is the same script with other numbers and other looks.

### How docking goes

1. The pilot asks the station for a dock (COMMS: REQUEST DOCKING). Traffic control clears a hangar and **one pad in it** that the ship fits on and that no other ship has. COMMS shows both (`HANGAR 1 PAD 2`). The door opens and the beacon lights. With no pad free the ship goes in line (`PadQueue`: pilots and cargo ships in one line, in the order they asked; COMMS shows `QUEUE 2`). When a pad is free for it the station calls it and keeps the pad `StationRadio.ConfirmSeconds` (60): REQUEST DOCKING again, now CONFIRM DOCKING, clears it. With no answer it is out of the line and the pad goes to the next ship; so it is with its radio off or out of reach.
2. Only that pad glows **red**, and only that pad takes the ship: over any other pad nothing happens. The radio hears the pad's beacon, and FLIGHT takes the RADAR screen to show the pad from above: the pad's square, the ship in the middle, and bars for yaw (bottom), roll (top), pitch (left) and height (right).
3. Over the pad, within its leeway, turned as it is and level, the glow turns **green**. All that is left is to come down.
4. Low enough (within `CaptureHeight` of its resting place) and slow, the clamps take the ship: the game moves it slowly (`SettleSeconds`) to its exact place. Docked, the thrusters no longer move it. The glow turns **blue**. The station shuts the door once every ship it cleared to that hangar is docked.
5. To leave, the pilot asks the station (COMMS: REQUEST LAUNCH). The door opens, the glow turns **amber**, the clamps lift the ship `LaunchHeight` and let it go. Once the ship is out of the hangar, the door shuts and the clearance is over.

A hangar can have several pads, and so hold several ships, one to a pad. The door is open while any ship cleared to the hangar is on its way in or out. A hangar with no pads works as before: it takes one ship at a time, the door opens, and the ship can come in and out, but nothing holds it.

### Putting a pad in a hangar

1. Open the hangar's scene (`scenes/stations/props/hangar_big.tscn`) and instance the pad scene into it, once per pad. It can go anywhere under the hangar's root, or under any node inside it. The pad finds the hangar's `HangarDock` (the `Dock` node) by itself. Pads are numbered in the order they are in the scene tree, from 1, unless you set `Number`.
2. Place it on the floor. The pad's origin is the **deck, where people and ships stand** (not the top of what stands round it), its +Y is up, and its **-Z is where a docked ship's nose points**. The `Nose` marker in the scene shows that way. Turn the pad about Y to choose whether ships park facing the door or facing in.
3. Leave room. A ship's middle comes down over the pad's origin, so the whole ship must fit there: the pad's `MaxFootprint` plus some margin to the walls, and the hangar's door must let it through.
4. Run the game (or `tests/landing_pad_test.tscn`, which puts a pad in a hangar in code) and dock.

The station must be one whose hangars have a `HangarDock` node, as `hangar_big.tscn` has. Every station that uses the hangar scene gets the pad: the four hangars of the Synty station all share `hangar_big.tscn`.

### The pad's fields

| Field | Meaning |
|---|---|
| `Number` | Its number in the hangar, as the radio and COMMS give it (0: by its order in the scene) |
| `MaxFootprint` | The biggest ship it takes, width (x) by length (z), metres. Ships are measured by their hitboxes |
| `MaxHeight` | And its height |
| `Clearance` | The gap between the platform's top and a docked ship's lowest point, metres |
| `Leeway` | How far across from the pad's middle the ship's middle may be to count as over it, metres |
| `HeadingLeeway`, `TiltLeeway` | How far the nose may be turned from the pad's heading, and the ship tilted from level, degrees |
| `CaptureHeight` | How far above its resting place a lined-up ship must come down for the clamps |
| `CaptureSpeed`, `CaptureSpin` | The most it may be moving (m/s) and turning (degrees/s) for the clamps |
| `SettleSeconds` | How long the clamps take to bring it down to its place |
| `LaunchHeight`, `LaunchSeconds` | How high the clamps lift it before letting go, and how long that takes |
| `GuidanceRange` | How far the beacon's guidance reaches, metres |
| `GlowNode` | The name of the pad's child that holds the glow (`Glow`). Every light below it takes the state's colour, and every mesh gets it as the instance shader parameter `glow_color` (`assets/materials/pad_glow.gdshader` has it). All are hidden while the pad waits for nobody. It is a name, not a node path, on purpose: Godot rewrites node paths when you duplicate a node, and a duplicated pad then lit the first pad's glow |
| `WaitingColor`, `AlignedColor`, `HoldingColor`, `DockedColor`, `LaunchingColor` | The glow's colour in each state |

### Making a pad for big ships

Make a new scene the way `landing_pad_small.tscn` is made, rather than scaling the small one: its numbers are in metres and do not follow the node's scale.

1. A `Node3D` root with `scripts/Space/LandingPad.cs`. Set `MaxFootprint` and `MaxHeight` to the ships it is for (Synty's cruisers are 23 to 37 m wide and 50 to 52 m long). Give it a larger `Leeway` and `CaptureHeight`, and longer `SettleSeconds` and `LaunchSeconds`, to suit them.
2. The platform: any model, with a `Solid` (its collision mesh, or `BoxShape3D` children) so ships bump into it. Put its deck at the root's origin.
3. The glow: a `Glow` child holding meshes that use `pad_glow.gdshader` (a cylinder rising from the pad, a ring round it) and a light. The shader's `height` should be the mesh's height. Make the column about as wide as the `Leeway`.
4. A `Marker3D` along -Z helps to see which way ships will park.
5. Put it in a hangar big enough for those ships. The station only clears a hangar for a ship if one of its pads fits the ship.

A pad for a ship's own hangar is the same scene in another size (`scenes/ships/parts/hangar_pad.tscn`): see "Ships to walk in" in [ships.md](ships.md).

Pads only work inside a hangar with a `HangarDock`. Pads out in the open are not supported yet.

## Redhold

Red Maw's base in sector 3 (`scenes/stations/redhold.tscn`), our own sphere, not a Synty model: `tools/pirate_base/build_redhold.py` (`blender -b -P`) builds it and writes `assets/stations/redhold/redhold.glb` (what is seen) and `redhold_collision.glb` (the `Solid`: all but the door leaves and the guide lights). Its faces point at swatches of Synty's atlas; `assets/materials/redhold.tres` (`synty_retint.gdshader`) paints it with the belt's panels darkened and the cyan lights red, and `redhold_lights.tres` runs the runway lights on the deck along their second UV. The script prints where each turret goes, which is how the `Turrets` transforms were set.

The hangar is a plain room (72 x 36 x 190 m) to be dressed with Synty pieces. Its door is two leaves parting sideways: one `MeshSlide` with `Travels`, a travel for each mesh. Two small pads stand at the back; the two big pads in line in front of them wait for a big pad scene (`PadGuides` in the .blend show where). The market (energy, food, and the goods pirates bring in) is set in `scenes/sectors/sector_03.tscn`, as for every station.

## Hull panels

`tools/station_bay/hull_panels.py` cuts slices of the ring's outer band (an angle and a height, `PANELS`), unrolls them flat and writes them as panels: 30 x 30 m, facing +Z, the skin at z = 0 and its plates standing out up to 4 m (0.6 m behind it). They have the ring's plates, colours and lit windows. A: light, B: white, C: blue. Scale them to fit; cover their edges with `hull_trim.tscn`.

`tools/station_bay/hangar_preview.tscn` (the hangar alone, with a cruiser and a fighter for scale) and `preview.tscn` (the station) take pictures with a `ViewShots` node into `user://` (they need a window).

## DetailRange

What is not worth drawing from afar. `DetailRange` is a plain node: everything under its parent goes, picture and shadows, past `Range` metres from the camera, except the nodes named in `Keep` and what is under them. Lights fade out over the last 100 m.

`hangar_big.tscn` has one ("Detail", 1000 m): a hangar's inside is most of a station's triangles (over 400,000 of 637,000 for the four) and shows only through an open door. It keeps the doors, the casing, the dock's beacon and the number. New things put in the hangar are covered without further ado; add to `Keep` anything that must show from outside. `FarPlug` is a dark quad in the mouth that starts where the inside ends, so an open door is not a hole through the ring.

Meshes whose names end in `_small` go much sooner (`SmallRange`, 60 m) and cast no shadows. `tools/station_bay/lods.py` makes them, for the loose parts under 50 cm of the hangar's meshes, when `build_hangar.py` runs.

## Levels of detail in a big mesh

The engine picks a mesh's level of detail by the camera's distance to the whole mesh, so a single mesh for a room you stand in is always at its finest. That is why `build_hangar.py` cuts the room into columns 20 m wide (`lods.cut`), each with levels of its own. Keep moving parts whole (`lods.split_small` takes only their small parts). Small props need nothing: their imported levels already work.

## Occluders

`hangar_big.tscn`'s `Occluders` are invisible planes on the room's outer bounds: from inside, what is behind them is not drawn (the other hangars, most of the station); from outside, neither is the room. `Mouth` is on only while the door is quite shut (`HangarDock.DoorOccluder`). An occluder must stand outside everything that can be seen from its side, so anything built past those bounds needs them moved. Occlusion culling is on in each sector's viewport (`GameSettings.ApplyTo`; the project setting is not needed for it); it hides things from the picture, not from shadows.

## Solid

Every module and part has a `Solid` node: what ships bump into, and what stops rounds, missiles and drones. Its surface is made of triangles, taken from:

- `Shape`: a model whose meshes are the surface. For the station modules, Synty's collision meshes (`SM_Ship_Station_0N_Collision.fbx`: 92 to 1,136 triangles each, close to the hull but far fewer triangles than the visible model). They are not in the pack's source files: `tools/import_synty.cmake` takes them out of the Unity package.
- `CollisionShape3D` children with a `BoxShape3D`: for small parts with no collision mesh (the turrets and the tube have one box per piece).

A solid may be hollow (the triangles do not have to close round anything), so a hangar's walls, floor and ceiling can be a solid a ship flies into. A ship's hitboxes are tested against the triangles near it; it bounces off as it does off rocks, and the hull takes the energy the crash took. Solids do not move. If the node is turned or scaled in the editor its triangles follow. `CellSize` (25 m) is the size of the grid the triangles are filed in. It only changes how fast the tests are, never their result.

Solids do not yet block radar or seeker lines of sight. Rocks do.

## AvoidCapsule

Every module has an `AvoidCapsule`: a rough shape round it that AI pilots' lidars (`RockSensor`) keep clear of, as they keep clear of rocks. The pilot steers round the capsule, not round every spar. The capsule is not solid. The lidar also sees the structures themselves (every `Solid`: a station's modules, a gate's rings), so something with no capsule, such as a gate a ship has to be able to fly through, is still seen; going into a station (`RockSensor.Entering`) it sees neither that station's capsules nor its solids.

| Field | Meaning |
|---|---|
| `Radius` | The capsule's radius (m) |
| `Height` | The length of its axis between the centres of its two caps (m); 0 makes a sphere. The axis is the node's Y: turn the node to lay the capsule down |

Make the capsule hold the whole module. A pilot already inside one does not see it, so a ship that starts there is not trapped.

A ship that means to go inside the station (to dock) sets its sensor's `Entering` to the station's root node. The capsules below that node are then not seen, and only the solid walls are in its way.

## Planets

A sector is wider than a camera's far plane (120 km). A planet is a `DistantBody` node at its true place with its mesh in a `Body` child: past what the camera can hold, the body comes closer and shrinks by the same share, so it looks the same. Set `Radius` to that of the outermost mesh. Its meshes use `assets/materials/planet_surface.gdshader`, which writes the depth of the planet's real place: ships and stations stay in front of it or behind it as they really are (on the Compatibility renderer it keeps the depth it is drawn at, so distant things in front of a planet can hide behind it there). A material of another kind on a planet needs the same few lines. Transparent layers (clouds) can't write depth, and meet the depth they are drawn at. The body casts no shadows.

## Surfaces

`assets/surfaces/<name>/` holds tiling materials anything can use: `brushed_metal`, `floor_paint`. Each is a plain `StandardMaterial3D` with its albedo, roughness and normal maps, made by `tools/surfaces/make_surfaces.py`. A surface needs a mesh with real UVs: Synty's models point their faces at single texels of an atlas, where a tiling map shows nothing. `build_pad.py` shows how: it splits the faces into meshes of their own (`Pad_Paint`, `Pad_Plate`), maps them flat from above, one unit of UV to the metre of the model, and `ModelPaint`'s `ByMesh` gives each its material. To change how a surface tiles, set `uv1_scale` on its material.
