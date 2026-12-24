using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Xpace.Computer;
using Xpace.Space;
using Xpace.World;

namespace Xpace.Tests;

/// <summary>
/// People who work for others, on the records alone, with the game's own map and people:
///
///   - every station has some looking for work; what they ask follows their skills and what they think of who asks;
///   - a pilot hires one, who is paid by the hour; unpaid past their patience they walk out, remember, and won't be back;
///   - a company's pilot who isn't paid walks out too: the ship stays where it is until someone signs on, and nobody
///     does with an owner who has no money;
///   - a pilot has a ship built, puts an employee aboard and has them trade: it earns, never touching what the pilot
///     keeps back; they go where they are told; the pilot hears of a ship lost;
///   - the pilot's own diskette, given to the crews, is what their ships boot, and no one else's;
///   - all of it is kept on disk.
///
/// Run: Godot --headless --path . res://tests/staff_test.tscn
/// Exits with 0 if every check passed.
/// </summary>
public partial class StaffTest : Node
{
    private int _failures;
    private UniverseState _state = new();
    private StationBook _book;
    private PopulationSpec _population;
    private PilotRecord _pilot;
    private string _owner;

    private CrewSpec Crew => _population.Crew;

    private IAccount Account(string owner) => string.IsNullOrEmpty(owner) ? null
        : owner.StartsWith(PilotRecord.OwnerPrefix) ? _state.Pilot(owner[PilotRecord.OwnerPrefix.Length..])
        : owner.StartsWith(PersonRecord.OwnerPrefix) ? _state.People.GetValueOrDefault(owner)
        : _state.Organisation(owner, () => new OrganisationRecord { Id = owner, Name = owner, Credits = OrganisationCatalog.Find(owner)?.StartingCredits ?? 0 });

    private void Run(double hours)
    {
        for (double t = 0; t < hours * 3600; t += 30)
        {
            _state.Clock += 30;
            CargoShips.Tick(_state, _book, Account);
        }
    }

    private StaffView Ask(string station, string what, string person = "", string ship = "", bool present = true) =>
        StaffDesk.Serve(_state, _book, Crew, Account, _pilot, new StaffRequest { Station = station, Do = what, Person = person, Ship = ship }, present, id => id, () => { });

    // The pilot is at the station, its sector's radio with them
    private FleetView Tell(string station, string what, string person = "", string ship = "", string orders = "", string to = "", long credits = 0, bool present = true)
    {
        FleetNet.Of(_state, _pilot.Id).Sector = _book.Find(station).Sector;
        return FleetDesk.Serve(_state, _book, Account, _pilot, new FleetRequest { Station = station, Do = what, Person = person, Ship = ship, Orders = orders, To = to, Credits = credits }, present, id => id, id => id, () => { });
    }

    public override void _Ready()
    {
        _population = GD.Load<PopulationSpec>("res://assets/people/population.tres");
        _book = StationBook.Read(GD.Load<SectorMap>("res://assets/sectors/map.tres"));
        CargoShips.Population = _population;
        foreach (Personality nature in Crew.Personalities)
            nature.PatienceHours = 3;                   // a day of it would only make the test long
        CargoShips.Muster(_state, _book, Account);
        People.Muster(_state, _population, _book, Account);
        _pilot = _state.Pilot("ace", "Ace");
        _owner = PilotRecord.OwnerPrefix + _pilot.Id;
        CargoShips.Tick(_state, _book, Account);

        Hiring();
        Company();
        Ships();
        Diskette();
        Kept();
        CargoShips.Population = null;
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private void Hiring()
    {
        Check($"every station has {Crew.Candidates} looking for work", _book.Stations.All(s => Staff.Candidates(_state, s.Id).Count() == Crew.Candidates));
        PersonRecord[] here = Staff.Candidates(_state, "ALPHA").ToArray();
        Check($"the better ask more ({string.Join(", ", here.Select(p => $"{Crews.Skilled(p):0.00} {Staff.Worth(p, Crew)}"))})",
              Staff.Worth(here[0], Crew) > Staff.Worth(here[^1], Crew));
        var ordinary = new PersonRecord();
        Check($"an ordinary one {Staff.Worth(ordinary, Crew)}", Staff.Worth(ordinary, Crew) == (long)Crew.WagePerHour);

        PersonRecord one = here[0];
        long wage = Staff.Asks(one, _owner, Crew, _state.Clock);
        _pilot.Credits = 10;
        Check($"nobody signs on with someone who can't pay ({Ask("ALPHA", StaffRequest.Hire, one.Id).Message})", one.Employer == "");
        _pilot.Credits = 10_000;
        Ask("ALPHA", StaffRequest.Hire, one.Id, present: false);
        Check("nor with someone who isn't there", one.Employer == "");
        StaffView view = Ask("ALPHA", StaffRequest.Hire, one.Id);
        Check($"hired ({view.Message})", one.Employer == _owner && one.Wage == wage && Tell("ALPHA", FleetRequest.Look).People.Any(p => p.Id == one.Id && p.Here) && view.Candidates.All(p => p.Id != one.Id));
        Run(5);
        Check($"five hours' pay ({10_000 - _pilot.Credits} of {wage * 5})", Math.Abs(10_000 - _pilot.Credits - wage * 5) <= wage * 0.1 + 5 && one.Credits == 10_000 - _pilot.Credits);
        Run(Crew.ReplaceHours);
        Check("someone else came looking for work", Staff.Candidates(_state, "ALPHA").Count() == Crew.Candidates);

        _pilot.Credits = 0;
        double patience = one.Personality?.PatienceHours ?? 24;
        Run(patience - 1);
        Check("unpaid, they hold out a while", one.Employer == _owner && one.Owed > 0);
        Run(3);
        Check($"then walk out ({_pilot.Notices.LastOrDefault()?.Text})", one.Employer == "" && _pilot.Notices.Count > 0);
        _pilot.Credits = 100_000;
        Check("and won't work for them again", Staff.Asks(one, _owner, Crew, _state.Clock) < 0 && Staff.Asks(one, "miltec", Crew, _state.Clock) > 0);

        PersonRecord two = Staff.Candidates(_state, "ALPHA").First(p => p != one);
        long before = Staff.Asks(two, _owner, Crew, _state.Clock);
        Ask("ALPHA", StaffRequest.Hire, two.Id);
        Run(0.5);
        Tell("ALPHA", FleetRequest.Dismiss, two.Id);
        Check($"let go and paid up, they think well of it: {before} an hour before, {Staff.Asks(two, _owner, Crew, _state.Clock)} now", two.Employer == "" && two.Credits > 0 && Staff.Asks(two, _owner, Crew, _state.Clock) < before);
        foreach (string skill in two.Skills.Keys.ToList())
            two.Skills[skill] = 1;
        Ask("ALPHA", StaffRequest.Hire, two.Id);
        two.Wage = 10;
        Run(1.1);
        Check($"one who is worth more than their pay gets a raise ({two.Wage})", two.Wage > 200);
        Tell("ALPHA", FleetRequest.Dismiss, two.Id);
    }

    private void Company()
    {
        for (int i = 0; i < 40 && !_state.CargoShips.Values.Any(s => s.Owner == "quartz_works" && s.Phase == CargoShipRecord.Parked); i++)
            Run(0.25);                                  // both its ships may be out just now
        CargoShipRecord ship = _state.CargoShips.Values.First(s => s.Owner == "quartz_works" && s.Phase == CargoShipRecord.Parked);
        PersonRecord pilot = _state.People[Crews.At(ship, CrewPost.Pilot)];
        Check($"a company's pilot is paid too ({pilot.Wage} an hour, has {pilot.Credits})", pilot.Wage > 0 && pilot.Credits > 0);
        Check("and its pay counts in what it costs to run", Solvency.Upkeep("quartz_works", _state, _book) > _book.Stations.Where(s => CargoShips.OwnerOf(_state, s) == "quartz_works").Sum(s => s.Upkeep));
        IAccount owner = Account("quartz_works");
        long had = owner.Credits;
        ship.NextLook = 1e12;                           // it stays put meanwhile
        pilot.Owed = 100_000;                           // more than comes in from one moment to the next
        pilot.UnpaidSince = 0;
        owner.Credits = 0;
        CargoShips.Tick(_state, _book, Account);
        owner.Credits = 0;
        CargoShips.Tick(_state, _book, Account);
        Check("unpaid, they walk out, and nobody signs on with an owner who has nothing", pilot.Employer == "" && pilot.Ashore == ship.At && Crews.At(ship, CrewPost.Pilot) == null);
        ship.NextLook = 0;
        for (int i = 0; i < 20; i++)
        {
            owner.Credits = 0;
            _state.Clock += 30;
            CargoShips.Tick(_state, _book, Account);
        }
        Check("with no pilot the ship stays on its pad", ship.Phase == CargoShipRecord.Parked);
        owner.Credits = had;
        CargoShips.Tick(_state, _book, Account);
        Check("with money again someone looking for work there does, and not who walked out",
              Crews.At(ship, CrewPost.Pilot) is string next && next != pilot.Id && _state.People[next].Employer == "quartz_works" && _state.People[next].Ashore == "");
    }

    private void Ships()
    {
        StationBook.Station yard = _book.Stations.First(s => s.Shipyard?.Length > 0);
        StaffView view = Ask(yard.Id, StaffRequest.Look);
        YardLine model = view.Yard.First(y => y.Kind == YardLine.New);
        Check($"the yard at {yard.Id} builds a {model.Name} for {model.Price:N0}, and no escorts or scouts", model.Price > 100_000 && view.Yard.All(y => !y.Name.Contains("Escort") && !y.Name.Contains("Scout")));
        Check("no other station does", Ask("ALPHA", StaffRequest.Look).Yard.All(y => y.Kind != YardLine.New));
        _pilot.Credits = 2_000_000;
        view = Ask(yard.Id, StaffRequest.Build, ship: model.Id);
        Check($"ordered ({view.Yard.FirstOrDefault(y => y.Kind == YardLine.OnOrder)?.About})", _state.ShipOrders.Values.Count(o => o.Owner == _owner && o.Private) == 1);
        foreach (RecipePart part in GD.Load<ShipModel>(model.Id).Recipe.Inputs)
            _state.Station(yard.Id).Stock[Recipe.IdOf(part.Item)] = part.Amount * 3;
        CargoShipRecord ship = null;
        for (int h = 0; h < 60 && ship == null; h++)
        {
            Run(1);
            ship = _state.CargoShips.Values.FirstOrDefault(s => s.Owner == _owner);
        }
        Check($"built and paid ({2_000_000 - _pilot.Credits:N0}; {_pilot.Notices.LastOrDefault()?.Text})", ship != null && _pilot.Credits < 1_850_000);
        if (ship == null)
            return;
        Run(1);
        Check("it waits at the yard with nobody aboard", ship.Phase == CargoShipRecord.Parked && ship.At == yard.Id && ship.Aboard.Count == 0);

        PersonRecord hand = Staff.Candidates(_state, yard.Id).First();
        Ask(yard.Id, StaffRequest.Hire, hand.Id);
        Check($"an employee takes the controls ({Tell(yard.Id, FleetRequest.Assign, hand.Id, ship.Id).Message})", Crews.At(ship, CrewPost.Pilot) == hand.Id && hand.Ashore == "");
        Check("nobody else's ship can be ordered about", Tell(yard.Id, FleetRequest.Order, ship: _state.CargoShips.Values.First(s => s.Owner != _owner).Id, orders: CargoShipRecord.Trade).Message.Contains("yours"));
        _pilot.Credits = 50_000;
        Tell(yard.Id, FleetRequest.KeepBack, credits: 10_000);
        Tell(yard.Id, FleetRequest.Order, ship: ship.Id, orders: CargoShipRecord.Trade);
        long least = long.MaxValue, earned = 0;
        for (int i = 0; i < 120 * 16; i++)
        {
            _state.Clock += 30;
            CargoShips.Tick(_state, _book, Account);
            if (ship.Tonnes == 0)
                earned = ship.Earned;                   // with goods aboard their price is out
            least = Math.Min(least, _pilot.Credits);
        }
        Check($"sixteen hours' trading brought {earned:N0}, {earned / 16:N0} an hour for a pilot who earns {hand.Wage}", earned > 0);
        // Their pay comes out whatever is kept back, their trading never
        Check($"never taking what the pilot keeps back (least in hand {least:N0} of 10,000)", least > 10_000 - hand.Wage * 16);
        double skill = Crews.Skilled(hand);
        Check($"and they learn at it ({skill:0.00})", skill > 0 && hand.Skills["trading"] > 0);

        Tell(yard.Id, FleetRequest.Order, ship: ship.Id, orders: CargoShipRecord.GoTo, to: "ALPHA", present: false);
        for (int h = 0; h < 8 && !(ship.At == "ALPHA" && ship.Phase == CargoShipRecord.Parked && ship.State == CargoShipRecord.Waiting); h++)
            Run(1);
        Check($"told to go to Alpha, it goes and stays ({ship.Phase} at {ship.At})", ship.At == "ALPHA" && ship.Phase == CargoShipRecord.Parked);
        Tell("ALPHA", FleetRequest.Order, ship: ship.Id, orders: CargoShipRecord.Supply, to: "QUARTZ");
        var sold = new HashSet<string>();
        for (int i = 0; i < 120 * 30 && sold.Count < 2 && !(sold.Count == 1 && i > 120 * 10); i++)
        {
            _state.Clock += 30;
            int had = ship.Tonnes;
            CargoShips.Tick(_state, _book, Account);
            if (had > 0 && ship.Tonnes == 0 && ship.Phase == CargoShipRecord.Parked)
                sold.Add(ship.At);
        }
        Check($"told to trade for Quartz, it sells only there ({string.Join(", ", sold)})", sold.Count == 1 && sold.Contains("QUARTZ"));

        Tell("ALPHA", FleetRequest.Order, ship: ship.Id, orders: CargoShipRecord.Hold);
        for (int h = 0; h < 6 && !(ship.Phase == CargoShipRecord.Parked && ship.State == CargoShipRecord.Waiting); h++)
            Run(0.5);
        Tell(ship.At, FleetRequest.Relieve, ship: ship.Id);
        Check("the pilot gets off, still employed", ship.Aboard.Count == 0 && hand.Ashore == ship.At && hand.Employer == _owner);
        Tell(ship.At, FleetRequest.Assign, hand.Id, ship.Id);
        CargoShips.Lose(_state, ship.Id);
        Check($"a ship lost: the pilot aboard is dead, and the owner hears of it ({_pilot.Notices[^1].Text})", !_state.People.ContainsKey(hand.Id) && _pilot.Notices[^1].Text.Contains(hand.Name));

        CargoShipRecord used = _state.CargoShips.Values.First(s => s.Owner == "miltec" && CargoShips.ModelOf(s) is { Escort: false, Scout: false });
        _state.Sales["ship:x"] = new SaleRecord { Id = "ship:x", Kind = SaleRecord.Ship, Item = used.Id, Seller = "miltec", Asking = 40_000, Floor = 40_000, Since = _state.Clock, Falls = 1 };
        string aboard = Crews.At(used, CrewPost.Pilot);
        _pilot.Credits = 60_000;
        view = Ask("ALPHA", StaffRequest.Buy, ship: "ship:x");
        Check($"a used ship is bought with its pilot ({view.Message})", used.Owner == _owner && used.Orders == CargoShipRecord.Hold && _state.People[aboard].Employer == _owner && Tell("ALPHA", FleetRequest.Look).People.Any(p => p.Id == aboard));
    }

    private void Diskette()
    {
        byte[] factory = Godot.FileAccess.GetFileAsBytes("res://disks/cos.img");
        var mine = (byte[])factory.Clone();
        byte[] program = new byte[9000];
        new Random(1).NextBytes(program);
        FatDisk.Write(mine, "ABG.COM", program);
        FatDisk.Write(mine, "AUTOEXEC.BAT", System.Text.Encoding.ASCII.GetBytes("ABG\r\n"));
        Dictionary<string, byte[]> changes = CrewDisk.Changes(mine, factory);
        Check($"what is the pilot's own on a diskette ({string.Join(", ", changes.Keys)})", changes.Count == 2 && changes["ABG.COM"].SequenceEqual(program));
        Universe universe = Universe.Current;
        universe.Answer(CrewDisk.Topic, CrewDisk.Desk);
        Check("given to the crews, in parts", CrewDisk.Give(mine, factory) && universe.Document(CrewDisk.Topic) == "2");
        _state.CrewDisks["ace"] = universe.State.CrewDisks[universe.LocalPilotId];
        byte[] boot = CrewDisk.Boot(_owner, _state, factory);
        Check("their ships boot the factory's diskette with it on", boot != null && FatDisk.Read(boot, "ABG.COM").SequenceEqual(program) && FatDisk.Read(boot, "FLIGHT.COM").SequenceEqual(FatDisk.Read(factory, "FLIGHT.COM")));
        Check("nobody else's do", CrewDisk.Boot("miltec", _state, factory) == null && CrewDisk.Boot(PilotRecord.OwnerPrefix + "other", _state, factory) == null);
        Check("nonsense from a guest is not taken", CrewDisk.Desk("x", "{\"Index\":0,\"Count\":1,\"Data\":\"zzzz\"}") == null && CrewDisk.Desk("x", "{\"Index\":5,\"Count\":-1}") == null);
        universe.Forget();
    }

    private void Kept()
    {
        string folder = ProjectSettings.GlobalizePath("user://test_staff");
        UniverseStore.Save(_state, folder);
        UniverseState again = UniverseStore.Load(folder);
        CargoShipRecord ship = _state.CargoShips.Values.First(s => s.Owner == _owner), same = again.CargoShips[ship.Id];
        Check("kept on disk: who works for whom and for how much, ships' orders, notices, the crews' diskette",
              again.People.All(kv => kv.Value.Wage == _state.People[kv.Key].Wage && kv.Value.Ashore == _state.People[kv.Key].Ashore && kv.Value.PaidTo == _state.People[kv.Key].PaidTo)
              && same.Orders == ship.Orders && same.Manned && again.Pilots["ace"].Notices.Count == _pilot.Notices.Count && again.CrewDisks["ace"]["ABG.COM"].Length == 9000);
        Directory.Delete(folder, true);
    }

    private void Check(string what, bool ok)
    {
        GD.Print($"{(ok ? "ok  " : "FAIL")} {what}");
        if (!ok)
            _failures++;
    }
}
