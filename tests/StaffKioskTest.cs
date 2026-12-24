using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Xpace.Cockpit;
using Xpace.Menu;
using Xpace.OnFoot;
using Xpace.Ship;
using Xpace.Space;
using Xpace.World;

namespace Xpace.Tests;

/// <summary>
/// The personnel terminal in the game's own scene: docked at Miltec Alpha, out of the seat, a pilot hires someone at it,
/// and sees their ships; a ship of theirs with an employee aboard and orders to trade flies off its pad as a real one,
/// its computer with the diskette the pilot gave the crews.
///
/// Run: Godot --headless --fixed-fps 60 --path . res://tests/staff_kiosk_test.tscn (XPACE_STAFF_SHOTS=dir, in a window: pictures of its pages)
/// Exits with 0 if every check passed.
/// </summary>
public partial class StaffKioskTest : Node
{
    private int _failures;
    private ShipBody _ship;

    public override async void _Ready()
    {
        Universe universe = Universe.Current;
        universe.Forget();
        var main = GD.Load<PackedScene>("res://scenes/main.tscn").Instantiate<SectorHost>();
        AddChild(main);
        _ship = main.Ship;
        var seat = _ship.GetNode<ShipSeat>("Seat");
        var radio = _ship.Find<RadioDevice>();
        Node3D station = main.Sector.GetNode<Node3D>("MiltecAlpha");
        HangarDock dock = station.GetNode("HangarBig1").GetNode<HangarDock>("Dock");
        var kiosk = dock.GetParent().GetNode<StationKiosk>("StaffKiosk");

        Check("the computer boots", await Until(() => _ship.Computer.ScreenText().Contains("Radio resident"), 90));
        PilotRecord me = universe.Me;
        me.Credits = 200_000;
        Place(dock.GlobalTransform * new Transform3D(Basis.Identity, new Vector3(0, 0, 300)));
        await Seconds(1);
        radio.AskDocking();
        Check("cleared to a pad", await Until(() => radio.Dock == dock.Number && radio.Pad != 0, 5));
        LandingPad pad = dock.PadNumbered(radio.Pad);
        Place(pad.GlobalTransform * pad.Rest(_ship).TranslatedLocal(new Vector3(0, 1, 0)));
        Check("docked", await Until(() => station.GetNode<StationRadio>("Radio").DockedHere(_ship), (float)pad.SettleSeconds + 3));
        await Press(OnFootInput.LeaveSeat);
        Walker walker = seat.Walker;
        if (walker == null)
        {
            Check("out of the seat", false);
            Finish();
            return;
        }
        Node3D front = kiosk.GetNode<Node3D>("Front");
        walker.GlobalPosition = front.GlobalPosition + front.GlobalBasis.Y * 0.3f;
        walker.LookYaw = Mathf.Pi;
        await Seconds(0.5);
        Check($"at the kiosk ({walker.Prompt})", walker.Prompt.Contains("looks for work") && walker.Offered == kiosk);
        await Press(OnFootInput.Interact);
        await Seconds(0.3);
        var window = kiosk.Window as StaffWindow;
        Check("using it opens the terminal", window != null && walker.Busy);
        if (window?.View == null)
        {
            Finish();
            return;
        }
        // The universe of a test has nobody in it: two come looking for work
        CrewSpec crew = GD.Load<PopulationSpec>("res://assets/people/population.tres").Crew;
        universe.Population = GD.Load<PopulationSpec>("res://assets/people/population.tres");
        Staff.Muster(universe.State, universe.Population, universe.Book);
        window.Ask(new StaffRequest());
        await Seconds(0.2);
        PersonLine first = window.View.Candidates.FirstOrDefault();
        Check($"who looks for work, with their skills and pay ({first?.Name}, {first?.Wage} cr)", window.View.Candidates.Count == crew.Candidates && first.Skills.Count == 4 && first.Wage > 0);
        await Shot(window, 0);
        window.Ask(new StaffRequest { Do = StaffRequest.Hire, Person = first.Id });
        await Seconds(0.2);
        Check($"hired ({window.View.Message})", window.View.Mine.Any(p => p.Id == first.Id && p.Here));

        string owner = PilotRecord.OwnerPrefix + me.Id, model = "res://assets/ship/models/freighter.tres";
        LandingPad other = dock.Pads.FirstOrDefault(p => p != pad && p.Occupant == null);
        var record = new CargoShipRecord
        {
            Id = "T-1", Model = model, Owner = owner, Home = "ALPHA", At = "ALPHA", Dock = dock.Number, Pad = other?.Number ?? 0,
            Orders = CargoShipRecord.Hold, State = CargoShipRecord.Waiting, Phase = CargoShipRecord.Parked, Fuel = 8,
        };
        universe.State.Station("ALPHA").CargoPads[CargoShips.Key(record.Dock, record.Pad)] = record.Id;
        universe.State.CargoShips[record.Id] = record;
        byte[] factory = _ship.Computer.Factory(), mine = (byte[])factory.Clone();
        Xpace.Computer.FatDisk.Write(mine, "MINE.TXT", new byte[] { 1, 2, 3 });
        CrewDisk.Give(mine, factory);
        window.Ask(new StaffRequest { Do = StaffRequest.Assign, Ship = record.Id, Person = first.Id });
        await Seconds(0.2);
        Check($"aboard the pilot's ship on the next pad ({window.View.Message})", window.View.Ships.Any(s => s.Id == record.Id && s.Pilot == first.Name && s.Own && s.Here) && window.View.HasCrewDisk);
        await Shot(window, 1);
        await Shot(window, 2);
        ShipBody shown = null;
        Check("it stands there as a real ship", await Until(() => (shown = main.Sector.FindChildren("*", "", true, false).OfType<ShipBody>().FirstOrDefault(b => b != _ship && b.GlobalPosition.DistanceTo(other.GlobalPosition) < 30)) != null, 8));
        Check("its computer has the pilot's diskette", shown?.Computer?.Software is byte[] disk && Xpace.Computer.FatDisk.Read(disk, "MINE.TXT")?.Length == 3);
        window.Ask(new StaffRequest { Do = StaffRequest.Order, Ship = record.Id, Orders = CargoShipRecord.GoTo, To = "QUARTZ" });
        Check($"sent to Quartz, it goes ({window.View.Message})", await Until(() => record.Phase == CargoShipRecord.Flying && record.Going == "QUARTZ", 40));
        window.Close();
        await Seconds(0.2);
        Check("closed, the walker is free", !walker.Busy);
        Finish();
    }

    private async Task Shot(StaffWindow window, int page)
    {
        string dir = System.Environment.GetEnvironmentVariable("XPACE_STAFF_SHOTS");
        if (string.IsNullOrEmpty(dir))
            return;
        window.FindChild("Tabs").Set("current_tab", page);
        await Seconds(0.3);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        GetViewport().GetTexture().GetImage().SavePng($"{dir}/staff_{page}.png");
    }

    private async Task Press(string action)
    {
        Input.ParseInputEvent(new InputEventAction { Action = action, Pressed = true });
        await Seconds(0.1);
        Input.ParseInputEvent(new InputEventAction { Action = action, Pressed = false });
        await Seconds(0.1);
    }

    private void Place(Transform3D at) =>
        _ship.State = new ShipState { Position = at.Origin, Orientation = at.Basis.GetRotationQuaternion() };

    private async Task<bool> Until(Func<bool> done, float seconds)
    {
        for (int i = 0; i < seconds * Engine.PhysicsTicksPerSecond; i++)
        {
            if (done())
                return true;
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        }
        return done();
    }

    private async Task Seconds(double seconds)
    {
        for (int i = 0; i < (int)Math.Round(seconds * Engine.PhysicsTicksPerSecond); i++)
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
    }

    private void Finish()
    {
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
