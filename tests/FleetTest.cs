using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Xpace.Space;
using Xpace.World;

namespace Xpace.Tests;

/// <summary>
/// The radio between a pilot and their ships, on the records alone:
///   - within a sector it is heard at once; through a gate with a beacon by it, a minute later; through one with none, much later;
///   - a ship is known as its last report told, orders get there as late, and follow a ship that has moved on;
///   - word of a ship lost, and of who walked out, takes as long to come.
///
/// Run: Godot --headless --path . res://tests/fleet_test.tscn
/// Exits with 0 if every check passed.
/// </summary>
public partial class FleetTest : Node
{
    private const string Model = "res://assets/ship/models/freighter.tres";
    private int _failures;
    private readonly UniverseState _state = new();
    private StationBook _book;
    private PilotRecord _pilot;
    private string _owner;
    private double _step = 1;

    private IAccount Account(string owner) => string.IsNullOrEmpty(owner) ? null
        : owner.StartsWith(PilotRecord.OwnerPrefix) ? _state.Pilot(owner[PilotRecord.OwnerPrefix.Length..])
        : owner.StartsWith(PersonRecord.OwnerPrefix) ? _state.People.GetValueOrDefault(owner)
        : _state.Organisation(owner, () => new OrganisationRecord { Id = owner, Name = owner, Credits = 10_000_000 });

    private void Run(double seconds)
    {
        for (double t = 0; t < seconds; t += _step)
        {
            _state.Clock += _step;
            CargoShips.Tick(_state, _book, Account);
        }
    }

    private FleetView Ask(string what = FleetRequest.Look, string ship = "", string orders = "", string to = "", string person = "") =>
        FleetDesk.Serve(_state, _book, Account, _pilot, new FleetRequest { Do = what, Ship = ship, Orders = orders, To = to, Person = person }, false, id => id, id => id, () => { });

    private CargoShipRecord Add(string id, string at)
    {
        PersonRecord pilot = new() { Id = $"person-9{id}", First = "Hand", Last = id, Employer = _owner, Wage = 60, PaidTo = _state.Clock };
        _state.People[pilot.Id] = pilot;
        StationBook.Station station = _book.Find(at);
        StationBook.Pad pad = station.Pads.FirstOrDefault(p => !CargoShips.Taken(_state, at, p.Dock, p.Number) && _book.Fits(p, GD.Load<ShipModel>(Model)));
        var ship = new CargoShipRecord { Id = id, Model = Model, Owner = _owner, Home = at, At = at, Orders = CargoShipRecord.Hold, State = CargoShipRecord.Waiting, Phase = CargoShipRecord.Parked, Fuel = 8, Dock = pad?.Dock ?? 0, Pad = pad?.Number ?? 0 };
        if (pad != null)
            _state.Station(at).CargoPads[CargoShips.Key(pad.Dock, pad.Number)] = id;
        _state.CargoShips[id] = ship;
        ((ICrewed)ship).Aboard.Add(new CrewMember { Actor = pilot.Id });
        Crews.Take(ship, Crews.PlacesOf(((ICrewed)ship).Spec).First(p => p.Post.Id == CrewPost.Pilot).Id, pilot.Id);
        return ship;
    }

    public override void _Ready()
    {
        _book = StationBook.Read(GD.Load<SectorMap>("res://assets/sectors/map.tres"));
        _state.Clock = 1000;
        _pilot = _state.Pilot("ace", "Ace");
        _pilot.Credits = 500_000;
        _owner = PilotRecord.OwnerPrefix + _pilot.Id;
        FleetNet.Of(_state, "ace").Sector = "sector_01";

        double relay = _book.MailSeconds("sector_01", "sector_02"), courier = _book.MailSeconds("sector_02", "sector_03");
        Check($"a beacon relays through its gate in {relay:0} s, with none it takes {courier:0} s, two gates {_book.MailSeconds("sector_01", "sector_03"):0} s",
              relay > 0 && relay < 120 && courier >= 600 && _book.MailSeconds("sector_01", "sector_03") == relay + courier && _book.MailSeconds("sector_01", "sector_01") == 0);

        CargoShipRecord near = Add("N-1", "ALPHA"), far = Add("F-1", "KESTREL"), dark = Add("D-1", "REDHOLD");
        Run(2);
        FleetView view = Ask();
        Check($"a ship in the sector is heard at once ({string.Join(", ", view.Ships.Select(s => s.Id))})", view.Ships.Count == 1 && view.Ships[0].Id == "N-1" && view.Ships[0].Age < 2 && view.Ships[0].Report.Pilot == "Hand N-1");
        Check($"the map has the stations, gates and beacons ({view.Places.Count})", view.Places.Count == _book.Stations.Count + _book.Gates.Count + _book.Beacons.Count && view.Sectors.Count == 3);
        Run(relay);
        view = Ask();
        FleetShip there = view.Ships.FirstOrDefault(s => s.Id == "F-1");
        Check($"one across the gate a relay later ({there?.Age:0} s old)", there?.Age >= relay && view.Ships.All(s => s.Id != "D-1"));

        string said = Ask(FleetRequest.Order, "N-1", CargoShipRecord.GoTo, "QUARTZ").Message;
        Check($"orders near by are heard at once ({said})", near.Orders == CargoShipRecord.GoTo && said.StartsWith("Orders received"));
        said = Ask(FleetRequest.Order, "F-1", CargoShipRecord.GoTo, "DRYDOCK").Message;
        Check($"those across the gate are on their way ({said})", far.Orders == CargoShipRecord.Hold && said.StartsWith("Sent") && Ask().Ships.First(s => s.Id == "F-1").Telling > relay - 5);
        Run(relay - 5);
        Check("not there yet", far.Orders == CargoShipRecord.Hold);
        Run(8);
        Check("there", far.Orders == CargoShipRecord.GoTo);
        Check("but the pilot doesn't know it yet", Ask().Ships.First(s => s.Id == "F-1").Report.Orders == CargoShipRecord.Hold);
        Run(relay + 5);
        Check($"until the ship's answer comes ({Ask().Ships.First(s => s.Id == "F-1").Report.Phase})", Ask().Ships.First(s => s.Id == "F-1").Report.Orders == CargoShipRecord.GoTo && far.Phase == CargoShipRecord.Flying);
        Run(120);
        there = Ask().Ships.First(s => s.Id == "F-1");
        double off = there.Report.Point.DistanceTo(_book.FixOf(far, GD.Load<ShipModel>(Model), _state.Clock).Value.At);
        Check($"under way, it is known where it was a while ago ({there.Age:0} s, {off / 1000:0.0} km back)", there.Age >= relay && there.Age < relay + 30 && off > 1000);

        // The pilot goes there: what is on its way doesn't matter any more
        FleetNet.Of(_state, "ace").Sector = "sector_02";
        Run(2);
        Check("in its sector, it is heard live", Ask().Ships.First(s => s.Id == "F-1").Age < 6);
        FleetNet.Of(_state, "ace").Sector = "sector_01";

        // An order follows a ship that leaves
        far.Orders = CargoShipRecord.Hold;
        _step = 5;
        for (int i = 0; i < 2000 && far.Phase != CargoShipRecord.Parked; i++)
            Run(5);
        Run(2 * relay);
        _step = 1;
        Ask(FleetRequest.Order, "F-1", CargoShipRecord.Trade);
        Ask(FleetRequest.Order, "F-1", CargoShipRecord.GoTo, "ALPHA");
        Check("only the last thing told to a ship counts", FleetNet.Of(_state, "ace").Messages.Count == 1);
        far.At = "REDHOLD";
        far.Dock = far.Pad = 0;
        Run(relay + 10);
        Check($"told to one that has moved on, it goes after it ({Ask().Ships.First(s => s.Id == "F-1").Telling:0} s more)", far.Orders == CargoShipRecord.Hold && Ask().Ships.First(s => s.Id == "F-1").Telling > courier - 60);
        _step = 5;
        Run(courier);
        Check("and gets there", far.Orders == CargoShipRecord.GoTo);
        Check("news came out of the dark sector too", Ask().Ships.Any(s => s.Id == "D-1"));

        // Someone let go from afar, and a ship lost
        said = Ask(FleetRequest.Dismiss, person: "person-9D-1").Message;
        Check($"let go by radio, they still work until they hear it ({said})", _state.People["person-9D-1"].Employer == _owner && said.StartsWith("Sent"));
        Run(relay + courier + 10);
        Check("then they don't", _state.People["person-9D-1"].Employer == "");
        CargoShips.Lose(_state, "D-1");
        Run(60);
        Check("a ship lost far away is on the list until word comes", Ask().Ships.Any(s => s.Id == "D-1") && Ask().News.All(n => !n.Text.Contains("was lost")));
        said = Ask(FleetRequest.Order, "D-1", CargoShipRecord.Trade).Message;
        Check($"and can be told things nobody hears ({said})", said.StartsWith("Sent"));
        Run(relay + courier + 10);
        Check($"then the pilot knows ({string.Join(" | ", Ask().News.Select(n => n.Text))})", Ask().Ships.All(s => s.Id != "D-1") && Ask().News.Any(n => n.Text.Contains("was lost")));

        string json = System.Text.Json.JsonSerializer.Serialize(_state);
        var kept = System.Text.Json.JsonSerializer.Deserialize<UniverseState>(json);
        Check("it is all kept with the universe", kept.Fleets["ace"].Ships.Count == FleetNet.Of(_state, "ace").Ships.Count && kept.Fleets["ace"].Sector == "sector_01");

        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private void Check(string what, bool ok)
    {
        GD.Print($"{(ok ? "ok  " : "FAIL")} {what}");
        if (!ok)
            _failures++;
    }
}
