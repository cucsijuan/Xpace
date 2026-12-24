# Xpace: master design document

Version 0.3, 22 October 2026. A living document: sections marked **[open]** are still to be decided.

Codename: **Xpace**. The final name of the game and of the galaxy is pending (section 13).

---

## 1. The idea in one sentence

A space sandbox of trade, combat and factions, in the vein of X4, Elite Dangerous, Avorion and No Man's Sky, where **every ship's brain is a real 8086 computer**. Navigation, targeting, radar, radios, missiles and turrets all run on software on that CPU. Players can use the factory software, buy better programs, or write their own.

## 2. Pillars

1. **The computer is the ship.** Every digital system goes through an emulated CPU. It is not a decorative layer: better targeting software means more hits.
2. **Programming is optional, never required.** Every system ships with factory software that works well. Programming is a way to beat it, not a requirement to play.
3. **Combat with believable sensors.** Radar, infrared signatures, radar warning receivers (RWR), countermeasures and guided missiles as in a modern fighter jet, plus the science-fiction classics: lasers, railguns and shields.
4. **A universe with owners.** Corporations, factions and politics that exist without the player, with an economy that produces, transports and consumes.
5. **Be whatever you want.** Trader, miner, shipbuilder, software designer, politician or pirate.

## 3. Presentation and the player

### 3.1 Camera and cockpit (decided)

- **Always first person, from the cockpit.** There is no external flight camera.
- **The computer's screens are in the cockpit.** The multifunction displays (MFDs) show what the ship's CPU draws: CGA text, VGA graphics, the radar, the editor. What runs on the 8086 is physically in front of the pilot, which reinforces pillar 1.
- **Small ships (fighters):** the player only has the cockpit.
- **Large ships:** the player gets up from the seat and walks around the ship: corridors, rooms and a hangar for small ships. The bridge has a real view outside. The first is a transport; crews, what each room does and how to buy one are still to come.

### 3.2 The player has a body

- There is a physical character, even if at first it is almost always seated in the cockpit.
- The character is an entity separate from the ship, which "sits" in it. Large ships and station hangars can be walked; station interiors come later.

### 3.3 Art

- The **Synty POLYGON Sci-Fi Space** kit is used. It has ships and cockpits made for first person, without interiors, which is enough for now.
- Synty's low-poly style sets the art direction. Our own assets (screens, HUD, new stations) must follow it.
- Interiors of large ships are built from the corridor and room pieces of that kit and of POLYGON Sci-Fi Horror, sorted by function (`scenes/interiors/kit`).

### 3.4 Death and insurance (decided)

- **No permadeath.**
- When destroyed, the player respawns at a station and gets the ship back by paying the **insurance**, a percentage of its value, as in Elite Dangerous.
- If the player cannot afford it, they get a basic ship. **[open]** Is the cargo lost? And the installed software, or is it kept in the player's account?

## 4. Universe and travel

### 4.1 Structure

- **Sector = a solar system.** Each sector has a star, planets, asteroid belts, stations, jump gates and anomalies.
- **Sector map:** a graph of hundreds of sectors, hand-made in the populated core and procedurally generated toward the frontier.
- **Scale:** inside a system, "playable", compressed distances (as in X4), not real ones (as in Elite), so a trip between planets takes minutes, not hours.
- **Planets:** no landing for now (decided). They are scenery and navigation references. What players visit are space stations and similar structures: shipyards, mining outposts, pirate bases, ruins. Planetary landing is for the future.

### 4.2 Travel between sectors: jumps (decided)

There are two ways to jump, and they coexist:

| Way | How it works | Why it exists |
|---|---|---|
| **Jump gates** | Fixed structures linking neighbouring sectors. Instant and safe, but owned: they charge tolls, ask for clearance and can be closed. | They create trade routes, choke points and politics. Controlling a gate is power. |
| **Jump drive** | Fitted to the ship. It needs fuel and a spool-up time that grows with mass. The coordinates are **computed by the navigation computer**. | Freedom, exploration and escape. Used by smugglers and pirates. |

Jump computation is a good example of the CPU as a mechanic: a better navigation program, or a faster CPU, computes the jump sooner or with less error. A badly computed jump leaves you far from the destination, or somewhere dangerous.

### 4.2.1 Sectors and gates in the game (M5 plan)

- **A sector is a scene** (`scenes/sectors/`) with its star, stations, gates and rocks, and a `Sector` resource (id, name, scene, its gates and where they lead). The sector map is the graph of those resources, edited like any other data.
- **Each sector is its own world** (a `World3D` with its own physics space). The game's shell (menus, session, universe) loads sectors under it. Nothing in a sector sees another sector: radars, heat, radios, solids and rounds look only at the world they are in.
- **The session's host keeps every sector that has a player in it running**, so players of one session go where they like; a guest runs only the sector it is in. Snapshots and events say which sector they belong to. A sector nobody is in is not simulated, only brought up to date when it is next loaded (as markets are now). A sector the host runs only for its guests is the data and the logic, with nothing to show: no rendering, and its meshes, particles, lights and sounds left out (the level-of-detail rule); collisions come from the solids' own shapes, never from what is drawn. When the host's own player goes there, the visible part is added.
- **As built, measured (2026-11-02).** A background sector has no measurable cost in GPU or frame time (it was never drawn) and, once settled, none in physics. Its meshes, lights and particles stay nodes for the scripts that use them, and only give the renderer nothing to keep (`SectorVisuals`); no explosions go off in it. That does not lower memory: a sector still adds about 22 MB of RAM and 54 MB of video memory, its resources being loaded either way. Loading one is a hitch of about 170 ms for the host (52 ms reading, the rest instancing). To lower these, sectors would have to be split into a logic scene and a visual scene: not worth it yet.
- **Gates first, the jump drive later.** A gate is a structure with an owner, a radio and laws, like a station: the pilot asks for clearance, pays the toll and flies through the ring; the ship comes out of the destination's gate with the same velocity. The passage is a few seconds of tunnel that hide the loading of the other sector; the ship, its computer and its programs run on through it.
- **The ship moves between worlds whole**: it is moved from one sector to the other without being rebuilt, so its computer, engine controller, missiles in the rails and hull carry on as they were.
- **Gates (decided 2026-10-29).** The model is Synty's warp gate (outer frame, inner ring, glow). The gate's radio clears a ship that asks (as a station's clears it to a hangar) and takes the toll then: a fixed sum in the gate's laws, from the pilot's credits; with too little, or notorious there, it refuses. Going through without clearance still jumps (the ring does not know who passes), but it is a crime with the gate's owner, judged by its security as a station judges its zone: a fine first, more for doing it again. In the tunnel the ship is in transit: no physics and no controls, its computer running on; it comes out of the destination gate with the velocity it went in with, turned into the exit gate's frame.

### 4.3.1 Cruise (decided 2026-10-29)

The generator can thin the veil: the drag falls and the top speed rises, so a ship crosses a sector in minutes. The medium is denser near large masses (the star, planets, stations), so a cruising ship slows by itself as it nears one: that is the drop-out, physics and not a rule. Interdiction is a device that thickens the medium round another ship. A stronger generator thins the veil further and sooner: the hardware makes the difference.

**As built.** The medium's density at a point is 1 plus (Reach / distance)² for each mass (`MediumMass`). In cruise the veil's drag is the normal one times density / thinning, never above normal, so the top speed falls in proportion to the distance as a mass nears, and where the density reaches the generator's thinning there is nothing left to thin: it drops out, and will not start there. The generator charges for a few seconds, then pushes the ship itself while the main engine rests; it draws on the engines capacitor. Coming back, it lets the drag rise only as fast as its brake limit allows. The rating plate reads the tops as they are, so FLIGHT flies a cruising ship with no change to how it works. The G-1 (thinning 33) reaches about 2.2 km/s in the first sector and 4 km/s in empty space, crossing 113 km in 69 s and dropping out about 4 km from a gate, 8 km from a station. Sensors and snapshots read up to ±4,096 m/s: a stronger generator will need those words widened. The interdictor needs a radar lock and thickens the medium round the target by (Reach / distance)²; a G-1 gives up about 7-8 km from one, and in a session the target's owner is told through the host. A cruising ship stirs the medium: the wake adds to its radar echo (300 m² with a G-1, so it locks from about 18 km instead of 6) and shows as a long ribbon behind it that keeps a width on the screen far away; both travel in snapshots. From inside, the specks of the medium stretch into coloured streaks, the veil glows round the edges of the view, and the generator whines as it charges and hums in cruise, and the cockpit shakes a little, as much as the player sets. A course is set on COMMS and shown on the head-up display; stations and gates are heard across a sector, but a ship's radio only reaches 20 km.

### 4.3 Travel inside a system: real time

- **Normal flight:** Newtonian, six degrees of freedom, for combat and manoeuvring.
- **Cruise:** a high-speed mode to cross the system. It drops out near large masses and can be interdicted. Wanted in M5 already (decided 2026-10-29), with sectors large enough to need it.
- X4-style space highways are ruled out; gates and cruise cover that role.

## 5. The onboard computer

### 5.1 Hardware

- **CPU:** pc86's vm86 core, a faithful 8086 with 1 MB of memory, I/O ports and interrupts. It runs at a reference 4.77 MHz, about 400,000 instructions a second. Better computers are later chips of the same family, as real ones were: the first is an 80186 at 10 MHz, four times as fast, and every program for the 8086 runs on it.
- **Expansion bus ("Xbus"):** every ship module is a device with its own port range: slot *n* uses ports `100h + n·16`. Since M1 there are three devices:
  - the pilot's controls, at `100h`;
  - the inertial unit, at `110h`, which raises IRQ 5 with every sample, 60 times a second;
  - the thruster controller, at `120h`, with a watchdog: if the software stops writing for 100 ms, it falls back to direct mode.

  The registers are documented in `software/flight/flight.asm`. The factory flight software (FLIGHT.COM, started from AUTOEXEC.BAT) uses 5% of the 4.77 MHz CPU.

  M2 added three more devices:
  - the radar, at `130h`: a ±60° cone out to 8 km, with the contact table and the track written to memory at D000:1000;
  - the gimballed turret, at `140h`: 90°/s servos and a 1,200 m/s kinetic cannon;
  - the display card, at `150h`: the cockpit's screens, listed in a table in memory (name, mode, size, where its memory is); programs find theirs by name and pick text (CGA-style cells) or graphics (2 bits a pixel, with phosphor persistence). Each screen is a `DisplayScreen` resource, so a cockpit can have any set of them.

  FLIGHT and FIRECTL stay **resident** and do their work inside the interrupt, so the central console stays free. FIRECTL computes the lead with CORDIC (angles and distances with no square root), turns its filter with the gyros so the ship's own rotation is not taken for target motion, and uses 33% of the CPU: fire control costs six times what flight control does. The CPU-time-as-a-resource mechanic is already working.

  **Realistic accuracy.** The radar measures positions only, with noise that comes from its signal-to-noise ratio (SNR):
  - the echo falls with the fourth power of the range and grows with the target's radar cross-section;
  - jammers raise the noise: they fall only with the square of their distance and count in full inside the beam, hence the *burn-through* range.

  FIRECTL estimates the velocity with an alpha-beta filter. On top of that come servo inertia, cannon dispersion (0.8 mrad, growing with barrel heat), drones that jink at 2 g once locked or hit, and hitboxes that are the ship's real shape. Against a manoeuvring target the cannon hits about 33% at 500 m, 10% at 1 km and almost nothing from 2 km; against a target flying straight, 46% at 2 km. An evading fighter has to be fought inside 1 km.

  A better radar (more power, a narrower beam), a better turret or better software (other filter gains, estimating acceleration, compensating the ship's own rotation, rejecting the jumps of a deception jammer) improves those numbers: that is where the equipment and software markets come in.
- **Hardware discovery:** register 0 of each slot gives the device type, the manufacturer and the version, as the HWQ instruction did in 0x10c. Software walks the bus to find out what is installed.
- **Interrupts:** devices report without the CPU having to ask: a new radar contact, an incoming missile, a radio message, damage.
- **Hardware upgrades:**
  - faster CPUs (8 MHz, 10 MHz, "Turbo");
  - more memory;
  - a **maths coprocessor** (the 8087, as a separate module), which makes floating point cheap;
  - **dedicated controllers**: extra CPUs, for example one per turret, to unload the main one.

**CPU time is a resource, like energy or heat.** An 8086 executes about 6,600 instructions per frame at 60 Hz. Keeping three turrets with lead computation, plus radar, plus navigation, does not fit in one cheap CPU. That forces a choice between buying hardware and optimising software.

### 5.2 Software

- **Operating system:** COS, CucsiCorp's DOS, which already exists in sw86. The ship boots from its "diskette" (in the game, a cartridge or a ROM).
- **In-game languages:** CBasic for beginners, C (Small-C: `.COM` and `.EXE` programs, several source files, libraries, `#asm` for the hot loops) for larger programs, and ASM for those who need speed. All three already exist, along with the EDIT editor.
- **Factory software:** each manufacturer sells its programs: flight control, targeting, electronic warfare, navigation and automated trading.
- **Software is a product:** it has versions, licences, bugs and patches. There is pirated software and a market of player-made programs (at first, inside the game itself).

### 5.3 Examples of what the CPU does

| System | What the software does |
|---|---|
| **Flight control (flight assist)** | Turns the stick into thruster firings, damps rotation and holds speed. It can be replaced or switched off. |
| **Gimballed turrets** | Read the target the radar has locked, compute the intercept point with lead and drive the servos. |
| **Radar-guided missiles** | The missile has its own microcontroller. It can receive updates from the mother ship's radar over a datalink (semi-active guidance) or switch on its own radar at the end (active, "fire and forget"). |
| **Infrared missiles** | The seeker gives an angle to the heat source and the software applies proportional navigation. Flares and the ship's heat signature come into it. |
| **Radar** | Search and track modes, and track-while-scan (TWS). Locks targets and ranks threats. |
| **Electronic warfare** | Jamming, decoys and analysis of the radar warning receiver (RWR). |
| **Communications** | Radio and modem to talk to stations, fleets and other ships. For trading, coordinating, and also **hacking**. |
| **Automation** | Trade and mining routes, and orders to ships of your own fleet. |

## 6. Combat

### 6.1 Sensors and signatures

- Every ship has a **radar signature** (from its size and hull) and an **infrared signature** (from the heat of its engines and weapons).
- **Stealth:** shutting systems down, cooling the ship and flying with the radar off (passive mode).
- **Radar warning receiver (RWR):** warns you when you are being searched, tracked, or fired at.

### 6.2 Weapons

| Type | Role |
|---|---|
| IR missiles | Short range, "fire and forget". Decoyed by flares. |
| Radar missiles | Medium and long range. Decoyed by chaff and jamming. |
| Lasers | Instant hit. They use a lot of energy and generate heat. |
| Railguns | A very fast, hard-hitting round. They need lead (the CPU) and charging. |
| Ballistic cannons | Cheap, use ammunition, good against hulls. |
| Torpedoes | Against capital ships. Slow and interceptable. |

### 6.3 Defences

Shields, armour, point defence systems and countermeasures: flares, chaff, jamming and decoys.

**Jammers** (built: `JammerDevice`, bus slot 14; models are `JammerSpec` resources, so tiers are data):
- *Noise* raises a radar's noise floor. It falls with the square of the distance, the echo with the fourth power, so close in the radar burns through. The antenna sends all round, or puts several times more into a beam aimed at one radar (RWR.COM aims it at whatever locks the ship), and then it does nothing to radars outside that beam.
- *Deception* (better models): a repeater copies the pulses of a radar tracking the ship and sends them back stronger than the skin echo, first on top of it, then later and later, its Doppler with it (range and velocity gate pull-off); the tracker follows the strongest echo in its gate, so the lock and any missile on that radar's datalink walk off with the copy, and when it stops the gate is left on nothing. It only works while the copy is stronger than the skin echo, and only as fast as the victim's tracker can follow: a radar with a finer velocity resolution or a faster gate resists it, and so does more radar power.
- The cost is physical: power from the systems capacitor (against the shields), all of it heat, and a beacon: warning receivers hear a jammer far beyond the range at which it hides the ship, and its noise shows on a radar's scope as a strobe at its bearing. A drone's simple radar has no tracker to deceive; noise still blinds it.

### 6.4 Energy and heat

- The reactor generates energy, which is shared between weapons, shields, engines and systems, managed live in the style of Elite's "pips".
- Firing, accelerating and jumping generate **heat**. Heat raises the infrared signature and, past a limit, damages modules.
- Switching systems on and off is part of the tactics, and can also be done from software.

### 6.5 The drive: generator, veil and engines

*Built (main engine only for now; the manoeuvring thrusters feel the veil but have no controller yet): the veil in `ShipMotion` (`ShipSpec.VeilDrag`), `EngineDevice` on bus slot 15 with `EngineSpec` models and the controller's firmware in `software/engine/engine.asm`. The boost is the cooling's: the pumps and radiators driven harder, so the engine keeps up more thrust before the cut-out, for more power and a brighter glow. The controller knows nothing of the hull: an engine fitted to a ship gives, at its rating, what that hull takes; the trim (set on the bench) raises it up to what the engine physically gives, which nobody publishes, and past the hull's rating the structure breaks: that is how whoever hacked it finds out they went too far.*

Ships and missiles fly by different technologies.

- **Missiles are rockets.** They carry propellant, which in this world is cheap: a missile has a delta-v budget, and nothing else slows it. That is why a missile can catch a ship whose engines are stronger than its motor.
- **Ships fly on their generator.** The generator makes the energy every system runs on, but most of it goes to the engines, which turn it into thrust. On paper these engines could accelerate without end. In practice two things stop them: the **veil** sets a top speed, and the **heat and stress** of turning energy into thrust set how hard and how long they can push.

**The veil (top speed).** Making the generator's energy raises a field round the ship, the veil, which holds on to the local medium: the thin plasma of the sector, at rest in the sector's frame (stations and beacons sit still in it, and speeds are measured against it). The engines throw their energy against the veil, in the direction they point, and that is the thrust. The veil also holds the ship back: a drag that grows with the square of the speed through the medium.

- The top speed is where full thrust and the veil's drag balance. It is physics, not software: no program can fly faster than the engine and the veil allow.
- At combat speeds the drag is small (a ship coasting with flight assist off still drifts much as in empty space), and strong near the top speed. It brakes the ship naturally, but far more slowly than the thrusters can: from 250 m/s the veil alone takes about 13 s to halve the speed, the reverse thrusters under 4 s.
- A stronger engine gives a higher top speed and more acceleration. The manoeuvring thrusters (RCS) work the same way, with smaller emitters.
- Starting values for the current fighter: main engine 50 m/s², veil drag 3.1e-4 per metre (a_drag = k v²), so a top speed of about 400 m/s at full rated thrust; less when heat holds the engine back (see below). Flight assist's 250 m/s stays the cruise it asks for.

**The engine's controller (how hard and how long).** Every engine has its own embedded controller: a microcontroller with its own firmware in ROM, like a missile's, built into the engine and not part of the ship's computer. The ship's software asks for thrust; the controller decides what the engine actually gives.

- **Stress:** it never gives more than the hull is rated to take (a peak acceleration in g).
- **Heat:** turning energy into thrust heats the engine's core; the cooling system carries the heat away to the radiators. Past the cut-out temperature the controller switches the engine off, and on again once it has cooled to the resume temperature: the engine pulses, and the thrust it can keep up is what the cooling can carry away. A burst above that (the boost button) is possible until the heat cuts it.
- The ship's computer reads the controller on the bus: the core temperature, the limits, and whether it is cutting. FLIGHT can show it and a pilot (or the AI) can manage it.

**Cooling and energy.** With the power distribution, energy given to the engines also drives the cooling harder: pumps and radiators carry more heat, so the engine cuts later and keeps up more thrust. The heat goes out of the ship all the same, and the radiators glowing brighter is a brighter infrared signature: speed against stealth. Heat seekers see a hard-driven ship from further away.

**Overclocking: the controller's flaws.** The controller is hardware, so the ship's software cannot just switch it off. But it was built to a price, and it has flaws a modified FLIGHT, or a program written from nothing, can use to get more out of an engine than it was made for. The cost is physical: the engine's real temperature climbs past what it can take, it wears (it gives less thrust), the structure takes damage, and in the end the engine fails and takes the ship with it. An overheated engine also glows: an overclocked ship is a bright target.

1. **It trusts the coolant reading.** The controller does not measure its core: it works out the core's temperature from the coolant loop's, which the cooling unit puts on the ship's bus (one bus, cheaper). That register can be written: the cooling unit has a calibration mode for the shipyard. A program that writes a lower temperature than the real one makes the engine cut later, or not at all.
2. **It samples.** The controller checks the temperature only so many times a second and judges the heat by the thrust it saw at those moments. A program that pushes hard between samples and eases off at them, timed to the interrupt, gets more mean thrust than the controller counts. It needs exact timing: the kind of thing an 8086 programmer can do.
3. **The bench mode (a backdoor).** For testing at the shipyard, with outside cooling, the engine has a bench mode with no thermal cut-out, entered by a sequence of writes to its service port. No manual mentions it. It is found by dumping the controller's firmware through its diagnostic port and reading the 8086 code. It is the most powerful hack and the most dangerous one: nothing stops the engine until it breaks.

Engines are products: a manufacturer can close a flaw in a newer firmware, so an old engine can be worth more to someone who knows what to do with it. Going past the hull's stress rating is never blocked by software either, but the structure takes damage the moment it happens.

## 7. Ship fittings

- **Slot sizes:** S, M, L and XL (capital ships).
- **Slot types:** weapons, utility, internal, and computer bus slots.
- **Constraints:** energy, heat, mass, bus slots and **CPU time**.
- **Factory hulls (decided):** every ship is a model from a manufacturer. There is no free block building as in Avorion.
- **Modular parts:** some hull parts can be swapped, such as wings, engine nacelles and cargo modules, if the Synty kit allows it. They change the looks and also the numbers (mass, signature, slots). **[open]** Which interchangeable parts the kit has still needs checking.

## 8. Economy, corporations and politics

### 8.1 Economy

- Stations produce from raw materials in production chains like X4's: ore → metal → components → modules → ships.
- The economy is simulated: prices from supply and demand, and trading ships that really exist and can be attacked.
- **Nothing comes from nowhere.** Every good, part and ship is made from materials someone mined and refined. A ship is not taken off a shelf: it is ordered at a shipyard, which builds it from what it has in stock, as in X4. The same goes for missiles, rounds, modules and anything else the game sells: each has a recipe and a place that makes it.
- **Built so far (M5):** station markets whose stock moves with universe time and whose prices move with stock; two stations with complementary markets; cargo racks in hull compartments, cargo with weight; a character inventory and a locker at each station. See docs/universe.md.
- **A ship is built of parts, each bought from its maker (built 2026-12-24).** The yard makes the hull and buys the rest: engine, thrusters, power plant, shield, cruise generator, sensors, computer, display card, weapons. Each brand has its own trade and its own station: Halvorsen-Kessler Propulsion, Ostrander Field Systems, Miltec, CucsiCorp, Tritone Microsystems. The strategic resource is **veilite**, old rock steeped in veil: field coils are wound on it, and it is found only at Stillwater, reached through a dear gate or through the pirates'. Next: a company that does well builds a bigger station in place of the one it has.
- **The universe goes on out of sight, and nothing in it is decided by dice.** Two levels of detail, one model:
  - *Abstract, always:* production by recipe from the inputs a station has, mining at the rate its hardware gives, ships travelling their routes in the time their hull's real acceleration and top speed take, trades made on arrival, fleets moving on their plans. These are deterministic flows kept in the universe's records (the host's), not in scenes, so they go on in sectors nobody has loaded.
  - *Physical, whenever ships fight:* when ships meet to fight with no player near, the host raises a bubble (a world of its own with nothing to show, as a sector run for a guest is) with those ships in it, and they fight with their real radars, weapons, missiles and countermeasures; the outcome (who is left, the damage, the cargo lost) goes back to the records and the bubble goes. Fights out of sight end as they would have in sight. (X4 resolves fights out of sight with a separate simplified calculation, which is why they can end differently from fights seen; we do not.)
  - When a player arrives, what was abstract becomes real ships where the records say they are, as they are (cargo, damage, ammunition).
  - To build in M6; M5 only keeps the way open: sectors and bubbles are worlds of their own, and the records are the truth that scenes show.
- **Players can steer the economy, with consequences.** Supplying, starving or blockading a chain changes what stations can make and what things cost downstream: cutting off a shipyard's metal stops its ships, flooding a market sinks its prices.

### 8.2 Organisations

- **It is a sandbox: everyone plays by the same rules.** An organisation (a company, corporation, guild or faction) and a pilot are the same kind of actor: they own things and have money. The AI gets no free money and no free ships.
- **Everything has an owner, and the owner gains or loses.** Stations, gates, ships and factories belong to someone: what a station sells goes to its owner, what it buys comes out of its owner's money, and a station with no money stops buying.
- **All of it is data.** Organisations and personalities are resources a designer adds and edits (`assets/organisations`, `assets/personalities`): nothing about any of them is in code.
- **Organisations come and go.** New ones can appear: a rich independent, a player, or one rising by itself where the economy leaves a gap (a condition, not dice). Anyone can own more than one station. Some factions are commercial corporations. Competition is left to arise naturally.
- **MilTec** makes weapons and owns the first station; **CucsiCorp** is the hardware and operating system giant. Many companies sell hulls, modules, CPUs and software, each with its own style and its manufacturer ID on the bus; they launch products, have scandals and ship patches.
- **Bankruptcy.** Any company can go under. The main corporations can't disappear (`Permanent`). Procedural companies that grew to a corporation's size can, and they can join or leave factions. A pilot can work for MilTec without being MilTec. A bankrupt station can be bought at a good price.
- **Personality.** Organisations defend themselves from any damage or competition, each in its own way: more aggressive, mediating or shady. Same rules, other numbers.
  - **As built.** A cargo ship under fire calls a mayday and its owner hears of it (`Reactions`). A ship lost keeps the owner off any way within `ShipModel.DangerMeters` of where it happened for `Personality.FearHours` x (1 - Aggression) hours. The more the owner needs what lies that way, the sooner it goes (`NeedOverFear`). The owner puts money on the attacker's head (`BountyShare`, `HitBountyShare`, of the ship's build fee, by Aggression, never more than it has), paid from its account to the pilot who destroys them; the market shows a pilot what is on their head. A cargo ship attacked with no escort leaves its line and runs for shelter (`CargoView.Run`), and goes back on it once clear. Bounties are on any actor, and hunters go for them (see People).
  - **Escorts.** An owner that lost a ship and has the stomach for it (`Personality.EscortAbove`) orders a fighter from a yard (`FleetLine.WhenThreatened`, `ShipModel.Escort`). It is its own ship, paid for and replaced like any other. It sets out with a ship from where it stands, at that ship's pace, and a ship with one goes where its owner would not send it alone. Where it can be seen it leaves its way when its ward is attacked, fights as any AI fighter, and goes back on a way from where it is when its enemies are gone (`CargoShips.Resume`). Anyone can run them: a security company would be the same pieces with a contract on top.
  - **Ships on a record are ships.** Seen or not, they meet what any ship meets: their wake shows on radar and their motor is warm; an interdictor's beam slows them, their crew tunes the generator against it, a moment behind (`ShipModel.CrewTuneSeconds`), so a beam that wanders faster gets through, their generator holds on and gives up as any other, and it starts again when the medium lets it; the time lost comes off their record. A fixed interdictor works on them with nobody looking. On their line, only what happens to them changes their pace; attacked, they leave it.
  - **One interdiction for all.** A ship's interdictor and a fixed one are the same model (`InterdictorSpec`); a generator works by the same rules (`GeneratorState`) for a pilot, a crew or a record, and its model and the crew's numbers are all that make it better or worse.
- **The player can damage them, and can be one of them.** Everything keeps a natural balance. The player can own ships flown by crews (X4 style), stations, a corporation or a faction, or join another; a pirate base, smuggling, or a corporation as a front for piracy are all fair.
- **Trade information is earned.** Commercial beacons must be visited and spoken to for the commercial information of that sector or those near it. Each actor knows what it learned, dated. Later a galaxy map shows it, brought up to date when you or one of your ships visits a beacon.
  - **As built.** An actor's news of a market is dated (`StationNews`). Owners see their own stations as they are; of the others they know what their ships saw there, what a beacon passed on the way told them, or nothing. A cargo ship decides on that news, right or wrong. News older than `ShipModel.NewsHours` is no use, and with nothing useful known it goes to look at the nearest maker, buying on arrival only if the good is still worth it at home. A pilot asks a beacon on COMMS (REQUEST DATA) and sees what they know at any market kiosk (Trade data). A beacon reports as many gates away as its `ReachJumps` says.
  - **Scouts (as built).** Small ships faster than a fighter (Synty's Stealth_03 and Stealth_04: `assets/ship/models/scout_s3.tres` and `scout_s4.tres`), two nose lasers, decoys, no missiles, whose only work is to look at markets and bring the news home. The S4 is the better and dearer one: a faster cruise generator that spools sooner (G-2S), less echo and heat, a fainter wake and a bigger tank. Owners learn what any of their ships saw only when it lands at one of their own stations; a person flying their own ship knows it at once. A scout goes to the trading partner its owner knows least freshly, on to others while what it carries will still be good when it gets home, then home. How many an owner runs comes from its own numbers: how long a round of its home's partners takes against how long news stays good, up to its fleet line's count and only with money to spare (docs/universe.md "What actors know").
- **Liveries (as built).** Every ship an owner runs wears its paint: an organisation's `Livery` is an ordinary paint material, and owners with none (people, companies born in play) wear one of a few free ones, picked by their id (`LiveryCatalog`).
- **Money.** A station's people pay for what they use up (money coming in); upkeep and ships take it out.

- **Going under (decided).** An owner with no money for a while (a time set by data) still has assets, and sells them to save itself, sensibly: never the only ship that can earn it money; ships that earn least first; its bases last. With its last base sold it has no domains, perhaps a ship or two and the money of the sale, and starts again from the bottom. (Later, perhaps, helped back artificially.)
- **Born from a pilot (decided).** A company starts with one person: a pilot who wanders the world doing jobs and has saved enough to buy a first base. A pirate overlord is the same thing with a pirate base, for doing bad things.
- **People (decided).** The world is not only company ships: a certain number of adventurers is kept going, free pirates and traders, adventurers and miners who roam from place to place doing whatever pays. Everyone who lives in it has a first name and a surname.
  - **As built.** Owners sell up as decided (`Solvency`, docs/universe.md "Going under"); a station nobody buys, even at its lowest price, is abandoned and stands idle until someone does.
  - **As built.** Traders, hunters and pirates live by `People`, set up in assets/people/population.tres. Hunters take what is on the boards, for anyone, and trade with nothing better; traders take delivery contracts they can fill on an ordinary run; pirates are worth a bounty too, and owners post them as wanted notices any hunter, pilot or person, may take. Not built yet: a person founding a company, pirates' overlords.
- **Crews (decided).** Everyone who works aboard a ship is a person with a name, a character, a memory and skills (piloting, combat, engineering, trading; more as they are needed), hired by whoever owns the ship: companies, free people and players by the same rules. Skill rolls no dice: it changes how finely and how soon they act, and grows by doing. What a ship needs aboard depends on its hull, from one pilot to many posts.
  - The software counts: a crew works the ship's computer as a player does, so good programs make up for a poor pilot.
  - A ship lost takes its crew with it, for good, unless it carries escape pods they can reach: pods are ships like any other, and a pod destroyed kills who is in it.
  - Employees are paid a wage; those who trade may also get a share (later).
  - **As built.** Skills, posts, who is aboard, and a pilot for every ship the companies own (docs/universe.md "Crews"). Wages for everyone, hiring at a station's personnel terminal, and a pilot's own cargo ships with an employee aboard, simple orders and the pilot's own software. The pilot runs them from their ship's computer or a station's, with FLEET: a list, a map and the news, by radio, heard at once within a sector and late from beyond a gate. Escape pods, for crews and players (docs/universe.md "Escape pods"). Not built yet: a share for those who trade, escorts of a player's own.
- **They remember you (decided).** In the style of Shadow of Mordor, people keep a memory of what they did with you. The important ones remember in more detail, but the lesser ones remember too, and may take revenge, or become a rival or an ally company, depending on what happened in their lives with you.

- **What a base needs (decided).** A base needs **workforce** (water, food, medicines), **energy** (for now every base makes its own, with a solar module; later a surplus can be exported or turned into other products, for bases that make none), and whatever its production uses, which depends on what it makes. Without workforce or energy it makes nothing; without a material only what needs it stops.
  - **Hydrogen (for now).** Alpha's output is set by hand; later a module makes it, taking workforce and energy, or just energy, and a base with more demand invests in another or upgrades the one it has.
  - **Modules (as built).** Every base is made of modules, each a piece on its hull, with its lines, energy, people, upkeep and materials (docs/universe.md "Modules"). Owners add them: a construction ship is hired, the materials pile up in a yard beside the base, and the module is built. Small bases have few places; a bigger one is built beside the old, which is sold. Companies grow by themselves where something is short, and buy each other. Players do the same from a terminal in the hangar.
  - **Modules (what was planned).** A base will have internal modules the owner adds: Energy, Smelting and so on, each needing so much workforce. The sum is the base's total workforce (perhaps a "product" the base itself makes), and total workforce x what one worker needs (so much water, food, medicines an hour) is what it consumes. Some modules modify that: a mechanised smelter might cut the workforce a line needs by 15%, trading workforce against output. What a basic unoptimised product costs is to be seen: the economy should adjust by itself and shift prices, so the base of it to look at is the raw material.

**Order of work (M6):** owners and money; cargo ships as records that travel out of sight; the real ship shown when a player is there; losses and replacements; beacons and what each actor knows; personality and reactions; companies born, bankrupt and sold, and crews on the player's ships.

### 8.3 Factions and politics

- There are governments, corporations, guilds and pirates, with relations, territory and wars.
- **Reputation** with each faction.
- **Starting point (decided): Elite Dangerous's politics.**
  - Factions have influence in each sector, which rises or falls with players' actions: missions, trade, bounties and combat.
  - Factions have states: boom, war, elections, crisis, and so on.
  - Control of stations and gates changes when influence does.
- **Possible expansions [open]**, to be decided once the base works:
  - controlling stations and gates directly;
  - setting taxes and tolls;
  - forming alliances;
  - founding a faction of your own.

### 8.4 Law and crime (decided)

- Each station keeps a record of what it holds against each pilot: its jurisdiction (factions' jurisdictions later).
- **Fines** (speeding, firing in the protected zone) are owed: the pilot docks, trades and pays as anyone.
- **A bounty** (damaging a ship that did nothing) makes the pilot wanted: docked, they are held on the pad until it is paid.
- **Destroying a ship that did nothing** brings a big bounty and **infamy**. While infamy is high the station refuses docking and its police attack the pilot on sight. Infamy wears off with the pilot's played time; money owed never goes away by itself.
- A station can only tell who flies a ship with its radio on (scanning later). Two ways out, one dearer than the other: slip in with the radio off and pay at face value, or pay a disreputable factor half as much again (only at the pirate base, Redhold, whose owner keeps the surcharge).
- A wanted pilot with no money surrenders: the cargo is seized, then the ship is impounded where it is (no loss, no storage fee), and the insurer gives a free basic courtesy ship (old monochrome green screens) to earn the money back.

## 9. Player roles

| Role | Main loop |
|---|---|
| Trader | Buy low, transport, sell. Scales up to automated fleets running your own software. |
| Miner | Prospect, extract, refine. |
| Builder | Build stations and factories. Fit out and customise factory ships (modular parts, modules and software) and sell them. |
| Programmer or software corporation | Write programs and sell or license them. |
| Mercenary or bounty hunter | Combat contracts. |
| Pirate | Interdict, rob and hack. Ends up as a pirate empire. |
| Politician | Influence, territory and a faction of your own. |


### 9.1 The first story: "Borrowed Signature" (decided 2026-11-16)

A story told by contracts (docs/universe.md "Contracts"), offered to each pilot only, with a guide at every step. It
puts the player to work and teaches the game as it goes, and pays enough for a first upgrade or to start saving for a
freighter.

1. **A first haul.** Miltec at Alpha hires the new pilot to collect chips at Quartz on its account (launch, COMMS, cruise,
   docking, the terminal). *Built.*
2. **The freighter that didn't arrive.** Quartz's freighter is missing near the interdictor buoy: find its last
   position (its distress beacon), and scoop Miltec's chips drifting round it in pods. *Built*: the opened pods carry
   Red Maw's seals, which the cargo scanner reads.
3. **The black box.** A diskette in the wreck: read in drive B: under COS, it shows the ship that stopped the freighter
   was sending the callsign of a Drydock freighter; the pilot reports that callsign at Alpha's terminal. *Built.*
4. **"That freighter never left."** Drydock swears its ship sat on its pad. Someone copies registry signatures. Through
   the gate (toll) with the hangar and pad Alpha's logbook shows for that callsign, read at its registry terminal: the
   pirate flying with it docks there every few hours. *Built.*
5. **The bounty.** Miltec puts a price on the pirate with the borrowed callsign; the board shows it to anyone, and a free
   bounty hunter may get there first (then the story goes on without the money). *Built.*
6. **The choice.** Hand what was learnt to security (pay, standing) or sell it to Vask Morrow at Redhold (money, the
   pirate's road): the black box goes to Miltec at Alpha or to Vask Morrow at Redhold, who pays twice as much; the
   other offer is withdrawn and Miltec remembers who sold it out. *Built.*

## 10. Technology

- **Engine:** Godot 4.7 (.NET, C#).
- **CPU:** pc86 built as a native library (CMake, on Windows and Linux) and called from C# with P/Invoke. Its C API (`vm86.h`, `pc.h`) was designed for this:
  - no threads and no clock of its own: the engine decides how many instructions run per frame;
  - the complete state saves and restores as a block of bytes, which serves for saved games.
- **Devices:** the ship's bus is a small C card (`native/xbus.c`) whose registers the C# devices read and write between machine steps.
- **Simulation level of detail** (essential):
  - **near the player:** CPUs really run, instruction by instruction;
  - **far away:** AI ships use an abstract model ("level 3 factory software hits X%"), with no emulation;
  - **missiles:** emulated only if the player fired them or they are heading for the player.
- **Real PC CPU budget:** measured in M0, the full pc86 board executes about 107 million instructions a second on one core (a 2026 office PC, MSVC Release build). That is about **260 machines at 4.77 MHz per core**, plenty for the player's ship, its turrets and nearby missiles. Each instance reserves 1 MB today; missiles would suit a vm86 variant with little memory, 64 KB or less.
- **Spatial scale:** a floating origin (`FloatingOrigin`) moves the world back whenever the ship is 1 km from the origin, so single-precision floats never lose the millimetres the cockpit needs; Godot's double-precision build stays an option for very large sectors.
- **Tools:** asm86 (and Small-C, built for the PC) for the factory software; COS, ASM, CBasic and Small-C inside the game for players.

### 10.1 Networking

Multiplayer is co-op and drop-in PvP invasions, not an MMO: a small session (a host and a few guests) over Epic Online Services P2P, Device ID login. The design follows Glenn Fiedler's *Gaffer on Games* articles, picking what fits a game where every ship's brain is an emulated 8086.

**Why not lockstep or full rollback.** Deterministic lockstep needs the same physics result on every machine, and neither Godot Physics nor Jolt gives that across machines, compilers and operating systems (the game runs on Linux and Windows). Client-side prediction with rollback would mean rewinding and re-running the ship's pc86 (memory, CPU and devices) for every correction. vm86 is deterministic and could do it, but it costs a machine snapshot per tick and buys nothing the authority scheme below doesn't already give.

**Authority.**
- **Your own ship belongs to you.** Its computer and its physics run only on your machine, with no prediction and no corrections: it always answers the stick at once, with no input lag. This is the authority scheme of Fiedler's *Networked Physics*, and what Elite Dangerous does.
- **Other players' ships** are never emulated elsewhere. Their owner sends their state (position, orientation, velocity, angular velocity, tick number) 20 to 30 times a second, unreliable.
- **Missiles belong to whoever fired them**, like a player's ship: the firing machine runs the missile's microcontroller, its datalink from its own radar and its fuse, against the ships as it shows them; the others see a puppet. This is also the level-of-detail rule: a missile is emulated on one machine only. What its warhead does is the host's to judge, as for rounds (below).
- **The host owns everything else:** the ships the game flies (AI fighters, capital ships, test drones alike), hits, damage and collisions between ships of different owners (it tells each owner the impulse to apply).
- **There are no friends or foes in the code.** Every ship, a player's or the game's, of any kind, is the same to the network: anything can shoot anything (only a round's own shooter is never tested against it). How sure we are a ship is friendly will only change how it is shown.

**Our own ship integrator.** The ships' motion is integrated by our code (`ShipMotion`), not by the physics engine: a ship in space is a rigid body under thrust and torque, with no gravity, drag or resting contacts, so the step is a few lines. That gives a fixed, known step, a pure function of (state, commands) that can be re-run if rollback is ever needed, and arithmetic made only of `+ - * /` and square roots, which is bit-identical on every x64 machine. The engine is kept for collision shapes and queries.

**What we take from Gaffer on Games.**

| Technique | Use |
|---|---|
| Fixed timestep and a shared tick | The simulation already runs at a fixed 60 Hz; the session adds a sector tick number every machine agrees on. |
| Snapshot interpolation | Remote ships are drawn about 100 ms in the past, interpolated with Hermite curves through position and velocity (nearly exact in space). |
| Extrapolation | Only to cover lost packets; with no drag it is very accurate. |
| State compression | Smallest-three quaternions, positions quantised relative to the sector, deltas against the last acknowledged snapshot, a priority accumulator when there are many entities. |
| Lag compensation | On the host, for hits (below). |
| Deterministic lockstep, prediction with rollback | Not used, see above. |

**Built so far** (`scripts/Net`, tested by `tests/net_test.tscn` over a simulated link): a 35-byte snapshot (36 while the ship's radar tracks something; with the hull's heat, for heat seekers), sent as a delta from the newest snapshot the receiver acknowledged (once a tick, 6 bytes per entity): position from where the base's velocity takes it, the rest only what changed. A ship flying steady takes 6 bytes, one manoeuvring about 14; the host decodes the guests' snapshots and sends each guest its own deltas. A delta whose base the receiver no longer has is dropped and the sender told to send whole, the sector tick, and remote ships interpolated with an adaptive playout delay. Following an owner flying hard 5 g manoeuvres, the remote ship is off by 0.1 cm on average on a 100 ms line with 5% loss (shown 200 ms late), and 0.2 cm on bad wifi (150 ms, 20% loss, 266 ms late).

Rounds too (`tests/lag_test.tscn`): a 34-byte fire event (shooter, sequence, tick, origin, velocity, damage and how late the shooter showed each ship), a hit event, swept hit boxes tested in plain code (the ship's motion across the step counts) and the host's `LagCompensator`. Against a ship crossing at 200 m/s, the host confirms every hit the shooter saw and adds none, even with fire events 400 ms late; without compensation it confirms none (the target is 33 m further on by then). The shooter flies its own rounds from the event it sent, quantised the same way, so both sides fly the same round. The rewind is capped at 0.5 s: a shooter seeing its target later than that has to lead it more.

The session (`Session`, joined to the game by `SessionNode`) is star-shaped round the host, peer 0: each machine's own ship sends snapshots, the host relays them to the other guests, judges every round and sends the verdicts to everyone; the owner of the ship hit takes the damage. A ship takes part by carrying a `NetBody` node, whatever kind of ship it is: owned by its pilot's machine (the player's ship) or by the host (ships the game flies), numbered by its path in the scene the same way on every machine; on the other machines it is a puppet (its own logic off, following the owner's snapshots, hidden while the snapshots say it is destroyed). With a session running, `Projectiles` fires through it, and rounds only fly for show until the host's hit event removes them. Tested with three machines in plain code (`tests/session_test.tscn`) and with the real scene as host and as guest (`tests/session_scene_test.tscn`). The transport is an interface (`INetTransport`).

Guests keep their sector tick on the host's: they ping it twice a second and move their clock when the fastest of the last five answers says it is two ticks or more off (at once on the first; until then a guest sends and takes no snapshots). A ship heard of over the network and silent for 3 s is gone: its player left. Radars see other players' ships like any ship; what a destroyed ship's puppet hides is not seen by radars or seekers either.

Players on foot (`Session.Walk`, shown by `RemoteWalker`): a player on foot is sent with the snapshots, every `SnapshotInterval` ticks and unreliably. The state says the station they walk (its callsign), where their feet are, which way they face, their velocity and whether they are grounded, all in the station's frame, so the floating origin does not matter. Guests send theirs to the host, and the host relays them to the other guests, as it does the snapshots. When a player boards their ship they stop being on foot: that is one reliable message. A state older than the newest one heard from that player is dropped, since unreliable packets come in any order. A player silent for 3 s is gone. Each machine shows the others' players in the station of the same callsign, with their ship's radio callsign over their heads. Between two states a body goes on for 0.25 s at most and eases toward where it should be, and its animations follow its speed over the floor. Tested in `tests/session_walker_test.tscn`.

Aboard a big ship (`tests/session_big_ship_test.tscn` and `session_big_ship_guest_test.tscn`): every machine shows the others' ships about 100 ms late, and at 100 m/s that is 10 m, so by its snapshots alone a fighter docked in a flying hangar would hang behind it. A ship within 40 m of a big one, or on its pads, is also sent in the big ship's frame (`BesideState`, with the snapshots), and shown there: 0.1 mm from its place on the pad at 100 m/s. People inside are sent in the interior's frame, and shown to whoever is in there. When the big ship changes sector its owner says so with its first snapshot there, and the machines with a player or a ship aboard go with it, their pilots seeing the same tunnel. The session knows the sector each player is in apart from their ship's, which may have stayed elsewhere. If the big ship's owner leaves, whoever was aboard goes on without it, in their own ships.

For playing now, on a LAN or with an open port, `EnetTransport` carries the session over UDP through ENet (snapshots unsequenced, events reliable; the host numbers the guests and turns away other versions of the game). `NetLauncher` in the main scene starts it from the command line: `-- --host [port]` on one machine, `-- --join address[:port]` on the others (port 24680 by default). A guest's ship starts 40 m to the side per player number. Tested over real sockets on the loopback with a host and two guests (`tests/udp_test.tscn`). 

Over the internet, Epic Online Services (through the shared [godot-eos](https://github.com/cucsijuan/godot-eos) library) carries it with no ports to open: players sign in with the computer's device account; the host makes a lobby in a bucket named after the network version, so only games that speak the same packets find each other; guests search it and join; the session goes over EOS peer-to-peer connections (direct when the networks allow it, through Epic's relays when not), channels 0 unreliable, 1 reliable, 2 the transport's own word. `StarTransport` numbers guests like `EnetTransport` does, but only the ones the host admits, the lobby's members: anyone else gets no connection and no answer, a guest says hello again every second until the host knows it is a member, and a member who leaves the lobby leaves the session; a peer silent for 10 s is gone whatever the link says (a crashed game sends no goodbye), and a guest's number is not given again for 5 s, so the sessions have forgotten its ship. A guest only takes packets from the lobby's owner. No host migration: when the host goes, the lobby closes and the session ends. For now there is one way in: Multiplayer in the main menu (or `-- --online`) joins the first game with room whose host answers within 12 s (a lobby can outlive a crashed host for a while), and with none hosts one. A new lobby takes a few seconds to show in searches, so it searches three times about two seconds apart before hosting; a new host searches once more five seconds later, and of two games made at the same moment the one with the smaller lobby id stays: the other's host leaves its own and joins it. The EOS platform lives for the whole run of the game (the SDK cannot start again in a process once shut down): leaving a game only leaves its lobby and connections. Tested on links in memory (`tests/star_test.tscn`), and by hand with two games on one computer.

Missiles, blasts and countermeasures (`tests/net_missile_test.tscn`, from both sides):
- **Ids** are 16 bits: the owning peer in the top 4, then 0 for the player's ship, 1 to 255 for the host's scene ships, and from 256 things a machine makes while it plays.
- **Ships the host brings in while playing** (a `ShipSpawner`: AI fighters patrolling round where they appear) join as missiles do: their `NetBody` is marked `Spawned`, so they are not among the scene's numbered ships; the guests make a puppet from the spawnables, late joiners hear of them, and a wreck taken away ends on every machine. On a guest a spawner does nothing, and what it brought in before the session started goes.
- **A missile** carries a `NetBody` owned by its maker. When it is fired the session tells everyone (its id and its scene, from the `SessionNode`'s list of spawnables) and everyone makes a puppet of it; a guest joining later hears of what is already flying. The snapshots carry the motor's push (4 bits), so a puppet missile shows its plume and missile warners see it burn. When it goes, its end is sent with the tick: the puppets blow up when they are shown at that tick, where the missile was.
- **Blasts.** The fuse goes off on the firing machine against what it shows; it sends the burst (position, tick and fraction, damage, radii, and how late it showed every ship). The host takes each ship back to where that machine showed it and sends a hit event for every ship the fragments reached. Ships without hit boxes (missiles) are not hurt.
- **Radar locks are part of a ship's state**: the snapshot says whether its radar is off, searching or tracking, and whom (16 bits more while tracking). The owner of a ship locked anywhere paints it (a drone drops chaff against a guest's lock), and a puppet's radar emitter does what the original does, so warning receivers hear other players' and the host's radars.
- **Chaff and flares** are thrown once and fly straight, so they are one reliable event each (what, tick, position, velocity): every machine makes them, already as old as they are by then. They are real echoes and heat on every machine, and decoy every machine's missiles.
- **Other players' ships** give off heat as hard as their snapshots say their motor pushes, so heat seekers can follow them.
- **Other players' ships look like the ship they fly** (`scenes/ships/remote_fighter.tscn`: Synty's Fighter_03, its engines glowing as hard as the snapshots say they push), and are hit where they are seen: the player's ship and its remote copies carry the same hitboxes, turned boxes made from the model's own collision mesh by the hitbox tool (`docs/tools/hitboxes.md`).

**Rounds and hits.** Cannon rounds are not hitscan (1,200 m/s: 1.7 s to 2 km) and in space they fly straight, so a reliable fire event (tick, origin, velocity) lets every machine simulate the same round with no further traffic. The host keeps about a second of history of every ship and tests each round's segment against the target **as the shooter saw it**: now, minus the interpolation delay, minus half the shooter's round trip (Source-style lag compensation, favouring the shooter).

**Latency is a physical cause.** Missiles run on the host; a player's radar datalink reaches them across the network, so network latency becomes datalink latency. Likewise the radar and FIRECTL's filter see remote ships slightly late, which is sensor error, not dice: better hardware and software still make a measurable difference.

**Frames of reference.** Positions travel as sector-absolute doubles; the floating origin stays a local matter of each machine. On the wire a position is a fixed 1/1024 m to ±2,097 km from the sector's centre, as precise far out as near: a sector must fit in that. What loses precision far from a world's origin is single-precision physics, so the host keeps the origin of every sector it runs near the players there (its own player's in its own sector, a guest's in a sector it runs for guests), and a test must show that ships near a guest far out in a sector do not look jittery on that guest.

**Cheating.** With owner authority a player could lie about their ship. For co-op and invasions a plausibility check on the host is enough: speeds and accelerations the engine, the veil and the hull allow (an overclocked engine is allowed, its heat and damage are part of the ship's state), rates of fire the turret allows. Only lobby members are accepted as P2P peers. There is no host migration: if the host leaves, the session ends.

## 11. Assessment and recommendations

**The strongest point.** The idea has something none of its references have: in X4 and Elite a ship is a spreadsheet of numbers; here the ship is a machine you can understand and modify. And much of the hardware and software already exists and works: the 8086, COS, the assembler, CBasic, the C compiler and EDIT. That is a huge advantage over 0x10c, which had to invent all of that.

**The main risk is scope.** What is described here is four games: a combat simulator, an X4, an Avorion and a 0x10c. 0x10c was cancelled precisely for trying to do too much. The recommendation is to build in layers, each playable on its own:

1. **One ship, one sector, combat.** Newtonian flight, radar, a missile and a turret, all controlled by factory software running on vm86. If this is not fun, nothing else will save it.
2. **Programming the ship.** An in-game terminal with COS, and the ability to change a program and see the difference in combat.
3. **Several sectors, jumps and simple trade.**
4. **Simulated economy, factions and corporations.**
5. **Building, politics and fleets.**

**On programming.**
- 95% of players will not program. The game must be good without programming, and programming must give visible but optional advantages.
- Factory software should have **configurable parameters**, for example through configuration files or a menu, so the step from "using" to "programming" is gentler.

**On the first-person cockpit.** It is the best decision for this game, because the cockpit screens are the natural place to show the computer. It has two technical consequences:
- Each cockpit screen is a texture updated from vm86's video. That is cheap: an 80×25 text mode or a 320×200 screen.
- Synty's cockpits probably have no surfaces meant as screens; MFD meshes will likely have to be added or adapted in each cockpit.

**On factory hulls.** The right choice for the scope: fixed hulls with modular parts give variety without the cost of a building system, and they give corporations a purpose, because every model has a manufacturer.

**On insurance.** It fits the economy well, but what happens to software needs deciding soon. If a program the player wrote is lost on death, programming becomes frustrating. Recommendation: software belongs to the player, not the ship; it stays saved and is reinstalled.

**On jumps.** Jumps are the right call: they give identity, as in Star Wars and Star Trek, and avoid modelling highways between systems. Combining owned gates with free jump drives gives both politics and freedom.

**On realism.** Fighter-jet combat (radar, signatures, countermeasures) is more interesting than full physical realism. Recommended: Newtonian flight with a software flight assist (which the CPU can improve), compressed distances, and speeds and ranges chosen so encounters last seconds or minutes, not hours.

**On multiplayer.** Start single-player. Emulating CPUs over a network, with its determinism and synchronisation, is a project of its own; the plan in 10.1 avoids it by running each ship's computer only on its owner's machine.

**On hacking other ships.** Very attractive, because modems and radios make it natural, but it can break the balance. It should be approached as protocols with concrete vulnerabilities that corporations patch, not as a "hack" button.

## 12. Roadmap

| Milestone | Content | Sign of success |
|---|---|---|
| M0 ✔ | vm86 as a native library inside Godot, a text console on screen, COS booting | `A:\>` on a cockpit screen |
| M1 ✔ | 6DOF flight with the flight assist running on the CPU | The ship handles well and the flight assist is a replaceable program |
| M2 ✔ | Radar, target lock, a gimballed turret controlled by software | The turret follows the target thanks to the program |
| M3 ✔ | IR and radar missiles, countermeasures, heat and energy | A 1–3 minute duel against the AI that is fun |
| M4 ✔ | Terminal in the cockpit: edit and rebuild software in the game | Changing the turret's program improves its aim |
| M5 ✔ | Several sectors, jumps, stations, trade | A trade run from end to end |
| M6+ | Economy, factions, corporations, building, politics | — |

**M3 (done).** IR and radar missiles with their own microcontrollers, chaff and flares (the drones' and the player's dispenser, worked by RWR.COM), the radar warning receiver, and the ship's hull: rounds and blasts wear it away, and with nothing left the ship is a drifting wreck until the insurer's new ship comes back where it started, full. The game's fighter (`scenes/ships/ai_fighter.tscn`) is the player's ship with a pilot (`FighterAi`) at the controls instead of a player: its own computer runs FLIGHT, FIRECTL and RWR, and the pilot only moves the stick and the throttle and presses the player's buttons, so it misses for the same reasons a player does. It is told nothing of its enemies: its friends are the ships on its datalink's channel (the link says where they are and when they fire), and anything else its radar finds is not known to be a friend. It patrols round where it started with its radar searching, intercepts an echo that is none of its friends', locks it (moving the lock off a friend if it falls there), turns by rolling the target overhead and pulling, fires its laser (fixed along the nose, so it points the nose at the lead point its computer works out, as a player does) and now and then a missile (it carries one radar missile, let go far out, and two heat seekers for nearer in), searches where it lost the target, and patrols again. It defends itself only against what tells it a missile is for it: a radar guiding a missile at it (the warning receiver calls it a launch: the radar sits on what it tracks, so the launch is the ship's own; it throws chaff), or a plume whose bearing hardly moves while it closes, or that it sees pointing at it when near (flares, once the missile is close); under a radar lock it jinks. Missiles know nothing of friends: a heat seeker follows the brightest heat in its view and a radar missile the radar's track, so a friend's missile can take the wrong ship. Its paint is the same atlas with other colours (`assets/materials/synty_paint.gdshader`: the faces pointing at the atlas's paint swatches take the colours given). The test drones hunt the same way, at their level of detail (plain game code, no computer): their radar's search beam sweeps the cone ahead, they go for the nearest echo that is none of their datalink's ships, fly at where they last saw it, lock it when the beam crosses it in range, and forget it after a while unseen; they patrol round where they started. In a session the host's raider and drones hunt the guests' ships like any other echo. The pulse laser is fixed along the nose: the pilot aims it with the ship. Its bolts fly at 2,000 m/s, so far out a target moves before they arrive; FIRECTL (which needs a turret or a laser: a ship with no turret starts with the laser) works out where a pulse fired now meets the radar's target and writes that point to the laser's sight, and the head-up display only draws it: a circle, and a pipper where the pulses go at that range. The sight is as good as the radar and the filter: noise, lag and a target that turns after the pulse left are misses. Every pulse heats the emitters, and too hot the laser stops until they cool. Power distribution, shields, heat sinks, the drive with the engine's controller, and jammers came after; the duel against the AI passed the playtest.

**M4 (done).** The pilot's diskette is kept between runs and the insurer installs the last backup copy; a program can leave the computer's interrupt chain from anywhere in it; clicking a cockpit screen leans in and frames it to type at it; the ship's hardware manual documents every bus device. The sign was met by a test: FIRECTL edited in the game with an alpha-beta-gamma filter, assembled with ASM in flight and reloaded, hits an evading target more often than the stock program.

**M5 (done).** Two sectors joined by gates with tolls, cruise across them, stations with hangars, pads, markets and lockers, cargo with weight, money, crime and a universe that is saved. The sign was met in play: a trade run from one station through a gate to the other, buying at one end and selling at the other, and `tests/trade_run_test` does the same in the real game. What trading pays is still to be balanced; `tests/trade_balance_test` measures it from the game's data.

## 13. Decisions and open questions

### Decided

| Topic | Decision |
|---|---|
| Camera | Always first person, from the cockpit. |
| Body | The player has a body. Fighters have only the cockpit; large ships and hangars can be walked. |
| Art | Synty POLYGON Sci-Fi Space: ships and first-person cockpits; interiors with its pieces and Sci-Fi Horror's. |
| Ships | Factory hulls, with modular parts if the kit allows it. |
| Politics | An Elite Dangerous-style base (influence and faction states), expanded later. |
| Planets | No landing for now; only stations and structures. Landing is for the future. |
| Death | No permadeath; Elite-style insurance: a player who loses their ship is always rescued. The insurer charges for it. Getting away in an escape pod costs much less: they keep their place and their diskette. |
| Software and insurance | The ship's diskette is lost with the ship. The pilot keeps backup copies (at a station, once there are stations); the insurer's new ship comes with the last backup. |
| Travel between sectors | Jumps: owned gates and the ship's own jump drive. |
| Sectors in a session | The host runs every sector a player of the session is in; each player goes where they like. Gates come before the jump drive; going through one is a tunnel of a few seconds. |
| Propulsion | Missiles are rockets (propellant, a delta-v budget). Ships fly on their generator: the engines push against the veil, which sets the top speed; each engine's embedded controller limits stress and heat, and can be overclocked through its flaws, at a physical cost (6.5). |
| Cargo | Only in ships, in tonnes: cargo racks in the hull's internal compartments (2^size tonnes), Elite style. It weighs, and is lost with the ship. |
| Inventory | The character carries a few things (diskettes, later weapons); each station has a locker of its own for each pilot. |
| Trade | At a kiosk in the hangar for now; later a market zone inside the station and a separate retrofit hangar. |
| Saving | The owner of the universe (the host, or the player alone) keeps its whole state as a folder of documents, one for each record, stamped with universe time so that what nobody looks at can be simulated later. A guest's pilot lives in the host's universe. |
| Organisations | A sandbox: organisations and pilots are the same kind of actor, under the same rules. Everything has an owner with money. Set up as data. See 8.2. |
| Name | Codename Xpace. |

### Decided for large ships (2026-12-23)

- They need crew to be flown and kept up. If the ship is lost, crew who don't reach a pod die for good; a player comes back by insurance.
- A docking operator, one of the crew, works in the hangar. With nobody at that post no ship can dock or leave, the owner's included, unless a player aboard takes it.
- Rooms will do something: what is installed in them is the ship's equipment.

### Pending

- **The final name of the game and of the galaxy.** To be decided soon.
- Which modular parts the Synty kit has, and how they show in the numbers.
- How far politics goes beyond the Elite base.
- The drive's numbers (veil drag, cut-out and resume temperatures, cooling, stress ratings) and how much energy to the engines helps the cooling; to be tuned in play.
