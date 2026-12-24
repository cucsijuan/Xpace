# The universe: what is kept, who owns it, money, cargo and the law

Everything the game keeps between plays is the **universe's state** (`scripts/World/UniverseState.cs`): plain data,
nothing of Godot's, keyed by ids that outlive any scene. Today it holds pilots and stations; it is meant to grow into
the whole universe (sectors, ships, factories, factions), one kind of record at a time.

## Who owns it

- The machine that owns the universe holds the whole state and is the only one that changes it: **the host**, or the
  player's own machine alone. It is the `Universe` autoload (`scripts/World/Universe.cs`).
- A **guest** owns none of it. It says who flies its ship when it joins (`Session.Introduce`: the pilot's id and name),
  and the host answers with that pilot's record, again whenever it changes. Anything the guest wants done (a trade, a
  payment, a locker) is a request to the host, as docking is: `Universe.Ask(topic, json)` goes to the host
  (`Session.Ask`), which answers with a document on the same topic (`Session.SendDocument`, cut into parts: EOS
  carries 1,170 bytes a packet). Alone or on the host the answer comes at once.
- A **pilot** is a player, known by an id of their own made once on their computer (`GameSettings.PilotId`, in
  `user://settings.cfg`; `XPACE_PILOT` names another, for several players on one computer). A guest's pilot keeps
  their record in each host's universe they play in.
- Which pilot flies a ship: `Universe.PilotIdOf(ship)`: the local player's ship (a `NetBody` owned by the pilot), a
  guest's ship (a `RemoteShip`, by its peer), or one named with `Universe.Fly` (tests).

## On disk

`UniverseStore` keeps the state as a folder of JSON documents, one for each record:

```
user://universe/
    universe.json            the format's version and the universe's clock
    pilots/{id}.json         one for each pilot
    stations/{id}.json       one for each station
```

Each document is written whole to a new file that then replaces the old one, so a crash leaves one or the other. Each
says its format's version; a document from an older version is brought up to date as it loads (`UniverseStore.Upgrade`:
add a step there, and raise `UniverseState.CurrentVersion`, for any change an old document would be misread by; new
fields with defaults need none). A universe saved by a newer game is refused.

The main menu opens the saved universe when the game starts (`Universe.Open`), and so does the command line when it
hosts. Any other scene (a test, the main scene run on its own) plays in a universe kept only in memory. A change is
saved a few seconds after it (`Universe.Touch`), the clocks alone once a minute, and everything on the way out.

## Time and simulation

The universe has a clock (`UniverseState.Clock`) that runs while anyone plays; each pilot has their own played time
(`PilotRecord.PlayedSeconds`), which runs while they play. Records that change with time are stamped with the
universe time they were last brought up to date (`StationRecord.UpdatedAt`) and are brought to now when someone looks
at them (`Market.Advance`). That is the hook for simulating what nobody is looking at: a later simulation can advance
any record from its stamp, lazily, without the game running every station all the time.

## Money and cargo

- Pilots start with 1,000 credits and the insurer's backup diskette.
- **Cargo is only in ships**, in tonnes. A hull's internal compartments (`ShipSpec.Compartments`, each by the largest
  module size it takes) hold cargo racks (`ShipSpec.CargoRacks`; size n holds 2^n tonnes). Factory racks are set in
  the hull's spec for now; swapping them will be a retrofit hangar's job.
- A player's cargo is in their record (`ShipRecord.Cargo`), not in the scene. The ship's hold device (`CargoHold`,
  bus slot 17, 210h) shows it to the computer and puts its weight on the ship (`ShipBody.CargoMass`): a laden ship is
  slower to push and to turn, and crashes harder. Cargo goes with the ship when it blows up.
- **Character inventory and lockers:** a pilot carries up to 8 things on them (`PilotRecord.Items`: diskettes now) and
  has a locker at each station (`StationRecord.Lockers`), each its own.

## Stations' names

A station or gate is known for good by its `StationId` (on its `Radio`; up to 8 characters; none: its callsign): records, ships' routes, kiosks and other machines all go by it. `Title` and `Callsign` are what it starts with. In play `Universe.Rename` gives it a new name and callsign, and `Universe.Transfer` a new owner, with the ships that work for it; nothing else changes. Hosts tell guests what stations are called now.

## Owners and money

Every station and gate has an owner: an organisation or a pilot. An organisation is set up in a resource (`Organisation`, a .tres in assets/organisations, listed in its catalog.tres: name, kind, personality, parent, starting credits, `Permanent`), and a `Personality` is a resource too (assets/personalities). To add one, make a .tres, put it in the catalog, and set a station's `OwnedBy` (on its `Radio`, in the sector's scene).

What it is now is its `OrganisationRecord`, made from the resource the first time it is needed: money and parent. An owner is an id in `StationRecord.Owner`, which can change hands; a pilot as owner is `pilot:` and their id, and both are an `IAccount` (`Universe.Account`, `StationRadio.Cash`).

What pilots pay a station goes to its owner, tolls, fines and bounties too; what it pays comes from its owner, and with no money left it buys nothing. Its people pay for what they use up (`MarketGood.Uses`, at the market's price): that is where money comes from. `StationMarket.UpkeepPerHour` is where it goes. A station with no owner trades as if its money had no end (tests' stations). Today a station's money moves only when someone deals with it (`Market.Advance`).

## Modules

What a station does is the sum of its modules. A module (`StationModule`, assets/stations/modules) brings production lines, the outfits it makes or a yard's berth, the energy it takes (or makes, a solar array), the people it needs, what it costs to run, and what it is built of (`Materials`, `BuildHours`). `StationPlant` adds up a station's modules into the lines its market runs on: what it uses, makes and keeps in stock. The station's scene lists the ones it starts with (`StationModules`, node `Modules`); the record has what it has now (`StationRecord.Modules`). It has as many as it has places for (`ModuleSlot`), and each shows there as a piece of the station (docs/stations.md).

To add one: a .tres in assets/stations/modules, and into assets/stations/catalog.tres (`BuildCatalog`) if it can be built. One that digs something up (`Mined`) can only stand in a sector that has it (`Sector.Ores`).

### Building

An owner orders a module for its station, or a bigger base (`StationPlan`, assets/stations/plans), with `Construction.Order`: companies, free people and players the same way. One thing is built at a time. From the order:

1. The site (`SiteRecord`) hires a construction ship, the one that comes to least of those free (`Construction.Cheapest`): a ship whose model is a `Builder`, at `ShipModel.HirePerHour` for its trip and the work, paid to its owner. An owner with its own pays nothing. With none free, it waits.
2. The ship comes and moors beside the station (`CargoShipRecord.Moored`).
3. The materials pile up in the yard. The station buys them like anything else it needs, from whoever sells them, pilots too, and its own ships fetch them. Its works keep a share of what they need (`Construction.KeepShare`).
4. With everything there the work takes the module's hours, and the module starts.

Called off before the work starts, what is in the yard goes back to the stores.

A bigger base is a new station, with an id of its own, beside the old one. The modules, the stock, the ships and the people move over, and the old one is put on sale. `UniverseState.Bases` keeps the ones built in play (`Bases`): every machine adds them to the sector's scene. It goes up in its owner's shape and colours, or in those a pilot picked (docs/stations.md, Shapes).

`BaseDesk` is the terminal in a hangar (`works_kiosk.tscn`, `BaseWindow`): anyone sees the modules and what a site still lacks; the owner, at the station, builds.

### Growing

Every half hour each organisation looks at what its stations could add (`Growth`). It builds what is short and dear (`Personality.BuildAbovePrice`), once that has lasted `MullHours`, if what goes into it is plentiful, nobody else is building one, and it pays for itself in `PaybackHours`; a solar array first if it lacks the energy. With no place left it builds a bigger base. A company that is broke, and not `Permanent`, can be taken over by one that can afford it: its stations, ships and people go to the buyer.

Construction ships belong to Dunmore Heavy Construction, a small company with a yard in the second sector that makes structural sections. It can go under, be bought or grow like any other.

## Going under

An owner with less than `Personality.ReserveHours` of its upkeep in hand is broke. After `GraceHours` of that it sells, one thing at a time (`Solvency`): escorts first, then the ships that have brought home least, never the last one that can earn; stations last, cheapest first (`StationMarket.Worth`). A ship is worth `ShipModel.BuildFee` x `Resale`. The price of a `SaleRecord` falls to `SaleFloor` of the value in `SaleFallHours`. An organisation buys when the price is within its `Ambition` share of its money and what is left pays the upkeep of all it would own for `ReserveHours` + `GraceHours` (so that one who has just sold something to get by doesn't spend it on the next bargain); a pilot buys a station at any market kiosk, being at a station, and puts one of theirs up for sale at its own kiosk. A station nobody takes by then is abandoned: it stops working, at that price, until someone buys it. With money back it stops selling.

A base needs workforce (water, food, medicines), energy and what its production uses: `Good.Use` says which a good is. Every base has its workforce and energy lines in its market (`MarketGood.Uses`, tonnes an hour). A base out of workforce or energy goods, or whose owner can't pay for it, makes nothing (`StationRecord.Idle`), for anyone who owns it, a pilot too; a material running out stops only what needs it. Energy is a good of its own that a base makes for itself: every base has a solar line (`assets/recipes/solar.tres`) and uses it up; `Good.Traded` off keeps it out of markets for now. Later a surplus can be sold, or turned into other things. What it has in stock can still be sold, and it goes back to work by itself when both are put right, or under an owner who can.

The ships stay with the seller when a station goes. With no station left to work for they trade on their own (`People.Wander`), for their owner, who has no upkeep and can buy a station again like anyone.

## Cargo ships

The universe works by itself while anyone plays, on the host (`CargoShips`, every `Universe.WorkEverySeconds`): every station is brought up to date, and every cargo ship does its job, seen or not. A cargo ship is a record (`CargoShipRecord`), not a scene.

What a ship is, is a `ShipModel` (a .tres in assets/ship/models: hull, engine, generator, its scene, and how its crew works: `RestockBelow`, `TakeShare`, `WaitSeconds`, `HandlingSeconds`). A station's `Fleet` (on its `Market`) says how many work for it when a universe starts; they belong to its owner.

A ship looks at what its home uses up (a good whose `Market.Net` is negative), takes the one it is shortest of, goes to the cheapest station that makes it, pays that market's prices, and brings it back, paying every gate's toll on the way. It uses its owner's money, by the same rules as a pilot: no money, no trip. Its voyage takes what `Voyage` reckons from its hull, generator, engine, cargo, the medium and the speed limits.

**Prices follow costs.** An owner won't sell what its station makes under what that costs: the inputs at the prices they have there, its share of the upkeep, and the margin its personality asks (`Personality.Margin`). An owner may also deal under the market: its stations ask and pay `Personality.PriceShare` of what their stock would make a price (`StationRecord.Share`, kept with each market's news; Red Maw's warlord 0.85), asking and paying alike so that buying and selling back still loses. So when chips go up, electronics go up, and then missiles. A ship won't fetch what costs more than it is worth at its home's market, so a price that nobody can pay leaves the stock to fill up, the factory rests, it stops buying, and its inputs get cheaper: the chain finds its level by itself.

To do this without the sectors loaded, `StationBook` reads every station, gate and mass from the sectors' scenes once, at the start. `tests/cargo_ships_test` runs 200 hours of it with no scene at all. 

**Pads.** Coming near a station (`ShipModel.AskAtMeters`) a ship asks it for a pad: the free one nearest to it that it fits, whichever hangar that is. With none free it holds there in line (`StationRecord.Queue`, a `PadQueue`): one line for cargo ships and pilots, and a free pad is for the first it fits. A cargo ship takes its turn at once; a pilot is called and has a minute to confirm. It goes in and lands on that pad, stands on it while its crew works, and leaves from it. A station keeps a pad free if it can (`CargoShips.MakeRoom`): with none left, the ship that has been there longest with nothing to do goes out and lies beside the station (`Phase` moored, `Berth`), without spending fuel. A station's own ships plan their next trip from there; the others go back in once that leaves a pad free. A pilot's own ships are never moved: they stay where their owner left them. All of that is in its record (`Dock`, `Pad`, `Phase`; `StationRecord.CargoPads` keeps who has which), so it happens the same whether anyone is there or not, and pilots and cargo ships never get the same pad.

**Seen.** Where a sector is loaded (a player is there), `CargoView` (in main.tscn) shows the real ship of every record there, from the model's `Scene`, held where the record says (`CargoRun`, an `IShipHold`): parked on its pad, holding off a station, or on its way. It is a true ship to radar, weapons and other players. Its station opens the door for it (`StationRadio.OpenFor`). A line that would cross a station goes over it. The record is the truth; the scene only shows it.

**Detail levels.** A ship nobody deals with is at level 1 (`ShipBody.Dormant`): its computer, devices and AI rest, and its holder alone moves it. Radar and rounds still find it. Locked on by any radar, or hit, it goes to level 0 and its computer runs, until `CargoView.RestAfterSeconds` after the last time. Measured (headless, physics time): about 1 ms a frame for a ship at level 0, 0.04 ms at level 1. It applies to held ships: cargo ships. Ships that fly by themselves (miners, raiders, police) stay at level 0 for now.

**Talk.** A cargo ship and the station say what they do on the radio, heard by the ships in the station's zone (`StationRadio.Traffic`): texts and speeches in its Traffic group, the commander speaks in its ship's own voice, picked by callsign from `assets/voices/pilots.tres` (`RadioVoiceSet.Pilots`), the same at every station and in its mayday. A pad a ship leaves is given to no one until that ship is out of the hangar (`StationBook.OutSeconds`) and `ShipModel.PadRestSeconds` more. `tests/pad_traffic_test` measures how full each station is over a day. 

**Under fire.** A cargo ship attacked with nobody guarding it leaves its line: `CargoShipRecord.Loose`, flown by its pilot, who fights nobody (`EscortDuty.Fights`) and runs on its generator for a station's zone within `CargoView.ShelterMeters`, or straight away. `CargoView.ClearMeters` from who attacked it and `StandDownSeconds` later it goes back on its record to where it was going, from where it is. With an escort it stays on its way and the escort answers.

**Fights nobody watches.** A sector with a hit in the last `SectorHost.FightQuietSeconds` goes on running when the player leaves it: the real ships, nothing drawn, and what happens reaches the records as it does anywhere. Then it goes. Fights where no player has been need attackers that exist on records, which come with free pilots.

**Growing.** An owner adds a ship to a station's fleet only for a shortage that is deep (`Personality.GrowShortBelow` of what the market wants, of something it uses) and lasting (`GrowAfterHours`), with all its ships out working and money to spare by its `Ambition`, up to `MostExtraShips`. A lesser shortage is room for free traders: only when their ships and the owner's together don't meet it does it grow. A good that piles up changes nothing.

**A yard's price.** Ships sell slowly, so each pays for the wait: on top of the materials and the model's fee (`ShipModel.BuildFee`) a yard asks `Personality.YardRecovers` of the upkeep it paid since it last sold one, up to `YardMostFee` times the fee. By itself, a yard with many orders is cheap and one with none dear.

**Losses.** A ship destroyed is gone: its record, what it carried, and its pad is free again (`CargoShips.Lose`; its wreck stays `CargoView.WreckSeconds`). Fleets are given once (`StationRecord.Mustered`); after that an owner short of what `Fleet` says orders a ship (`ShipOrderRecord`) from the nearest yard that builds it (`StationMarket.Shipyard`).

**Building a ship.** A yard makes the hull and buys everything that goes into it. `ShipModel.Recipe` is the hull's materials alone (metals, machinery, electronics); `ShipModel.Equipment` lists the parts any ship of the model has, whoever orders it: main engine, thrusters, power plant, shield, cruise generator, sensors, computer, display card and what else it carries. Each part is an `Outfit` with a maker, a recipe, a price and a weight (`Outfit.Mass`). The yard works an order off as things come (`CargoShips.Start`): it lays down the materials it has (`ShipOrderRecord.Laid`), orders each part from the maker that has it cheapest (`Got`), waits the time a freighter takes from there (`PartsDue`), and starts when nothing is missing and the buyer can pay. What an order still lacks counts as demand, so freighters bring it. The buyer chooses the weapons (`FleetLine.Fitting`; none: what the hull comes with), bought the same way. The price is the parts, the materials at the market's prices with the owner's margin, and the fee (`ShipModel.BuildFee`), which is only the yard's work. It takes `ShipModel.BuildHours`, comes off on a free pad, and flies to its home. Parts a yard fits are not on the arms kiosk's counter (`Fittings.IsBuiltIn`). A ship's weight is never less than its recipe's (`tests/ship_chain_test` checks it for every model, and that every part has a maker in the map).

**Who makes what.** Halvorsen-Kessler: engines and thrusters. Ostrander: field coils, power plants, shields, cruise generators, interdictors. Miltec: sensors, jammers, scanners, dispensers and the weapons. CucsiCorp: computers. Tritone: display cards and optics (lasers and sensors have them). Quartz: chips. Drydock: hulls. Coils need veilite, which only Stillwater has.

**The transport** has a recipe and its parts have makers, but no yard has it in its `Shipyard` list: it fits no pad to be delivered on.

**More ways than one.** Between two stations there may be several ways through the gates. `StationBook.Choices` lists them, quickest first by the model's real time, and an owner takes the one it can pay and dares (`CargoShips.Route`); the record keeps it (`CargoShipRecord.Via`: a sector's name goes through it, `!` before it goes round it), and so does its escort. Ways are worked out once and kept (`Voyage.Chart`).

## Free people

The world is not only company ships. `assets/people/population.tres` (`PopulationSpec`, on the sector map) says how many of each kind the universe keeps: `PeopleLine`: traders, hunters, pirates; their ship, characters, savings, what they think is worth a trip, who pays for their heads. Names are drawn from its lists. A person is a `PersonRecord` (first name, surname, money, what they know, their `Personality`, memories) and their ship is a `CargoShipRecord` they own, so it flies, pays tolls, takes pads, is seen and fights as any other.

What they do is `People.Plan`, on a pad. A **hunter** reads the board of the station it stands at (what its owner offers) and goes to the station nearest where the quarry was last seen (`UniverseState.Sightings`: stations see who talks to them, and people where they land), and with nothing worth it trades. A **trader** carries the best difference it knows of between two markets in its small hold, and goes to look when its news is old. A **pirate** roams, and goes for whoever it comes across carrying something. Anyone with a big enough grudge goes after who wronged them.

Heads have a price whoever wears them: `OrganisationRecord.Bounties` is by actor (`Universe.ActorOf`: a player's id or a person's), paid to whoever destroys them. Someone with less than `PopulationSpec.BrokeBelow` for `GiveUpHours` gives up: sells their ship and leaves. A person who loses their ship is gone, and `PeopleLine.ReplaceHours` later a newcomer takes their place, ordering a ship from a yard with savings brought from elsewhere: the one thing that comes from nowhere, so that the numbers hold.

**Memory.** `Memories` is one system for anyone (`IRemembers`: people and organisations now): what happened, with whom, how much it mattered, fading with `Personality.MemoryHours`, and with no room left what matters least goes (`MemoryRoom`: the important keep more). What it feels about someone is `Memories.Feeling`; what it does about that is up to who it is. New things to remember are new values of `MemoryEntry.What`.

**Cargo out in space.** A ship blown up leaves what it carried drifting, a `CargoPod` for each good (`scenes/space/cargo_pod.tscn`), and a crew that can't fight may throw it out, in the hope that is all they came for. How long they hold out is theirs, not the ship's: it is in the `Personality` of who is aboard (a person's own; a company's ships have people of its kind of whoever is at the controls, see Crews). Under `JettisonBelowHull` they start thinking of it, every `JettisonThinkSeconds`, giving in with `JettisonChance` (the one roll of dice here, the user's choice: crews are people). They hold on longer the more the cargo is worth (`ValuableCargo`, `HoldForValue`), the nearer a protected zone (`ShelterHoldMeters`, `HoldForShelter`) and with help coming, an escort or anyone with orders against the attacker (`HoldForHelp`), and at `JettisonLastHull` they have to let go. A pilot has the hold's release (the Jettison key), a lever with no computer in the way. Anyone can take a pod: a pilot scoops it flying slowly past, and a pirate who sees cargo stops fighting and goes for it (`CargoView.Plunder`), keeps it as `CargoShipRecord.Loot` and sells it for a share of the price (the black market, below), only at a station whose owner goes far enough outside the law (`Personality.Shadiness` at least `PopulationSpec.FenceShadiness`; `People.Fences`): with loot aboard anywhere else a pirate sets off for the nearest such station it can pay the way to. Clean traders buy it there in turn. The first is Redhold, Red Maw's base in sector 3. A pod knows whose it was and whether it was stolen already (`CargoPod.Owner`, `Stolen`, `StolenBy`): taking back one's own is no theft, anything else is. A pilot's hold keeps its stolen tonnes apart (`ShipRecord.Stolen`, a part of `Cargo`); a market sells the pilot's own tonnes first, and the stolen ones only where its owner fences, at the same price a free pirate gets (`Market.Sell`'s fence); elsewhere "Nobody here buys stolen goods". **The black market:** what a fence pays for a stolen tonne is its owner's nature, `Personality.FenceShare` of the market's price, halved when it already has `Personality.FenceRoom` of the market's wanted stock of that good bought stolen and not passed on (`StationRecord.Fenced`; `Market.FenceShare`, `StolenOnHand`), and so on: a fence flooded with one good pays little for more of it. Stolen tonnes go first whenever its stock of that good goes down (sold, used, made into something), so it pays well again once it has passed them on. Pilots at the kiosk and free people pay and get the same, tonne by tonne. Seized at a surrender, stolen goods pay off nothing unless the station fences them. A crew that scoops back its own cargo has it as cargo, not loot. An owner with a price on someone's head shuts its stations to them (`Reactions.Shuts`, `CargoShips.Welcomes`): no pad, so no trade, fuel or repairs there; people only plan trips to stations that will have them, and a ship turned away at the door goes on to the nearest that will. A gate whose owner wants them gives no clearance: they go through all the same and the price goes up by the gate's `StationSecurity.UnpaidTransitBounty` (`Reactions.Unpaid`). So a pirate who keeps hitting a company's ships ends up with Redhold and little else. Not yet for players (their station records do this job). A wanted pilot can still slip in unseen (see The law).

**Fights nobody sees.** `People.Meetings` finds who comes across whom on the ways by what the records say (a grid for each sector). Where no player is, `CargoView` runs the sector for the fight (`SectorHost.Prepare`: read and made on other threads, nothing drawn; as many as there are, no cap), with real ships that act as they would anywhere, and lets it go when it is over. A ship on its way that goes into a gate is followed by whoever was after it and had it on the radar when it went (`CargoView.ThroughGate`), if that is worth the tolls to them (`People.Follows`: a quarry whatever it costs; a hunter for the price on the crew's heads; a pirate for what its scanner read aboard, or before it looked for `Personality.PrizeTonnes` at the goods' average price; against `Personality.GateMargin` times the tolls, and only if they can pay). The follower sets off on its record from where it is to where its quarry goes (`CargoShips.Follow`: the tolls paid as anyone pays them), and over there the ways bring them together again.

## Crews

Every ship of the universe has people aboard (`ICrewed.Aboard`, on a cargo ship's record and on a pilot's own ship), and `Crews` has the only rules for them, whoever they are: a player is aboard by the same id as anyone (`Universe.ActorOf`).

- **Posts.** A hull lists its places (`ShipSpec.Posts`, a `CrewPlace` each: an id and a `CrewPost` from assets/crew/posts); one that lists none has the pilot's. Several places may be of one post. Someone aboard may have a place of theirs (`Assigned`) and be at one now (`At`): `Crews.At(ship, place or post)` says who is there, `Take` and `Leave` sit them down and get them up, one to a place.
- **Skills.** A `Skill` (assets/crew/skills, in catalog.tres) goes from 0 to 1 and rolls no dice: its `Effects` multiply the numbers someone works with, from a novice's to an expert's, and at 0.5 leave them as the ship's model and `FighterAi` say. A ship's skill is that of the best of those at a post that uses it. To add one: a .tres in the catalog and in the posts that use it; a new number for it to act on is one more `Factor` where that number is used.
- **Learning.** What the ship does teaches those at its posts (`SkillLesson`: hours flown, landings, loads traded, ships killed, minutes against a beam), a share of what they have left to learn.
- **Who flies.** A free person flies their own ship. Every other ship on a record comes with someone hired for it (`Crews.Hire`, as `PopulationSpec.Crew` says): a `PersonRecord` with an `Employer`, on no line of the population. If they leave, one of those looking for work where the ship stands takes their place, and with nobody at the controls it stays on its pad. Sold with the ship, they work for the buyer. Under fire it is their character that counts, not their employer's.
- **Death.** A ship lost takes its crew with it for good, those who get to an escape pod aside; players are the insurer's matter. Whoever owns the ship lives on while they have another.
- **In a session** the host says who is where. A player asks (`Crews.AskAboard`, `AskTake`, `AskLeave`), only those aboard may sit down, and every machine hears of each change (`Universe.CrewChanged`, `CrewSeen`; the host calls `TellCrew` after changing anything itself).

`tests/pilot_skill_test` flies the same fighter with a novice, an ordinary pilot and an expert: they land about 10, 17 and 36 % of what they fire.

### Working for others

`Staff` has the rules, the same for every employer, a company or a pilot; the numbers are `CrewSpec`'s (in assets/people/population.tres).

- **Looking for work.** Each station has a few people looking for it (`Candidates`, `ReplaceHours`, `StayHours`), ashore there (`PersonRecord.Ashore`), and whoever quits or is let go joins them.
- **What they ask** an hour is what their skills are worth (`WagePerHour` for ordinary ones, `ExpertPay` times that for an expert), less from someone they like and more from someone they don't; with a grudge of `RefuseBelow` they won't work for them at all, nor for anyone without `SignOnHours` of it in hand. They get a raise once worth `RaiseAbove` times their pay.
- **Pay day** is every `PayEveryHours`, from the owner's money to theirs. Unpaid for longer than their character's patience (`Personality.PatienceHours`) they walk out at the next station, and remember; let go and paid, they remember that too. An owner's payroll is part of its upkeep (`Solvency.Upkeep`).

### A pilot's own ships

The personnel terminal in every hangar (`scenes/stations/props/staff_kiosk.tscn`, `StaffWindow`, answered by `StaffDesk` on the host) is where a pilot hires, orders a ship from a yard or buys a used one. The fleet terminal beside it (`fleet_terminal.tscn`) puts an employee aboard a ship standing there; orders are given there or from the ship, with the same program, FLEET. A ship of a pilot's own has `CargoShipRecord.Orders`, and works by the rules everyone's do:

- stay put, trade anywhere (`People.Wander`), trade for one station (selling only there; the pilot's own station it supplies as its fleet does), or go to one. With nothing that pays, and the markets it can reach known, it waits.
- Its crew deals with the pilot's money through a `ShipPurse`: never what the pilot keeps back (`PilotRecord.KeepBack`; pay comes out of all of it), counting what the ship brings in (`Earned`). It knows the markets it has seen itself, not what the pilot has.
- `Notices` tell the pilot who walked out, and which ship is ready or lost, when word of it gets to them.
- **The radio (`FleetNet`).** A pilot knows a ship as its last report told it (`ShipReport`, `FleetRecord` in the universe's state), and what they tell a ship or an employee is a message (`FleetMessage`) that has to get there. Within a sector it is heard at once. Between sectors it goes through each gate on the way (`StationBook.MailSeconds`): a commercial beacon within `HeardMeters` of either end relays it in its `RelaySeconds`; a gate with none waits for whoever goes through (`SectorMap.CourierSeconds`), so sectors without beacons are dark. A message goes after a ship that has moved on; nothing gets in or out of a gate's tunnel; a ship lost stays on the list, and can be told things nobody hears, until word comes.
- **FLEET** (software/fleet/fleet.c) is one program for two computers: an application of the ship's desktop, and what a station's fleet terminal boots (disks/fleet.img). Both have a fleet card (`FleetDevice`, slot 21), a client of `FleetDesk` on the host, so a guest's works the same. The terminal (`StationTerminal`) works any `IStationCard` among its children, as it does the registry's.
- **The pilot's software.** From the fleet terminal a pilot gives the crews a copy of their own ship's diskette: `CrewDisk` keeps the files that differ from the factory's, and a ship of theirs shown near a player boots the factory's with those on it. A guest's goes to the host in parts. It counts where a ship really flies: out of sight only the crew's skills do.

`tests/staff_test` and `tests/fleet_test` (records), `tests/staff_kiosk_test` and `tests/fleet_terminal_test` (the game's own scene), `tests/session_people_test` and `tests/session_pad_test` (guests).

Not built yet: a share of the profits for those who trade, other orders (go to a point, patrol, attack, come back now), and fighters that escort their employer.

### Escape pods

`Escapes` has the rules, for a ship on a record and for one on none (a player's big ship, `ShipCrew`). When the hull gives way (docs/ships.md, "Escape pods"), those who can get to a bay with a free seat before the ship breaks up are off it; the rest die with it.

- **The pod** is a cargo ship's record of its own, of the same owner (`ShipModel.Pod`, ids `pod-N`). It is `Boarding`, drifting with the wreck, until they are in, and then makes for the nearest station that lets them in, asks for a pad and lands as any ship does. It can be met and shot down, and then who is in it is dead. Nobody sells a pod, and it counts for nothing in a fleet.
- **Ashore.** The pod is done with once down. A pilot's employees are still employed, and wait there for a ship; a company settles with its people, who look for work; a person who lost the ship they lived by orders another if they have the money, and else looks for work, and someone new comes to live as they did. A bounty on somebody is not collected by destroying a ship they got away from.
- **A player** gets in at a hatch (`PodHatch`); the owner of the universe says whether the pod is still there. From then on their ship is the pod (`ShipRecord.Escaped` keeps the hull of the one they lost) until a station takes them in: the insurer has a ship like theirs on the pad, with its weapons, and with the diskette they had, not the last copy they sent. What was in the hold is lost. Lost in the pod too, they come back as anyone who loses their ship.
- **What it costs** (`InsuranceRules`, assets/insurance/rules.tres, on the sector map). Rescued, the pilot pays `Rescue` credits for the new ship; in from a pod, `AfterPod`, far less. It never takes more than `MostShare` of what they have, and the free courtesy ship is replaced for nothing.

## Stores

What a ship on a record fires is counted (`CargoShipRecord.Spent`, through `Universe.Fired`): missiles, chaff and flares. Shown again it comes with what it hadn't used (`LauncherDevice.Used`, `DispenserDevice.Used`), and landing where they are sold it buys them back, from whoever sells them and with `ShipModel.FuelMoneyShare` of its owner's money at most: so what fights feeds the arms makers. What police fire comes out of their station's own stock (`ShipBody.Base`).

## Repairs

Mending a hull takes metals and electronics (`ShipSpec.RepairMetals`, `RepairElectronics`, for a whole hull), from the market of the station, at its prices: all of it or none. A pilot does it at the kiosk, docked; a ship on a record when it lands (`CargoShipRecord.Hull`, kept while it is shown), with what its owner can spare.

## Fuel

Flying on the engine costs nothing. The cruise generator burns hydrogen (`GeneratorSpec.FuelPerHour`) from the ship's tank (`ShipSpec.FuelTank`, none: a ship that needs no fuel), the same for everyone. With the tank dry it drops out and won't start: a ship flies on on its engine, slowly. A pilot fills up at a market's kiosk, docked; a ship on a record takes on what its way needs and a little more (`ShipModel.FuelMargin`), spending no more than `FuelMoneyShare` of its owner's money, and burns it. Without enough it sets out all the same on its engine (`CargoShipRecord.Dry`): slowly, as any ship with a dry tank, but what it carries gets there, so a shortage can't stop the chain that makes the fuel. `economy_test` watches that with the free people in it. A player's fuel is in their ship's record; a guest's machine tells the host what it burnt. The hold's registers show the tank.

## Stillwater

`scenes/sectors/sector_04.tscn`. The veil lies thick there (`Still`, a `MediumMass` round the belt), so cruise is slow
and long, which is where a freighter is easiest to catch. Two ways in: the Gate Authority's (Gate5 to Gate6), with a
toll of its own (`laws_gate_far.tres`), and Red Maw's, through Redhold (Gate7 to Gate8). Everything with a field coil
in it hangs on this one place: a blockade here ends up as ships no yard can finish.

## Markets

A station's market (`StationMarket`, beside its radio in the station's scene) deals in the goods listed on it
(`MarketGood`: the good, the stock the market wants, tonnes an hour it makes or uses up). The rules are `Market`'s:
stock moves with universe time between none and three times what the market wants; a tonne's price is the good's base
price at the wanted stock, dearer as it runs short and cheaper as it piles up (square root, between half and three
times the base); each tonne traded moves the price; a pilot sells at 90% of the price of the tonne added, so buying and
selling back always loses. Goods are resources in `assets/goods` (their id is the file's name) listed in
`assets/goods/catalog.tres`.

Pilots trade docked at the station, on foot at the market's kiosk in the hangar (`StationKiosk` +
`MarketWindow`); the lockers' kiosk beside it opens the locker (`StationLockers` + `LockerWindow`). Later trading moves
to a market zone inside the station and refits to a hangar of their own.

A pilot is present at a station when their ship is docked there or inside one of its hangars, or when they are on
foot there. The market and the lockers both check this. The host's universe knows where each pilot is on foot: the
local player's walker, or a guest's as the guest's machine reports it in the walker states (`Universe.OnFootAt`).

In the first sector are Miltec - Alpha (machinery, hydrogen, electronics and arms), Quartz (chips), the CucsiCorp Works
(computers) and Tritone (display cards, optics). A gate away, Kestrel (a small station with three hangars: mines and
smelts ore into iron and metals, mines silicon and copper), the Drydock (a big one: water, food, medicines, and the
shipyard), the Halvorsen-Kessler Works and the Ostrander Field Works. Redhold is a gate further. Stillwater, the last
sector, has the Lode, a small mining station on the only veilite there is. Stations were at work before any pilot
came (`Market.HoursBeforeStart`) and go on working unvisited, so prices differ from a new universe's first minute.

**The first chain: ore into iron into missiles.** Kestrel mines ore and smelts iron; the first station's market buys it,
uses a little itself, and its factory makes missiles of it and of electronics, which it makes of Quartz's chips and of copper. Quartz
makes its chips of Kestrel's silicon and copper (`StationMarket.Outfits`, an `OutfitLine` per model with the
stock wanted; the factory is a `FactoryLine`, see Recipes below). The factory rests with the stock full and stops with no iron.
The price (`Outfit.Price`, on the model's spec) moves with the stock as a good's does. Commodities are traded at the market's kiosk,
in tonnes, into the hold; missiles at the **arms kiosk** (`scenes/stations/props/arms_kiosk.tscn`, `ArmsWindow`), by
the piece, straight onto the ship. Docked only; Kestrel's dealer has nothing to sell.

Chaff, flares and the cannon's rounds go the same way: the first station's factory makes them of its own metals
(`ChaffSpec`, `FlareSpec` and `AmmoSpec` are outfits, like `MissileSpec`), and its dealer sells them straight into the
ship: chaff and flares by the piece into the dispenser, rounds by the box (`Outfit.Lot`) into the turret's magazine.
The laser needs none: it costs power and heat instead.

A player's missiles, chaff and flares are in their record (`ShipRecord.Magazine`, by model; a model not listed has
what the hull gives: `ShipSpec.MissileRack` missiles of each of its `FactoryMissiles`, on the rails of its pylons, the chaff and flares of the dispenser it comes
with, `ShipSpec.Dispenser`, and the rounds of the magazine of the turret it has fitted; so a new ship comes loaded). Docking brings none of them back: the insurer's new ship is
the only free load. In a session the host owns the record: a guest asks through it (topic `arms`) and the host counts a
guest's launch when its missile appears there, its chaff and flares when their drops arrive, and its cannon rounds
when their fire events do (the record goes back to the guest at most twice a second).

**Recipes.** What anything is made of is a `Recipe` (a .tres in assets/recipes, for goods and outfits alike): what one
run makes, and a list of components with amounts. Adding a component to a recipe is one edit, and it holds at every
station that makes the thing. How fast a station runs it is a `FactoryLine` in its market's `Factories`. A factory
stops without its inputs and rests while the market has all it wants of what it makes, so a chain runs itself: no ore,
no iron; no iron, no missiles. A recipe with no inputs is a mine's, the only way anything comes into being. What a
station's people use up is `MarketGood.Uses`. Stations work in steps of at most an hour (`Market.Advance`), so what one
factory makes reaches the next in time. To add a good: a .tres in assets/goods, in catalog.tres, a line in the markets
that deal in it, and a recipe with a factory where it is made.

**Miners.** A `ShipSpawner` by Kestrel's belt keeps two miners (scenes/ships/ai_miner.tscn: the AI fighter, `Peaceful`,
lasers only) at work: a `MinerJob` flies to a rock, stops off it and fires its ordinary laser, cutting
`TonnesPerCycle` every `CycleSeconds` while the pulses reach the rock, then takes a full hold to the nearest station
that deals in the ore (`StationMarket.Deliver`). A stand-in until mining is a loop of its own; players can't mine yet,
and miners work only while the sector runs. They come from a spawner so that they work in a session: the host brings
them in and guests see them (ai_miner.tscn is one of `SessionNode.Spawnables`). `tests/miner_test`.

Lasers, turrets and missile pylons (`LaserSpec`, `TurretSpec`, `PylonSpec`, outfits too) are pieces for hardpoints: the first station's factory
makes them of metals, slowly, and the dealer sells them into the pilot's **locker at that station** (and buys a
spare one back from that locker, as the market buys a tonne)
(`ItemRecord.Piece`, Data = the model's resource path), not onto the ship. The kiosk's **Fitting** tab fits them
(`FittingDesk`, topic `fitting`, served by the station's market on the host): with the ship docked there, a piece taken
off a hardpoint goes to the locker, a piece fitted from the locker takes the hardpoint's place (what was on it goes to
the locker). A hardpoint takes a piece of its size or smaller and of the kinds it accepts; a ship has one turret. The
pilot's record keeps the fit (`ShipRecord.Fittings`), `PilotShip` mounts it and restarts the ship's computer, so
FIRECTL finds the weapons it has now. The tab shows the ship's exterior turning on a stand (`ShipSpec.Exterior`,
`TurnTable`; drag to turn it), and a piece fitted appears there in a puff of dust (`scenes/fx/fit_puff.tscn`). This
is for now: a retrofit hangar with the ship in it comes later.

Three places hold a pilot's things, apart: what they carry on them (`PilotRecord.Items`), their locker at each station
(`StationRecord.Lockers`), and their ship (`ShipRecord`: the hold's cargo and the magazine), which goes when it blows
up.

**Measuring the balance:** `tests/trade_balance_test.tscn` reads the goods, markets, hulls, generator, tolls and
distances from the game's data and prints what trading pays: prices at both ends, the best run as the universe ages,
careers against hours played. Change the data and run it again; the targets it fails on are constants at the top of
`tests/TradeBalanceTest.cs`. `tests/trade_run_test.tscn` is one run in the real game, from dock to dock.

## The law

Each station keeps a record of what it holds against each pilot (`CrimeRecord`, its jurisdiction; factions later),
with `Justice`'s rules; `StationSecurity` writes it from what it sees ships do in its zone:

| What | Cost | What follows |
|---|---|---|
| Speeding | a fine (200) | none: dock, trade and pay as anyone |
| Firing on after the warning | a fine (500) | the police engage, until the ship is out of the zone a while |
| Damaging a ship that did nothing | a bounty (1,000) | engaged; docked, held on the pad until the bounty is paid |
| Destroying one | a bounty (5,000) and infamy (2) | engaged; while infamy is 1 or more: docking refused and attacked on sight |
| Stolen goods found aboard | a fine (200 a tonne, each tonne once) | none; with its radio off: engaged |

- Money owed never goes away by itself. Infamy wears off at 0.5 an hour of the pilot's **played** time, and paying
  doesn't take it away.
- Only a ship the station can tell is put on a pilot's record: one with its radio on. With the radio off it can't be
  told; it is still engaged for what it does, and for stolen goods found aboard.
- **Cargo scans.** A ship in the zone for `ScanAfterSeconds` (10) and not read in the last `RescanSeconds` (600) is looked
  over by the police, as a pirate looks a prey over: a police ship launches, comes within about a kilometre, locks it
  and keeps the lock for as long as its scanner takes (CS-1: 15 s); the ship is told it is being scanned. Nothing
  makes a reading certain: whatever breaks the lock (a jammer, chaff, the station between them, distance) starts it
  over, a ship out of the zone is no longer looked for, and a ship cleared to dock here (on its way in) or docked is not looked at. A free person
  caught with loot gets a price on their head with the station's owner. Stations whose owner fences stolen goods
  read nobody's hold.
- Two ways out for a pilot who can't dock: **slip in** (radio off, through a door opened for someone else, onto any
  floor of a hangar) and pay at the market at face value; or a disreputable **factor** at another station
  (`StationMarket.Factor`: only at Redhold, Red Maw's base) settles the debt for half as much again; the station owed gets its due and
  what the factor asks on top goes to the factor's station, to its owner.
- **Slipping in.** Each hangar has a watch at its mouth (`HangarWatch`, `scenes/stations/props/hangar_watch.tscn`):
  an approach radar (a `RadarEmitter`, heard on warning receivers as "A") and a heat camera, looking out in a 60 degree
  cone. Ships it can tell (radio on, the station's police) are traffic. A ship it can't tell, seen by either as a thing
  of its own, is noticed: the hangar shuts (`StationRadio.LockedDown`) and the zone is told, until it has been gone a
  while; going in all the same, it is hostile. Turning its radio on, it is told, and no longer unknown. Ways in unseen, all physical: keep out of the cone (along the hull to
  the mouth, which is at its edge), be too small, far, jammed or cold to see (the camera sees a fighter's idle hull
  to about 600 m), or keep right behind a ship it knows, inside its radar cell (30 m, the beam, 10 m/s) and its heat
  blob (1.5 degrees). The door must still be open: someone else's. Inside, a pad nobody is cleared to takes any ship
  sitting right on it (`LandingPad.Stowaway`; the clamps don't ask), the station counts it docked (`DockedHere`: it
  may trade) and gives that pad to nobody; pushing up hard (`BreakFreeThrust`) the clamps let it go, and it waits for
  a door to open to get out.
- **False callsigns.** A station's registry (`StationRegistry`, beside its radio) is kept on terminals in its big
  hangars (`scenes/stations/props/registry_terminal.tscn`, `StationTerminal`): each one a pc86 of its own booting its
  diskette (disks/terminal.img: COS and REGISTRY.COM, software/registry/registry.c), linked to the station by its
  registry card (`RegistryDevice`, bus slot 0). A walker uses it as a pilot types on the ship's computer: the view
  frames its screen, the keys go to its keyboard, a right click leaves. It shows the station's real traffic logbook
  (`StationRecord.Logbook`, `Registries.Log`: every docking, a pilot's or a cargo ship's, under the callsign it gave).
  Alt+F10 opens the service session, behind a service key of `KeyLength` hex digits (`Registries.Key`, new after each
  write). A wrong key says how long the check took, and the program compares a digit at a time, so each matching
  digit takes longer (about 340 us a digit, under half of that of noise): a timing attack finds the key from the times
  alone. In the session the registry's core (`Registries.Core`) is a hex dump: the signatures of the ships the station
  knows (its logbook first, then others) as 32-byte records ("RG", flag 01, class, callsign, signature, checksum)
  among deleted ones (flag E5), half overwritten ones and noise. C carves the record at the cursor's row; W writes what
  was carved to the hold of the pilot's ship in one of the station's hangars as registry data
  (`assets/goods/registry_data.tres`, `Good.Illegal`: police scans fine it, `IllegalFinePerTonne`), a tonne for every
  `RecordsPerTonne` signatures, the core holding `MaxTonnes` of them (tighter security, more). In lore the pilot steals
  the signatures of those callsigns; in play it is a good, and the pirate base makes callsigns of its own from it.
  The station's intrusion watch (kept on the owner of the universe, per pilot) counts every second of a session,
  every wrong key and every bad carve (`TracePerSecond`, `TracePerFailure`, `TracePerBadRecord`) and forgets slowly
  while none is open (`TraceForgetPerSecond`). At `TraceLimit` the session is traced: closed with nothing written, the
  service locked for the pilot for `FreshHours`, and the station acts on the ship: a false callsign is found out, a
  ship that tells who it is gets `TheftBounty`, one that doesn't is noticed by its hangar's watch (`HangarWatch.Notice`:
  the hangar shuts, and a ship that is inside it is hostile). A copy is new only `FreshHours` after the pilot's last
  write. Out of sight, free people get theirs by `Registries.Copy` (between `MinTonnes` and `MaxTonnes`).
  Redhold buys it and makes false callsigns of it (`CallsignSpec`, assets/outfits/callsign.tres, a recipe like any:
  price and stock go by the market's rules) and sells SPOOF (`SoftwareSpec`, a program on a diskette): both are things
  the pilot carries (`Outfit.Carried`, `Market.BuyCarried`/`SellCarried`), bought and sold back like any. Each callsign
  sold is new and on record as false (`UniverseState.Forged`: dockings left, burned). Clicking drive B: in the cockpit (or the
  Diskette key, Insert) puts a carried diskette in it (`DiskDrive`, scenes/controls/drives/disk_drive.tscn); COPY B:SPOOF.COM A: puts the program on the ship for good; SPOOF asks
  for a callsign and has the radio send it (radio version 4, `RadioDevice.Sending`). A station takes a false callsign
  as a ship of its own, with its own record (`Universe.IdentityOf`, `StationSecurity.Jurisdiction`), a docking less on
  it per clearance; it turns away a callsign on nobody's record or with none left. Found out (a police scan reads
  the hull, or at a station with tight security, `StationSecurity.RegistrationRange`, the hangar's watch reads it at
  the door): burned everywhere, the ship hostile, its pilot with `ForgeryBounty`. So: slipping in is free but takes
  skill and an open door; a false callsign docks as anyone does but costs money and dockings, and a scan before the
  pad ends it; at a tight station only slipping in works.
  Free people do the same by the same rules (`Registries`, `CargoShips.Disguise/Admits/Heist/Slip`, `People.BuyCallsign/Heist/Slip`): a
  shady one (`Personality.Shadiness` at least the fences') buys a false callsign at a fence and docks as someone else at a
  lawful station whose registry has something new for them (or where they are wanted). With no callsign that passes
  they slip in unseen, as a pilot can: `StationBook.Slip` finds a way in that none of the station's hangar watches
  sees (`StationBook.Watch`, read from each `HangarWatch`: its cone and reach), out beyond every watch's reach, along the
  hull (`HullClearance` out) to beside a mouth (`HugMeters`), and across the front of the mouth under its own watch.
  The ship flies it with its radio off (`CargoShipRecord.SlipDock`, `SlipOut`, `Stowed`: `Unseen`), waits beside the
  mouth until the door opens for someone else (`CargoShips.DoorOpen`: the real door where the sector is loaded, else
  a ship of the records cleared through it), and goes onto a free pad nobody cleared it to; the logbook never has it.
  It leaves the same way when the door opens again. Waiting longer than `Personality.LurkHours` it goes elsewhere; seen
  on the way (by the real watches where it is shown, `CargoView`; by `StationBook.Unseen` on its last legs out of
  sight), it turns away and keeps away from there for `Personality.SpottedHours` (`PersonRecord.Spotted`). On the
  pad, docked as someone else or slipped in, the crew works the terminal: they don't play its keys, so whether the
  intrusion watch traces them is the one throw of the dice (`StationRegistry.CrewTraceChance`). Not traced, the
  registry goes into their loot and the callsign still passes; traced, the station acts as on a pilot
  (`StationRegistry.Caught`, or `CargoShips.Traced` out of sight): a false callsign found out (burned, `ForgeryBounty`
  on the person), one that says who it is `TheftBounty`, one that doesn't noticed by the hangar's watch and hostile
  where it is shown, nobody anyone can name out of sight. They take the loot to the nearest fence. A shown ship sends
  its crew's callsign (`CargoShipRecord.Sending`), so a police scan finds them out as it would a pilot.
- A wanted pilot with no money **surrenders**: the cargo is seized (the market buys it), and if that isn't enough the
  ship is impounded on the pad, kept free until paid; the insurer gives a free **courtesy ship**
  (`assets/ship/hulls/hull_courtesy.tres`: a small hold, old green monochrome screens) to earn it back. Paying it all at
  that station releases the ship (`PilotShip` puts the scene's ship back to the hull the record says).

## What actors know

Nobody reads a far station's stock. Pilots and organisations (`IAccount.Known`) keep a dated `StationNews` for each
station they have heard of (`scripts/World/MarketNews.cs`); newer news replaces older, never the other way round.

- **Seeing it:** a cargo ship's crew sees the market where it lands, and a pilot at a market kiosk learns that market.
- **Telling it:** a crew keeps what it saw and heard (`CargoShipRecord.News`) and tells its owner when the ship lands at
  one of the owner's own stations (`CargoShips.Deliver`); news travels no faster than ships. A person flying their own ship
  knows it at once.
- **A commercial beacon** (`CommercialBeacon`, `scenes/beacons/commercial_beacon.tscn`, kind `B` on the radio) reports the
  stations within `ReachJumps` gates, as they are then. A pilot asks it within radio reach (`RadioRequest.News`; a
  guest's request goes to the host like docking). A cargo ship passing within `HeardMeters` keeps what it heard for its owner.
- **Scouts** (`ShipModel.Scout`) carry nothing and only look. A home's partners are the stations of other owners that
  make a good it uses or use a good it makes, that let its owner in and have a pad for the scout (`CargoShips.Partners`).
  A scout at home goes to the partner its owner knows least freshly, once that news is half as old as `NewsHours`; from
  there it goes on to the next such partner if what it would bring home would still be good by then, else home
  (`CargoShips.Scout`); it pays tolls and keeps off ways its owner fears like any other ship. An owner runs as many as
  a round of all its partners, nearest next, needs against half of `NewsHours` (`CargoShips.Round`), no more than the
  fleet line's `Count`, and none more while its money times its `Ambition` is under twice the scout's `BuildFee`.
- **Deciding:** `CargoShips.Plan` uses the owner's news for other owners' stations, and the truth only for its own.
  News older than `ShipModel.NewsHours` counts as none. `CargoShips.Load` checks the real price on arrival.

Shipyards still buy a ship's fitting from whoever has it without news: that is a purchase order, not yet a decision
made on what the buyer knows.

## Contracts

Work offered on a station's contract board (`ContractRecord`, `UniverseState.Contracts`; `Contracts` runs it on the
universe's owner, guests ask through the topic `contracts`). The same rules for every giver and every taker:

- **The giver pays.** A contract's reward is set aside from the giver's money when it is posted (`Escrow`): paid to
  the taker when it is done, back to the giver when the offer runs out or the work fails. A giver without the money
  posts nothing.
- **Taken where it is offered.** A pilot present at the station (docked, in its hangar or walking in it) takes an offer
  at its contracts terminal (`scenes/stations/props/contract_kiosk.tscn`, in every hangar, `ContractWindow`). An offer
  is for anyone, or for one actor only (`For`): story steps are.
- **Done is what happened.** Kinds: `deliver` (bring tonnes of a good of one's own and hand them over at the station),
  `haul` (collect the giver's cargo at one station, the giver buying it at that market, and hand it over at another;
  aboard it is consigned, `ShipRecord.Consigned`: not the taker's to sell, and it spills as stolen pods), `visit` (be
  at a place in a sector; the universe looks once a second), `recover` (scoop the giver's lost cargo out of space and
  hand it over: pods whose owner is the giver, scooped by the taker, are consigned instead of stolen,
  `Contracts.Scooped`; anyone else scooping them steals them), `report` (tell the giver at its terminal what was found
  out: the pilot types it, case, spaces and dashes don't matter; or, with `AnswerLog`, the hangar and pad of any
  docking a station's logbook shows under the callsign `Answer` names, typed as two numbers), `hunt` (a price on
  `Target`'s head: the reward goes on it as the giver's bounty, nothing set aside; whoever destroys them is paid by
  `Reactions.Collect`, and `Contracts.Killed` marks the hunt done for the actor it was meant for if it was them,
  `missed` for everyone else, as it is if the quarry dies some other way), `give` (hand the giver a thing one carries,
  `Gives`, at its terminal: `Contracts.Present`). Handed-over cargo goes into the station's stock, its owner paying the
  giver for it if it is someone else.
- **Failing.** Running past `Allowed` once taken, losing a haul's cargo, or giving it up: the giver has its money back and
  remembers (`Memories`, `Contracts.LetMeDown`); consigned cargo left aboard is the taker's now, stolen. A giver who feels
  badly enough about someone (`ContractRules.RefuseBelow`) offers them nothing. Done work is remembered the other way.
- **Stations ask.** A station short of a good it uses (stock below `ContractRules.AskBelow` of what it wants) posts a
  delivery for what it lacks, up to `MostTonnes`, paying its own market's price and `Premium` over, while its owner's
  boards hold no more than `MoneyShare` of its money (`assets/contracts/rules.tres`, on the sector map).
- **Bounties** are the owners' prices on heads (`OrganisationRecord.Bounties`, "What owners do about damage"): paid to
  whoever destroys the ship, contract or not. Every price of at least `ContractRules.LeastBounty` is on the boards of
  the owner's stations as a `hunt` anyone may take ("Wanted: name", `Contracts.Wanted`, run with the board's work), at
  the price offered now; the quarry isn't offered their own. Taking one leaves it on the board for others: the taker
  gets a copy (`Notice` = the board's), kept in their journal with where the quarry was last seen. When the quarry is
  destroyed the killer's copy is done, everyone else's missed, and the notice goes; a price paid off or taken back takes
  it off the board and out of every hand. Given up, a hunt lets nobody down. A story's own hunt is shown instead of the
  board's to its pilot.
- **Free people take work too**, from the board of the station they are docked at, by the same rules: a trader (or a
  hunter with nobody to hunt) takes a delivery that pays more than its goods cost where it last heard they are sold, with
  the tolls and fuel both ways, if the trip takes no more than `People.DeliveryTimeShare` of the time allowed; it
  fetches them (`CargoShipRecord.Contract`) and hands them over on coming back (`Contracts.Supply`, the rest sold at the
  market), or gives it up if it came back short (the giver remembers). A free hunter takes the hunt for the quarry it
  goes after (`People.Plan`), and drops it if it goes after someone else.

### Story chains

`StoryChain` resources (`assets/story`, listed on the sector map's `Story`) are told by contracts: each `StoryStep` is a
contract offered to one pilot at its station, paid by its giver like any other, posted once the step before is done
(`PilotRecord.Story`). A story step that goes wrong (late, cargo lost, given up) goes back on the pilot's board: the story
waits for them. Each step has a `Lead`, shown when it is offered (where to get it), and a `Guide`, shown once it is taken
(how to do it).

A chain's `Facts` are settled for each pilot the first time a step names them (`{name}` in its texts) and kept in
`PilotRecord.Facts`, so a step offered again says the same: `callsign:<owner>` one of that owner's freighters (chosen by
the pilot's id, never by dice), `new:<seed>` a callsign nobody flies.

A chain's `Roles` (`StoryRole`) are people the story needs out there for each pilot: free people like any other
(`People.Make`, of the role's own `PeopleLine`, line -1 so the population never replaces them), made when a step from
`FromStep` to `ToStep` is the pilot's next, and made again while those steps last if they die (but not while a hunt for
them is on the board: their death ends it). While the role lasts they fly as `PosesAs` (a false callsign, kept usable
in `UniverseState.Forged`) and keep coming back to `Haunt` at least every `HauntHours` (`PersonRecord.Haunt/HauntAs`,
`People.Plan`, and `CargoShips.Disguise` sends that callsign there), so the station's logbook shows them, and a hunter
knows where to wait. Texts name a role as `{name}`, their full name; a hunt step's `Target` is the role's name. After
the role, they live on as anyone of their kind.

A step's `Alternatives` are other offers of the same step, each with its own giver and terms, posted with it: doing
one withdraws the others (`withdrawn`, money back to their givers). A step's `Spites` names an owner who remembers the
pilot badly for doing it (`SpiteFeeling`, `Contracts.SoldUsOut`).

"Borrowed Signature" (GDD 9.1): a haul, the wreck, the black box, Drydock's report from Alpha's logbook, the hunt for
the pirate who flies as the Drydock freighter (role `pirate`, from Redhold, haunting Alpha from the second step), and
the black box handed to Miltec at Alpha or sold to Red Maw at Redhold.

**Sites.** A step with a `Wreck` puts a wreck at its place while it is taken and its sector is loaded (`StorySites`
in main, on the universe's owner; `scenes/space/freighter_wreck.tscn`, a spawnable): its `DistressBeacon` sends the
wreck's callsign far (150 km), so COMMS lists it as a ship and a course can be set for it; the wreck itself is solid
(the freighter's boxes) and a cold radar echo as big as the freighter's (`WreckEcho`, no heat, no wake), so radars find
it only near, as they would the ship; the giver's cargo still out
there drifts round it in pods (`CargoPod.Site`, they last until taken), and the thing to find (`Item`, a diskette with
files, `ItemRecord.Files`, written on a blank diskette when it goes into drive B:) in a pod of its own while the taker
hasn't it. A step's `OpenedBy` and `OpenedPods` leave that many pods of 1 t the owner named has opened and sealed
again (`CargoPod.Seal`): their cargo is stolen. Pods are small radar echoes (`CargoPod`, 1.5 m²), so a pilot can lock
one and read it with the cargo scanner: `Universe.Scan` gives the seal (`Universe.SealOf`, the owner's name, at most 8
characters), the good and the tonnes, and whether they are stolen. Nothing of a site is saved but the contract: made again it is as the contract says; when nobody is on the
step any more it goes.

### The journal and the guide

The universe's owner keeps each pilot's journal (`PilotRecord.Journal`, rebuilt when their contracts change and sent
with their record). The game menu's Journal page lists it; the guide window (`GuideWindow`, in main) shows the help of a
step not read yet at the side of the screen while the game goes on, and the guide key (F1) says it was read
(`PilotRecord.GuidesRead`) or shows the newest again.

The first chain is "Borrowed Signature" (GDD 9.1), all six steps. Free traders take deliveries and free hunters take
the wanted notices (above). Not yet: escort contracts, contracts given by people in person.

## What owners do about damage

`CargoView` tells a ship's owner when it is hit (at most every `MaydayEverySeconds`) or lost: `Reactions.Happened` keeps an
`Incident` on the `OrganisationRecord` and adds to `Bounties` (pilot id to credits) if a pilot did it.
`CargoShips.Plan` leaves out sellers on a way the owner fears (`Reactions.Avoids`). `Reactions.Collect` pays a bounty
when one pilot destroys another. Pilots who own ships get none of this: they decide for themselves.

A ship on a record can leave it and come back: `CargoShipRecord.Loose` is a real ship flown by its pilot, and
`CargoShips.Resume` puts it back on a way from a point in space (`StationBook.Origin`). `IEngagement` says whom a
fighter may fight: a station's security or an `EscortDuty`.

