# Ships: hulls, thrusters, engines and jammers

How a ship flies, how fast it goes, how hard it turns and how its engine and jammer behave all come from four kinds of resource (`.tres` files). No program on the ship's computer holds a top speed or a turn rate: FLIGHT reads them from the ship's rating plate, which is worked out from these resources. Change a number in the editor and the same software flies the ship differently.

| Resource | Script | Folder | Fitted where |
|---|---|---|---|
| Hull | `ShipSpec` | `assets/ship/hulls` | `Spec` on the ship's root (`ShipBody`) |
| Manoeuvring thrusters | `ThrusterSpec` | `assets/ship/thrusters` | `Thrusters` inside the hull resource |
| Main engine | `EngineSpec` | `assets/ship/engines` | `Spec` on the ship's `Engine` node (`EngineDevice`) |
| Jammer | `JammerSpec` | `assets/ship/jammers` | `Spec` on the ship's `Jammer` node (`JammerDevice`) |

The player's ship is `Ship` in `scenes/main.tscn`; the AI fighter is `scenes/ships/ai_fighter.tscn`. Both use `hull_fighter.tres`, `engine_d50.tres`; the player carries the DJ-3 jammer and the AI the NJ-2.

To make a new tier: duplicate a `.tres` in the editor (or copy the file), change its numbers and its `Model` name, and fit it on a ship. A new jammer model must also be added to the `Jammers` list of `SessionNode` in `main.tscn`, so other players' machines know it in a network session.

## Ships from parts

A hull needs no model of its own: its exterior can be a scene of parts, placed in the editor like the freighter's (`scenes/ships/freighter_01_exterior.tscn`, used by `hull_freighter.tres`). Synty's parts have no sockets, so they are lined up by eye. This is for designers: players buy factory hulls.

A part is a scene in `scenes/ships/parts`: a `ShipPart` root with `Mass` (kg), the model with its paint, and a `HitArea` with one or more box shapes, which are its hitboxes. An engine part also has its `EnginePlume` nodes: Synty's flame particles, tuned to burn steady (`Life`, `Flames`, `SizeVariation`), their length following the push within `ResponseSeconds`, the same random numbers in all the engines of a ship. For another size, make another part scene: don't scale an instance.

To build a ship: make a scene with parts and `Hardpoint` nodes, point a hull's `Exterior` at it, and run `tools/ship_mass/ship_mass_tool.tscn` (F6 in the editor, or headless). It writes each such hull's `Mass` and `Inertia`, spreading each part's mass over its boxes, and prints the centre of mass: keep it near the scene's origin, where the ship turns. Run it again after changing parts. Push, veil and cargo stay in the hull, and `tests/ship_parts_test` fails if the freighter's numbers are stale. A ship to park on a small pad must fit 24 x 24 x 12 m (`LandingPad.MaxFootprint`, `MaxHeight`), measured by its boxes.

`scenes/ships/ai_freighter.tscn` is the freighter with the AI's systems, painted by its `Theme` node (`PaintTheme`). Its radar echo is 20 m² (a fighter's 4): radars find it from ~9.5 km. It only patrols for now.

## Scouts

`scenes/ships/scout_s3.tscn` and `scout_s4.tscn` are the AI fighter's systems on Synty's Stealth_03 and Stealth_04
(`stealth_03_exterior.tscn` and `stealth_04_exterior.tscn`; hitboxes made by the hitbox tool from the Unity package's
collision meshes). Unlike Fighter_03 these models face -Z already: their exteriors are not turned. Two lasers on the nose
hardpoints, decoys, radar, warning receiver, radio and a cruise generator; no missiles, scanner or jammer. Their hulls
(`hull_scout_s3.tres`, `hull_scout_s4.tres`) are lighter than the fighter's on the same D-50 engine, so they are faster
on it (about 520 and 560 m/s against 400). Their generators (`generator_g1s.tres`, `generator_g2s.tres`) push less than
the G-1, sized to their mass: in cruise about 3,650 and 3,940 m/s, under the 4096 m/s the inertial unit and the network
carry. The S4 also spools in 2.5 s instead of 4, echoes 1 m² instead of 2, runs cooler, leaves a fainter wake and carries
6 t of hydrogen instead of 4.

## Liveries

A ship flying for an owner wears the owner's paint: `LiveryCatalog.Wear` gives it a `Theme` (`PaintTheme`) whose
`Livery` takes the place of Synty's atlas and of any other paint under it (glass and other materials stay). An
organisation's `Livery` is an ordinary paint material (`synty_paint.gdshader`, `assets/materials/paint_*.tres`); owners
with none wear one of `assets/materials/liveries.tres`' `Free` paints, picked by their id. A livery is listed in that
catalog's `Paints`, and travels with a ship's spawn as its place there (`NetBody.Look`).

## The physics in one paragraph

Ships fly on their generator: the engines push against the **veil**, a field that holds on to the sector's thin medium, and the veil pulls back with the square of the speed, like air. So every direction has a **top speed**, where the push meets the drag, and every axis of turning has a **top turn rate**. The veil grips much harder across the hull than along its nose, so a slide bleeds off and the path follows the nose, more the faster the ship goes; that is what lets a ship turn without sliding. Missiles are rockets and feel none of it.

The formulas the rating plate uses (and that you can use to tune):

| What | Formula |
|---|---|
| Acceleration that way | push / mass |
| Top speed that way | sqrt(acceleration / veil drag that way) |
| Turning acceleration | torque / inertia about that axis |
| Top turn rate | sqrt(turning acceleration / veil spin about that axis) |
| Coasting from v, the time to halve the speed | 1 / (veil drag x v) |


## Cruise

A `CruiseDevice` with a `GeneratorSpec` (`assets/ship/generators`) thins the veil. `Thinning` is the most it divides the drag by, and also the density of the medium at which it drops out; `Push` replaces the main engine's in cruise; `Megawatts` is drawn from the engines capacitor; `BrakeAcceleration` limits how hard the veil may brake the ship as it comes back. With k the veil's drag:

| What | Formula |
|---|---|
| Veil's drag in cruise | k x clamp(density / thinning, 1 / thinning, 1) |
| Density | 1 + the sum of (Reach / distance)² over the sector's `MediumMass` nodes |
| Where it drops out, by a lone mass | Reach / sqrt(thinning) |
| Top speed | sqrt(push / mass / drag in cruise) |
| Radar echo in cruise | the hull's + `WakeEcho`, as thin as the veil is; range goes with its fourth root |

A station's or planet's `MediumMass` is a child node with a `Reach`; to drop out r metres from it with a G-1, Reach = 5.74 r. Keep each sector within ±2,000 km of its centre (what snapshots carry), and a ship's top under 4,096 m/s (what the inertial unit and snapshots read).

### Against an interdictor

An interdictor's beam works on the medium a generator is thinning: a ship out of cruise (its generator off, or still spooling up) has none, and no beam holds it (`CruiseDevice.Thicken`; the interdictor's "on a target" bit stays off, and TUNE has nothing to show). On a ship in cruise it adds (Reach / distance)² to the density on a frequency that wanders (`InterdictorDevice.BandAt`, 0-255 band, 0.5-4 Hz). The generator cancels up to `Rejection` of it: all of that within `TuneFlat` of `TuneBand` of the beam's frequency, falling to none at `TuneBand`. Over `Thinning` from a beam it holds for `HoldSeconds`, then drops out; a mass still drops it at once. `TuneRate` limits how fast it retunes. TUNE.COM takes the RADAR screen while a beam is on: the two waves swept one above the other (as many waves in both when tuned) with bars for the share cancelled and the strain; keys `,` and `.`. An `InterdictorBuoy` is the same beam from a fixed point on any cruising ship within `Range`, for hazards on routes (one in sector_01, off the line to the gate). AI fighters carry one and turn it on what they have locked when it goes faster than their own engine alone takes them (`FighterAi.InterdictAboveShare`, 1.3: above what their boost gives): one they couldn't follow out of cruise. The speed is read off the radar track over about half a second, started again on each new lock. They hold the beam while the lock holds, or it would only spool up again. A ship they are only looking over (reading its hold) they follow instead, in cruise if need be: a ship dropping out brakes harder than any radar's gate can follow, so the lock, and the reading with it, would start again.

### AI pilots in a chase

Whatever a `FighterAi` goes after (attacking, intercepting an echo, searching where it was last seen, looking a ship over) it closes on with one rule (`Pursue`): as fast as its brakes can still take back by the time it gets there (`BrakeShare` of its reverse thrust), plus how fast the other draws away and moves across, so it comes up alongside going as the other goes. Faster than its engine alone takes it, it wants its cruise generator (`ChaseCruiseAbove` of the engine's top), slower it doesn't (`ChaseCruiseBelow`); the chase's say over the generator outlasts the chase by `ChaseMemorySeconds`, so a sweep that misses the quarry doesn't drop it out. An echo's speed is read off two sweeps. The flight assist's throttle is a share of the rating plate's top now, which in cruise is the generator's on the thinned veil (`ShipBody.TopSpeedNow`). Its lidar's speed limit (never faster than it can stop within what it sees) holds only out of cruise: the generator works only far from masses, rock fields too.

A ship on a record that leaves its way (to attack, to run, to fight off who attacks its ward) goes on as its way had it going: where it was, as fast, its generator as its crew worked it (`CargoRun.LetGo`, `CruiseDevice.TakeOver`).

## Construction ships

`assets/ship/models/constructor.tres` (a `ShipModel` with `Builder`): 306 m, too big for any hangar, so it moors beside stations. `tools/construction_ship/build_constructor.py` (Blender) makes it out of Synty's Massive Transport: a frame of trusses with loads in it where the hull was closed, and cranes on top; the result is Synty's geometry and goes to `assets/synty/cut` (and the private art repository). It flies on an HKP D-4000 engine (four nozzles) and C-1800 thrusters. Hired by the hour (`HirePerHour`) to build modules and bases (docs/universe.md "Building").

## Ships meeting ships

`ShipCollision` runs after `ShipContact` in a ship's step: its hitboxes against those of the ships near (`Spatial.Ships`), along the way both went this step, so a fast ship can't go through another. The impulse goes by their masses, with the hull's `Restitution` and `Friction`; the energy lost goes to the hulls, half each, as in a crash into a rock. A ship held by a pad or on its way doesn't move, and its hull takes its half. A crash taking `BlowJoules` from a hull counts as a blow from the faster ship (`Combat.Struck`), so ramming is an attack.

In a session each machine works out its own ships against what it sees of the others (`ISolidShip.MovedHere`). AI pilots see ships moving (`RockSensor`): along each ray it reckons how far it goes before a ship near would be in the way, where that ship will be by then, so one keeping pace alongside is no danger and one it closes on fast is seen from far off (ships are looked for within `ShipRange`, or twice its speed over `ShipSeconds` if that is more). Drones are not solid yet.

## Cargo scanner (`ScannerSpec`)

`assets/ship/scanners`: `Seconds` it must stay on a ship the radar has locked (CS-1 15, CS-2 8), `Range`, `Megawatts`. `ScannerDevice` is on bus slot 20; a pilot works it through SCANNER.COM on the desktop, a ship's AI calls `Start()` with no program in the way. A lost lock starts it over, and a jammer can make that happen until the ship reading it comes close enough to burn through. Pirates read a ship before firing on it (`CargoView.LookOver`, `Personality.PrizeTonnes`, `LookAgainHours`). A cargo pod can be read as well: locked like a ship, it gives the seal it was closed with (its owner's, or whoever opened it and closed it again: then its cargo is stolen), the good and the tonnes.

## Wrecks

A destroyed ship stays where it was, a cold radar echo as big as its hull (`WreckEcho`, made by `ShipSignature` for a ShipBody and by `RemoteShip` for a player's puppet: no heat, no wake, `Alive` stays false for everything else that asks, such as missiles, spawner counts and the network's destroyed bit). Puppets of destroyed ShipBody ships stay shown on every machine, so each sees the wreck and its echo. AI pilots and drones tell a dead hull, a pod or chaff by sight: a locked contact within `SightRange` that is no working ship is let go and left alone (`FighterAi.Dead`, `Drone.Junk`).

## Escape pods

A hull that gives way is a wreck at once, but a big one holds together for a while: `ShipSpec.BreakUpSeconds` if the last blow took no more than what was left of it, less in proportion the further it went past that (a blow of the hull's whole integrity past it leaves no time). Lasers wear a hull down and leave time; a warhead on a ship nearly gone does not. Fires run along it until it blows up. A hull with 0, all the small ones, blows up at once as before.

In that time whoever is aboard can get away in the hull's pods, `ShipSpec.Pods`. Each is a `PodBay`: the `Pod` in it (a `ShipModel`), its `Seats`, the `Room` it is in, `ReachSeconds` from there and `FarSeconds` from any other room, and where the pod is `Launch`ed, in the ship's frame, clear of the hull. The freighter has one; the transport nine, behind the hatches of its pods' room. Who gets to them, and what becomes of them, is in [universe.md](universe.md), "Escape pods".

A pod is a ship like any other: `assets/ship/models/escape_pod.tres`, `hull_pod.tres`, `scenes/ships/escape_pod.tscn`, with its own small engine and generator, no weapons, no shield, 100 points of hull. It burns no hydrogen.

**A ship that changes hulls** (a player's, which becomes the pod) keeps its scene and takes what the hull brings: `Exterior` in place of the scene's own (`HullShell`: hitboxes, plumes and hardpoints too), `Integrity`, `Echo`, `Shielded`, `Engine`, `Generator` and `PlantMegawatts`. All of these are optional: a hull that leaves them out has what its scene has. Other machines are told the hull with the fitting (`RemoteShip.Fit`), and how long a wreck will hold with its snapshots.

`tests/escape_records_test` (records), `tests/escape_pod_test` (the game's own scene), `tests/session_big_ship_test` (a guest).

## Hull (`ShipSpec`)

| Field | Units | What it does |
|---|---|---|
| `Mass` | kg | Divides every push: a heavier hull accelerates, strafes and tops out slower with the same engine and thrusters. |
| `Inertia` | kg m² | About the ship's X (pitch), Y (yaw), Z (roll). Divides the thrusters' torques: a bigger moment turns slower. |
| `Thrusters` | `ThrusterSpec` | The manoeuvring thrusters fitted. Empty: the plain thrust fields of this resource are used (tests do this). |
| `VeilDrag` | 1/m | The veil along the nose. Sets the top speed with the engine: 3.1e-4 with 50 m/s² gives about 400 m/s. Higher: slower ship, and it slows by itself sooner. |
| `VeilCross` | 1/m | The veil across the hull: X sideways, Y up and down. This is how **aerodynamic** a hull is: higher grips the medium harder, so slides die faster and safe turns are tighter (the more so the faster the ship goes); it also caps strafing speed, and a hard turn bleeds more speed. A fighter's is high, a freighter's low. |
| `VeilSpin` | 1/rad | The veil against turning, about X, Y, Z. With the thrusters' torques it sets the top turn rates. Higher: lower top rate. |
| `RatedAcceleration` | m/s² | What the structure takes along the nose. Only the main engine checks it: an engine pushed (hacked) past it damages the hull. A stock engine fitted to a hull stays under it. |
| `StressDamagePerSecond` | points/s | Hull damage at twice the rated acceleration (proportional below that). |
| `ThrustMegawatts` | MW | What the thrusters draw from the engines capacitor at full: the main engine all of it, each strafe half, each turn a quarter. |
| `MainThrust` | N | Only for a ship with no engine device (and the scale the thruster commands are worked in). |
| `ReverseThrust`, `LateralThrust`, `VerticalThrust`, `PitchAcceleration`, `YawAcceleration`, `RollAcceleration` | N, rad/s² | The plain thrusters, used only when `Thrusters` is empty. |
| `Restitution`, `Friction` | 0..1 | How it bounces off rocks and slides along them. |

## Manoeuvring thrusters (`ThrusterSpec`)

| Field | Units | What it does |
|---|---|---|
| `ReverseThrust` | N | Braking and flying astern. |
| `LateralThrust` | N | Sideways. Also what yaw bends the path with in a safe turn. |
| `VerticalThrust` | N | Up and down. Also what pitch bends the path with: **the main number for safe turns**, since a ship turns mostly by pitching. |
| `Torque` | N m | About X (pitch), Y (yaw), Z (roll). How fast the nose swings (acceleration) and, with the hull's `VeilSpin`, its top turn rate. |

More thrust with the same hull means more acceleration that way and a higher top speed that way. To get more acceleration (quicker out of a slide, tighter turns) without the ship strafing faster, raise the hull's `VeilCross` as well.

## Main engine (`EngineSpec`)

The engine has its own controller, a small computer with firmware in ROM (`software/engine/engine.asm`), separate from the ship's computer. The ship asks for thrust; the controller gives it until it reckons the core too hot, then cuts the engine out and lets it pulse. It does not measure the core: it works its temperature out from the coolant's, as the cooling unit reports it, plus 80 C for each rating's worth of thrust, and only looks four times a second. Cut-out 250 C, resume 200 C (in the firmware).

| Field | Units | What it does |
|---|---|---|
| `RatedThrust` | N | What the controller gives at full, as it leaves the factory. With the hull's mass and `VeilDrag` it sets the top speed. |
| `MaxThrust` | N | What the engine can physically give, whatever its controller is told (a hacked trim): unpublished. |
| `HeatAtRated` | MW | Heat into the core at the rating; it grows with the thrust. |
| `CoreCapacity` | MJ/K | How much heat the core soaks before it warms: higher takes longer to reach the cut-out. |
| `CoreConductance` | MW/K | Core to coolant. |
| `CoolantCapacity` | MJ/K | The coolant loop's heat capacity. |
| `RadiatorConductance` | MW/K | Coolant to space, with an even share of power to the engines. Higher: more thrust kept up without cutting out. |
| `SinkTemperature` | C | What the radiators bring the coolant down to with nothing to carry. |
| `CoolingWithNoPips`, `CoolingWithMostPips` | factor | How much harder the cooling works with no power to the engines and with the most (an even share is 1). |
| `BoostCooling` | factor | The cooling boost (the pilot's boost key, held): pumps and radiators driven this many times harder. |
| `BoostMegawatts` | MW | What the boost draws from the engines capacitor. |
| `SafeTemperature` | C | Above it the core wears: the engine loses thrust for good (until repaired by the insurer). |
| `WearPerDegreeSecond` | share | Thrust lost for each degree over safe, each second. |
| `FailTemperature` | C | The engine fails here. |
| `FailDamage` | points | What the failure does to the hull, past the shields (the default destroys a fighter). |
| `RadiatorGlowPerMegawatt` | heat units/MW | What heat seekers see of the radiators for each MW they give off: cooling hard is a bright target. |
| `CoreGlow` | heat units | What heat seekers see of a core at the failing temperature. |
| `FirmwarePath`, `InstructionsPerSecond` | | The controller's firmware and speed. |

At steady thrust f (of the rating) the core settles at about sink + f x heat x (1 / (radiators x cooling) + 1 / core conductance). With the D-50 on an even power share: full throttle gives the rating for about 24 s, then pulses at about 56%; half throttle never cuts out; with the boost held it keeps up about 85%. More power to the engines keeps up more.

The controller's flaws, for players who write their own software: it trusts the coolant reading (the cooling unit has a calibration mode), it only looks at the core four times a second, and it has a bench mode, opened by a service sequence, with no cut-out and a thrust trim. All of them get more thrust out of it, and all of them cost the engine: it wears, it can fail, and past the hull's rating the structure breaks. The registers are in `scripts/Ship/EngineDevice.cs`.

## Jammer (`JammerSpec`)

| Field | Units | What it does |
|---|---|---|
| `NoiseAt1Km` | ratio | The noise it puts into a radar 1 km away, sending all round. Falls with the square of the distance, the echo with the fourth power, so radars burn through close in. |
| `BeamGain` | factor | Aimed (RWR.COM aims it at the radar that locks the ship), how much more it puts into its beam. 1: it cannot aim. |
| `BeamDegrees` | degrees | The aimed beam's width. |
| `Deception` | bool | It can copy a tracking radar's echo and walk the copy away (range gate pull-off). Without it, asking for deception gives noise. |
| `RepeaterAt1Km` | ratio | The copy's strength at 1 km: it must beat the skin echo to take the tracker. |
| `CaptureSeconds` | s | The copy sits on the echo this long first. |
| `PullAcceleration` | m/s² | How fast the copy runs away. Faster than the victim's tracker can follow and the tracker drops it (about 100 m/s² against the fighter's radar). |
| `MaxPull` | m | How far it pulls the gate before it stops. |
| `DropSeconds` | s | Silent after a pull, so the gate is left on nothing. |
| `Megawatts` | MW | Drawn from the systems capacitor (against the shields); all of it ends as heat. |
| `Signature`, `HeardAt1Km`, `ToneHz` | | What warning receivers make of it: they hear a jammer far beyond the range it hides the ship at. |

## The fighter as it is

| | Value |
|---|---|
| Hull | 20 t; inertia 80 000 / 100 000 / 40 000 kg m²; veil 3.1e-4 along, 0.006 across; spin 0.93 / 1.75 / 0.47 |
| Thrusters (T-35) | reverse 0.7 MN, sideways 1.0 MN, up and down 2.0 MN; torque 168 000 / 112 000 / 168 000 N m |
| Engine (D-50) | rated 1.0 MN (50 m/s²), most 1.6 MN |
| Top speeds | about 400 m/s ahead, 336 astern, 91 sideways, 129 up and down |
| Top turn rates | pitch 1.5 rad/s (86 deg/s), yaw 0.8 (46), roll 3.0 (171) |
| Safe turns (B) | about 52 deg/s at 150 m/s, 42 at 250, 40 at 380, keeping most of the speed |
| Free turns | the nose swings at 86 deg/s, the path at 51-58 deg/s, sliding 40-60 degrees and losing half to three quarters of the speed in 3 s |

## Recipes

- **Faster ship:** more `RatedThrust` on the engine, or less `VeilDrag` on the hull (it also coasts further).
- **Tighter safe turns:** more `VerticalThrust` (and `LateralThrust` for yaw) on the thrusters, more `VeilCross` on the hull (most effect at high speed), or a lighter hull.
- **Quicker nose (aiming):** more `Torque`, less `Inertia`, or less `VeilSpin` (a higher top rate).
- **Heavy, sluggish ship:** more `Mass` and `Inertia`, low `VeilCross`: it slides through its turns.
- **Engine that runs hot:** more `HeatAtRated` or less `RadiatorConductance`: it cuts out sooner and pulses at a lower share.
- **Cheap jammer:** noise only, `BeamGain` 1; a better one aims; the best also deceives.

The tests that measure all this: `drive_test` (veil, engine), `flight_test` (FLIGHT against the rating plate), `jammer_test`.

## Weapons and decoys

Every weapon and decoy is a model: a resource per model in `assets/weapons`, so a new one, or a better one, is a new `.tres` and nothing else.

| Resource | Folder | Used by |
|---|---|---|
| `MissileSpec` | `missiles/` | `Missile`, in a scene of `scenes/weapons` |
| `LaserSpec` | `lasers/` | `LaserDevice` |
| `TurretSpec` | `turrets/` | `TurretDevice` |
| `ChaffSpec`, `FlareSpec` | `decoys/` | `ChaffCloud`, `Flare`, in a scene of `scenes/weapons` |
| `DispenserSpec` | `decoys/` | `DispenserDevice` |
| `AmmoSpec` | `ammo/` | the turret's magazine (`TurretSpec.Ammunition`) |

### Computer and display card

Every ship has two sockets inside, `Computer` and `Display` (`Fittings.Sockets`): the ship computer's model
(`ComputerSpec`, assets/ship/computers) and its display card's (`DisplayCardSpec`, assets/ship/displays/cards). What a
hull comes with is `ShipSpec.Computer` and `ShipSpec.DisplayCard`; a hull that names none has what its scene has, and
its pilot can't change it. They are bought and fitted like a hardpoint's pieces, and never left empty.

| Model | What it is |
|---|---|
| SC-5 | An 8086 at 4.77 MHz, 400,000 instructions a second: every fighter's |
| SC-186 | An 80186 at 10 MHz, 1,600,000 a second: the transport's |
| DC-3 | Text and pictures of three colours: every fighter's |
| DC-16 | Also draws by itself, in sixteen colours, what a program lists for it: the transport's |

A fighter with the better ones runs the same programs on the same screens, with time to spare for more of them; pages
made for its small screens in sixteen colours are still to be written. `tests/arms_test`.

### Hardpoints

Weapons are mounted on a hull's hardpoints: `Hardpoint` nodes (a Marker3D, facing -Z) in the ship's scene, each with
the largest `Size` of weapon it takes and the kinds it `Accepts` (fixed weapons, turrets, or both). What they come
with from the factory is the hull's `ShipSpec.Fitting` (hardpoint name to a `LaserSpec` or `TurretSpec`); a pilot's
record changes it (`ShipRecord.Fittings`), and `PilotShip` mounts what the record says. A laser shows its model
(`LaserSpec.Scene`: a scene facing -Z with a Marker3D "Muzzle") and is one more emitter of the ship's `LaserDevice`:
the lasers fire in turn, each ready again `FireInterval` after its pulse, so three fire half as often again as two
(and heat and drain as much more). A turret mounted on a hardpoint is the ship's `TurretDevice`; a ship has one.

A hull's outside and its hardpoints are one scene, used by the ship flown here and by the ship other players see
(`RemoteShip`, looks only), so a hardpoint placed there looks right to both. In a session the owner of a ship sends
what is on its hardpoints whenever it changes (`ShipBody.Fitted`, hardpoint=model path pairs: `Session.SetFitting`,
reliable, kept by the host for whoever joins later), and other machines mount it on their copy (`RemoteShip.Fit`;
only pieces that ships are fitted with are taken); until then a copy shows its hull's factory fitting. A turret
points on every copy where its owner's points: the snapshot carries its azimuth and elevation (17 bits, only for a
ship that has one).
The fighter's is `scenes/ships/fighter_03_exterior.tscn` (in `player_ship.tscn` as Exterior: its Model is hidden from
the seat, its weapons are not; in `remote_fighter.tscn`). It has five T1 hardpoints: NoseLeft and NoseRight (fixed),
Spine (fixed or turret), and WingLeft and WingRight under the wings (missiles). It comes with a laser on each side of
the nose (LSR-1, Synty's SM_Veh_Part_Misc_09), the gatling turret on the spine and a missile pylon under each wing; a
laser on the spine instead makes three. To place a hardpoint by eye, set its `Preview` to a model: the editor shows it
there (never saved, never mounted in the game; a pylon shows a missile on each rail). `tests/hardpoint_test`.

Missiles hang on pylons (`PylonSpec`, assets/weapons/pylons: PYL-1 has four rails, markers Rail1-Rail4 in
scenes/weapons/pylons/pylon_t1.tscn; its mesh comes from tools/pylon/build_pylon.py, which paints it from cells of the
Synty atlas). A ship carries as many missiles as its pylons have rails, of any models; a new
ship comes with `ShipSpec.MissileRack` of each of `ShipSpec.FactoryMissiles` (as many as the rails take). Radar
missiles load from the first rail on and heat seekers from the last one back, the rails taken across the pylons in
turn (`MissileRails`), so each launch takes one off the end of its run; the missile shows on its rail
(`MissileSpec.Look`, scenes/weapons/missiles) until it leaves from there. A ship with no pylons fires from its
`Launcher` node. Another machine's copy of a ship shows the same: the fitting message carries the missiles left on the
rails after the hardpoints (`LauncherDevice.Loads`). A pylon whose missiles the other rails can't take can't come off.
The hull's spec names this scene (`ShipSpec.Exterior`): the fitters read its hardpoints from it, and the fitting
screen shows it (refitting at a station: docs/universe.md, `tests/arms_test`).

## Ships to walk in

A ship big enough has an inside: rooms and corridors to walk, and a hangar where smaller ships dock. The first is the
transport, `scenes/ships/transport_01.tscn` (Synty's Transport_01, 49 x 137 x 45 m, 2,400 t). To try it, run
`scenes/debug/big_ship_trial.tscn` (F6): the game with your fighter docked in its hangar. Leave the seat (Backspace), walk to the
lift (E), go to the bridge at the bow and sit at the controls. It is in no sector of the game yet: nobody sells it.

**The interior** is a scene of its own (`ShipSpec.Interior`, a path: `scenes/interiors/transport_01_interior.tscn`),
read when the player on this machine goes in and shown by the ship's `ShipInterior` node. It is a world apart that stays
still whatever the ship does, in the ship's frame (its origin is the ship's, -Z the bow), so walking in it is walking on
the ground. The sector is seen through its windows by a camera on the ship that goes where the player's eye goes, and
isn't drawn at all while no `SpaceWindow` is in view. Only the bridge needs windows.

- *Pieces:* `scenes/interiors/kit`, in folders by what they are for (corridor, bridge, quarters, engineering, medical...),
  made out of both Synty packs by `tools/interiors/make_kit.py` from the list in `kit.json`. Cells are 5 m. Put them side
  by side in the editor; materials are in `assets/materials/interior`.
- *Rooms:* each is a `Compartment` with an `Id`, a `Kind` and a `Box` (its frame): it says which room a point is in.
- *Doors* (`AutoDoor`) open for whoever is near. A `Passage` (the lift) joins the interior and the hangar: one end in each,
  with the same `Id`.
- *The helm* is a `ShipSeat` with its `Pilot`. Getting up leaves the ship flying as it was. Only on the machine that owns
  the ship can anyone sit at it.
- *The bridge's desk* is `scenes/interiors/bridge_helm.tscn`: the captain's seat and the first officer's, five monitors
  and `scenes/panels/bridge/bridge_desk.tscn`, the model's own knobs, keys and lever as controls. The captain has the
  radar (SCOPE) and the computer, the first officer the threats (THREAT) and the radio (COMMS), and both the ship's
  state (STATUS) between them. The monitors sit in housings that grow out of the desk, made by
  `tools/bridge/build_housings.py`: to move a monitor, change its place in the scene and in the script, and run it.
- *The first officer* (`first_officer`, a post) works the panels, not the ship: decoys, jammer, radio, power. A player at
  that seat has the keys for them; one of the crew there minds the defences by themselves (`DefenceOfficer`, by the same
  rules as an AI pilot's: `ThreatWatch`). With nobody there the captain has it all.
- `tools/interiors/make_transport.py` wrote the transport's rooms the first time; the scene is now edited by hand, and the
  script doesn't write over it without `--force`.

**The hangar** (`scenes/ships/transport_01_hangar.tscn`) works as a station's: `HangarDock`s with a `LandingPad` each,
and the ship's own `StationRadio` (`Traffic`), all in the ship's frame. The differences come from its being on a ship:

- *An operator is needed.* The post is a `DutyPost` (`docking_operator`, one of the hull's `Posts`): with nobody at it, no crew and
  no player, the radio answers that there is no operator and nothing opens. A player who stands at the desk works it.
- *Pads move.* Speeds for the clamps are relative to the pad. They let a ship go only with the doors open and the big ship
  flying steady (`LandingPad.SteadyWithin`): let go under thrust, the ship would meet the hangar's wall.
- *The hull covers what is inside:* radars and heat seekers don't see it, and blasts and rounds meet the hull first.
- *Doors* are `LeafDoor`s: the containers' lower halves, which swing out and up. The hull's hitboxes follow them
  (`ShipBody.Reshape`), so an open hangar is open to rounds and ships too.
- `tools/big_ship/build_transport.py` (Blender) cuts the hangar and its doors out of Synty's model and checks that no
  container goes into the hangar, shut or opening.

**Its people.** Who is aboard, at which post and in which room is the crews' business (see "Crews" in
[universe.md](universe.md)); the ship's `ShipCrew` node joins that to what is seen. The host puts the players aboard on
the ship's list, each machine asks for the post its own player is at (the helm, the desk), and the crew at a post are
shown at it everywhere. `ShipCrew.Enlist(post)` brings somebody new for a post: there is no way to hire in the game yet.

**Travel and loss.** Through a gate or in cruise the ships on the pads and whoever is inside go with it
(`SectorHost.Vessel`, `Jump`). When its hull gives way the lamps go red and everyone aboard is told how long it
will hold: at a hatch of the pods' room (`PodHatch`) a player gets into an escape pod and flies it out. When it breaks up it takes
the ships in its hangar and whoever is still aboard with it, and the player wakes in the ship the insurer gives them.

**In a session** the big ship belongs to whoever flies it and the host decides its hangar's clearances, as for stations.
A player at a post whose people work the panels (`CrewPost.AtPanels`) presses the ship's own buttons from their machine
(`Session.Work`), and the owner's machine sends what its screens show to those inside (`ScreenRelay`). The computer's
own monitor is not sent: it is dark on other machines.
See GDD 10.1, "Aboard a big ship".

**Another one:** a hull (`assets/ship/hulls`) with `Interior`, with its `Posts`, a ship's scene with a `ShipInterior` and a `ShipCrew` node, an exterior
with its hitboxes, and, if it has a hangar, docks and pads below the ship and a `StationRadio` at its root. Then add it
to `Spawnables` in `scenes/main.tscn`, so other machines can show it.

### A ship's scene

At the root of `player_ship.tscn` (and `ai_fighter.tscn`) are the ship itself: its `NetBody`, `Hitboxes`, `Exterior`
(or `Model`), `Hull`, `Signature`, the `Cockpit` (the pilot's eye is its `Eye`), `Pilot` and `Seat`. Its equipment is
in folders: `Systems` (the computer, the display card, power, heat, shield, cargo hold, engine, cruise generator),
`Sensors` (radar, RWR, radio, jammer), `Weapons` (laser, missile launcher, dispenser, interdictor) and `Effects`
(dust, wake, shield bubble, plumes). The folders are plain Node3Ds at the origin: a device keeps its position in the
ship's frame, and a device finds its ship and the ship's other parts wherever they sit (`ShipBody.Of`,
`ShipBody.Part`). Where some devices sit matters: missiles leave from the `Launcher` along its -Z, chaff and flares
from the `Dispenser`, and the radar, jammer and radio send from where they are.

Tiers should differ by what the hardware physically does, not by a resistance or hit-chance figure. Still to come out into data: the constants in the missiles' firmware (boost, navigation gain, assumed closing speed), and a physical quantity for telling a flare from a ship.
