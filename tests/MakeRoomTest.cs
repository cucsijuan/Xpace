using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Xpace.Ship;
using Xpace.Space;
using Xpace.World;

namespace Xpace.Tests;

/// <summary>
/// A station makes room on its pads, in the real game:
///
///   - a ship whose record is gone (its owner sold it and left) doesn't stay on its pad;
///   - with a pad left, a ship with nothing to do stays on its own; with none, one of them goes out, burning no fuel, and
///     lies beside the station, the real ship with it;
///   - it doesn't come back in for the last pad, and does when there are pads to spare;
///   - a pilot who asks with every pad taken is called once one of them has left (make_room_pilot_test);
///   - a pilot's own ship, and one that has something to do, are never sent out;
///   - at every station, the way from each hangar to the place beside the station where ships wait, and from there back
///     into the nearest hangar, crosses nothing solid (make_room_ways_test).
///
/// Run: Godot --headless --fixed-fps 60 --path . res://tests/make_room_test.tscn (also make_room_pilot_test and make_room_ways_test)
/// Exits with 0 if every check passed.
/// </summary>
public partial class MakeRoomTest : Node
{
    public enum Parts { Fleet, Pilot, Ways }

    /// <summary>What this run checks: three scenes, to run at the same time.</summary>
    [Export] public Parts Part;

    private int _failures;

    public override async void _Ready()
    {
        Universe universe = Universe.Current;
        universe.Forget();
        var main = GD.Load<PackedScene>("res://scenes/main.tscn").Instantiate<SectorHost>();
        AddChild(main);
        await Seconds(0.5);
        CargoView view = main.GetNode<CargoView>("CargoView");
        StationBook book = universe.Book;
        UniverseState state = universe.State;
        foreach (CargoShipRecord other in state.CargoShips.Values)
            other.NextLook = 1e12;                              // only those we set off
        ShipModel model = GD.Load<ShipModel>("res://assets/ship/models/freighter.tres");

        if (Part == Parts.Ways)
        {
            await Ways(main, book, model);
            Finish();
            return;
        }

        StationBook.Station quartz = book.Find("QUARTZ");
        string owner = CargoShips.OwnerOf(state, quartz);
        StationRecord record = state.Station(quartz.Id);
        CargoShipRecord[] On() => state.CargoShips.Values.Where(s => s.At == quartz.Id && s.Phase == CargoShipRecord.Parked).ToArray();
        void Clear()
        {
            foreach (string id in record.CargoPads.Values.ToList())
                state.CargoShips.Remove(id);
            record.CargoPads.Clear();
            record.PadsResting.Clear();
        }
        void Stand(string who, string id, string home = null)
        {
            CargoShips.Enlist(who, id, model, quartz, state, book);
            state.CargoShips[id].NextLook = 1e12;
            state.CargoShips[id].Home = home ?? quartz.Id;
            state.CargoShips[id].Fuel = 1;
        }
        // Everything it uses is in store: its ships have nothing to fetch
        void Full()
        {
            foreach (MarketGood g in quartz.Goods)
                record.Stock[g.Good.Id] = g.Stock * 2;
        }

        Clear();
        if (Part == Parts.Pilot)
        {
            // A pilot in line
            foreach (string id in new[] { "a", "b", "c", "d" })
                Stand(owner, id);
            CargoShipRecord idle = state.CargoShips["a"];
            await Seconds(1);
            StationRadio station = StationRadio.Called(quartz.Id);
            var ship = new ShipBody { Name = "Pilot", Spec = GD.Load<ShipSpec>("res://assets/ship/hulls/hull_fighter.tres") };
            ship.AddChild(new Xpace.Computer.ShipComputer { Name = "ShipComputer", PowerOnAtStart = false });
            ship.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(5, 3, 10) } });
            var pilot = new RadioDevice { Name = "Radio", Callsign = "TESTER" };
            ship.AddChild(pilot);
            station.GetParent().GetParent().AddChild(ship);
            ship.GlobalPosition = station.GlobalPosition + new Vector3(0, 900, 0);
            await Seconds(0.5);
            pilot.Ask(RadioRequest.Docking, station);
            await Seconds(2);
            Check($"everyone busy, a pilot waits in line ({pilot.Place}, {On().Length} on their pads)", pilot.Place == 1 && On().Length == 4);
            idle.Unoccupied = true;
            await Until(() => pilot.ConfirmIn > 0, 90);
            Check($"one with nothing to do leaves its pad to them ({idle.Phase}; {pilot.Heard.LastOrDefault().Text})", pilot.ConfirmIn > 0 && idle.Berth > 0);
            ship.QueueFree();
            Finish();
            return;
        }

        // One pad left: it stays
        await Seconds(2);
        Check("ships whose records are gone are gone from their pads", quartz.Pads.All(p => !StationRadio.Called(quartz.Id).Occupied(p.Dock, p.Number)));
        Stand(owner, "a");
        Stand(owner, "b");
        Stand(PilotRecord.OwnerPrefix + "me", "mine");
        CargoShipRecord a = state.CargoShips["a"], b = state.CargoShips["b"], mine = state.CargoShips["mine"];
        mine.Unoccupied = true;
        Full();
        a.NextLook = 0;
        await Until(() => a.NextLook > 0, 10);
        Check("with a pad left, a ship with nothing to do stays on its own", a.Phase == CargoShipRecord.Parked && a.Unoccupied);

        // The last pad taken: one of those with nothing to do goes out
        Stand(owner, "c");
        a.NextLook = 0;
        await Until(() => a.Phase != CargoShipRecord.Parked, 10);
        Check($"with none, it goes out ({a.Phase}, berth {a.Berth})", a.Phase == CargoShipRecord.Flying && a.Going == quartz.Id && a.Berth > 0 && Math.Abs(a.Fuel - 1) < 1e-6);
        Check("the busy one and the pilot's own stay", b.Phase == CargoShipRecord.Parked && mine.Phase == CargoShipRecord.Parked);
        await Until(() => a.Phase == CargoShipRecord.Moored, 150);
        await Seconds(1.5);
        ShipBody shown = view.Shown.GetValueOrDefault("a");
        float off = shown == null ? -1 : shown.GlobalPosition.DistanceTo(main.Root(quartz.Sector).Origin.To(new SectorPoint(a.ContactPoint.X, a.ContactPoint.Y, a.ContactPoint.Z)));
        Check($"and lies beside the station, {a.ContactPoint.DistanceTo(quartz.At):0} m off, the real ship with it ({off:0.0} m from its place)",
              a.Phase == CargoShipRecord.Moored && a.At == quartz.Id && a.ContactPoint.DistanceTo(quartz.At) > quartz.Radius && off is >= 0 and < 5);

        // Back only when that leaves a pad
        Full();
        a.NextLook = 0;
        await Until(() => a.NextLook > 0, 10);
        Check($"the last pad free it leaves to others ({On().Length} on their pads)", a.Phase == CargoShipRecord.Moored);
        record.CargoPads.Remove(CargoShips.Key(b.Dock, b.Pad));
        state.CargoShips.Remove("b");
        await Seconds(2);                                       // the ship itself is gone from the pad a moment later
        Full();
        a.NextLook = 0;
        await Until(() => a.Phase == CargoShipRecord.Landing, 10);
        Check("with pads to spare it comes back in", a.Phase == CargoShipRecord.Landing && a.Berth == 0);
        await Until(() => a.Phase == CargoShipRecord.Parked, 150);
        Check("and is on its pad again", a.Phase == CargoShipRecord.Parked && record.CargoPads.GetValueOrDefault(CargoShips.Key(a.Dock, a.Pad)) == "a");

        Finish();
    }

    private async Task Ways(SectorHost main, StationBook book, ShipModel model)
    {
        foreach (Sector sector in main.Map.Sectors)
            main.Hold(main.PlaceOf(sector.Id));
        await Seconds(1);
        foreach (StationBook.Station s in book.Stations)
        {
            FloatingOrigin root = main.Root(s.Sector);
            World3D world = Sectors.WorldOf(root);
            Vector3 Here(Vector3 at) => root.Origin.To(new SectorPoint(at.X, at.Y, at.Z));
            var bad = new List<string>();
            foreach (var hangar in s.Pads.GroupBy(p => p.Dock))
            {
                StationBook.Pad pad = hangar.First();
                int berth = Enumerable.Range(1, StationBook.BerthsInRing).OrderBy(n => StationBook.BerthOf(s, n).DistanceTo(pad.Door)).First();
                List<StationBook.Leg> way = book.Departure(s, pad, s, model, 0, out Vector3 contact, berth: berth);
                if (way.TakeLast(2).Any(l => Solid.Blocked(world, Here(l.From), Here(l.To))))
                    bad.Add($"out of hangar {hangar.Key} to berth {berth}");
            }
            for (int n = 1; n <= StationBook.BerthsInRing; n++)
            {
                Vector3 from = StationBook.BerthOf(s, n);
                StationBook.Pad back = s.Pads.Where(p => book.Fits(p, model)).OrderBy(p => p.Door.DistanceTo(from)).First();
                if (Solid.Blocked(world, Here(from), Here(back.Door)))
                    bad.Add($"berth {n} into hangar {back.Dock}");
            }
            if (!Solid.Blocked(world, Here(s.At + new Vector3(3, 2000, 5)), Here(s.At + new Vector3(3, -2000, 5))))
                bad.Add("the station isn't there at all");
            Check($"{s.Id}: nothing in the way ({string.Join(", ", bad)})", bad.Count == 0);
        }
    }

    private void Finish()
    {
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private async Task<bool> Until(Func<bool> done, double seconds)
    {
        for (double t = 0; t < seconds && !done(); t += 0.25)
            await Seconds(0.25);
        return done();
    }

    private async Task Seconds(double seconds)
    {
        for (int i = 0; i < Math.Max(1, (int)Math.Round(seconds * Engine.PhysicsTicksPerSecond)); i++)
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
    }

    private void Check(string what, bool ok)
    {
        GD.Print((ok ? "ok   " : "FAIL ") + what);
        if (!ok)
            _failures++;
    }
}
