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
/// FLEET in the game's own scene, on the two machines that run it: docked at Miltec Alpha, a pilot puts an employee
/// aboard a ship of theirs at the station's fleet terminal, gives the crews their diskette and sends the ship to Quartz,
/// picking the station on the map; back in the seat, the same program on the COMMS screen shows it under way. The ship
/// flies off its pad as a real one, its computer with the pilot's diskette.
///
/// Run: Godot --headless --fixed-fps 60 --path . res://tests/fleet_terminal_test.tscn (XPACE_FLEET_SHOTS=dir: pictures of
/// the screens; in a window, of the terminal in its hangar too)
/// Exits with 0 if every check passed.
/// </summary>
public partial class FleetTerminalTest : Node
{
    private int _failures;
    private ShipBody _ship;
    private StationTerminal _terminal;
    private DisplayDevice _display;

    private const string Diskette = "user://test_fleet_ship.img";

    public override async void _Ready()
    {
        try
        {
            await Play();
        }
        catch (Exception e)
        {
            Check($"no exception: {e}", false);
        }
        Finish();
    }

    // The diskette the pilot has in their ship, with a program of their own on it
    private static void Programmed(Xpace.Computer.ShipComputer computer)
    {
        byte[] factory = computer.Factory(), mine = (byte[])factory.Clone();
        Xpace.Computer.FatDisk.Write(mine, "MINE.TXT", new byte[] { 1, 2, 3 });
        using (var file = FileAccess.Open(Diskette, FileAccess.ModeFlags.Write))
            file.StoreBuffer(mine);
        using (var mark = FileAccess.Open(Diskette + ".factory", FileAccess.ModeFlags.Write))
            mark.StoreString(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(factory))[..16]);
        computer.KeptDiskPath = Diskette;
        computer.BackupDiskPath = "";
    }

    private async Task Play()
    {
        Universe universe = Universe.Current;
        universe.Forget();
        var main = GD.Load<PackedScene>("res://scenes/main.tscn").Instantiate<SectorHost>();
        void Made(Node node)
        {
            if (node is Xpace.Computer.ShipComputer { KeptDiskPath: not "" } computer)
                Programmed(computer);
        }
        GetTree().NodeAdded += Made;
        AddChild(main);
        GetTree().NodeAdded -= Made;
        _ship = main.Ship;
        _display = _ship.Find<DisplayDevice>();
        foreach (string enemy in new[] { "Drone1", "Drone2", "Raider" })
            main.Sector.GetNodeOrNull(enemy)?.QueueFree();
        var radio = _ship.Find<RadioDevice>();
        Node3D station = main.Sector.GetNode<Node3D>("MiltecAlpha");
        HangarDock dock = station.GetNode("HangarBig1").GetNode<HangarDock>("Dock");
        _terminal = dock.GetParent().GetNode<StationTerminal>("FleetTerminal");

        Check($"the ship's programs are resident\n{_ship.Computer.ScreenText()}", await Until(() => _ship.Computer.ScreenText().Contains("Fleet resident"), 120));
        PilotRecord me = universe.Me;
        me.Credits = 200_000;
        Place(dock.GlobalTransform * new Transform3D(Basis.Identity, new Vector3(0, 0, 300)));
        await Seconds(1);
        radio.AskDocking();
        Check("cleared to a pad", await Until(() => radio.Dock == dock.Number && radio.Pad != 0, 5));
        LandingPad pad = dock.PadNumbered(radio.Pad);
        Place(pad.GlobalTransform * pad.Rest(_ship).TranslatedLocal(new Vector3(0, 1, 0)));
        Check("docked", await Until(() => station.GetNode<StationRadio>("Radio").DockedHere(_ship), (float)pad.SettleSeconds + 3));

        // Someone who works for the pilot, waiting here, and a ship of theirs on the next pad
        universe.Population = GD.Load<PopulationSpec>("res://assets/people/population.tres");
        string owner = PilotRecord.OwnerPrefix + me.Id;
        var hand = new PersonRecord { Id = "person-900", First = "Ines", Last = "Duarte", Employer = owner, Wage = 66, Ashore = "ALPHA", PaidTo = universe.State.Clock };
        universe.State.People[hand.Id] = hand;
        LandingPad other = dock.Pads.FirstOrDefault(p => p != pad && p.Occupant == null);
        var record = new CargoShipRecord
        {
            Id = "T-1", Model = "res://assets/ship/models/freighter.tres", Owner = owner, Home = "ALPHA", At = "ALPHA", Dock = dock.Number, Pad = other?.Number ?? 0,
            Orders = CargoShipRecord.Hold, State = CargoShipRecord.Waiting, Phase = CargoShipRecord.Parked, Fuel = 8,
        };
        universe.State.Station("ALPHA").CargoPads[CargoShips.Key(record.Dock, record.Pad)] = record.Id;
        universe.State.CargoShips[record.Id] = record;
        string sign = CargoShips.CallsignOf(record.Id);

        // The station's
        _terminal.AlwaysOn = true;
        FleetDevice card = _terminal.GetNode<FleetDevice>("Fleet");
        Check($"the terminal boots into FLEET\n{Screen()}", await Until(() => Screen().Contains("FLEET 1.0") && Screen().Contains(sign), 60));
        Check("it says the ship has nobody", Screen().Contains("NO PILOT") && Screen().Contains("PEOPLE 1"));
        Shot("terminal_list");
        await Press("Enter");
        Check($"its page\n{Screen()}", await Until(() => Screen().Contains("INES DUARTE ABOARD"), 3));
        for (int i = 0; i < 5; i++)
            await Press("ArrowDown");
        await Press("Enter");
        Check($"put aboard ({card.View?.Message})", await Until(() => Crews.At(record, CrewPost.Pilot) == hand.Id && Screen().Contains("HAS THE CONTROLS"), 3));
        Shot("terminal_ship");
        await Press("Escape");
        Check("back on the list", await Until(() => Screen().Contains("GIVE THE CREWS MY DISKETTE"), 3));
        for (int i = 0; i < 5; i++)
            await Press("ArrowDown");
        await Press("Enter");
        Check($"the crews have the pilot's diskette\n{Screen()}", await Until(() => Screen().Contains("THEY HAVE ONE"), 5) && universe.State.CrewDisks.ContainsKey(me.Id));
        await Press("ArrowUp");
        await Press("Enter");
        long kept = me.KeepBack;
        await Press("ArrowUp");
        await Press("ArrowUp");
        await Press("Enter");
        await Seconds(0.3);
        Check($"it keeps back what the pilot says ({kept} to {me.KeepBack})", me.KeepBack == kept + 2 * FleetDevice.KeepBackStep);
        for (int i = 0; i < 5; i++)
            await Press("ArrowUp");
        await Press("Enter");
        await Seconds(0.5);
        for (int i = 0; i < 3; i++)
            await Press("ArrowDown");
        await Press("Enter");
        await Seconds(3);
        Shot("terminal_map");
        for (int i = 0; i < 6 && record.OrderStation != "QUARTZ"; i++)
        {
            // Station by station, until it is Quartz
            await Press("Enter");
            await Until(() => record.OrderStation != "", 1);
            if (record.OrderStation == "QUARTZ")
                break;
            for (int k = 0; k < 3; k++)
                await Press("ArrowDown");
            record.OrderStation = "";
            await Press("Enter");
            await Seconds(0.3);
            for (int k = 0; k <= i; k++)
                await Press("ArrowDown");
        }
        Check($"sent to Quartz off the map ({record.Orders} {record.OrderStation})", record.Orders == CargoShipRecord.GoTo && record.OrderStation == "QUARTZ");
        Check("it is a real ship", await Until(() => Shown(record.Id) != null, 8));
        CargoShipRecord second = Second(record);
        Check("a ship that comes up after that starts from the pilot's diskette", await Until(() => Shown(second.Id) != null, 8) && Shown(second.Id).Computer.Software is byte[] disk && Xpace.Computer.FatDisk.Read(disk, "MINE.TXT")?.Length == 3);
        Check("and it goes", await Until(() => record.Phase == CargoShipRecord.Flying && record.Going == "QUARTZ", 60));

        // The same program aboard: the fourth on the desktop
        Check("the desktop is up", await Until(() => _display.Pixel("COMMS", 2, 2) == 1, 15));
        await Seconds(0.5);
        for (int i = 0; i < 2; i++)
        {
            await Key(DisplayKey.Down);
            await Seconds(0.4);
        }
        Shot("desktop");
        await Key(DisplayKey.Select);
        Check($"the ship's FLEET shows it under way\n{_display.Text("COMMS")}", await Until(() => _display.Text("COMMS") is string s && s.Contains(sign) && s.Contains("TO "), 5));
        await Seconds(0.5);
        Shot("ship_list");
        await Key(DisplayKey.Select);
        await Seconds(0.6);
        Check($"with who flies it\n{_display.Text("COMMS")}", _display.Text("COMMS").Contains("INES DUARTE"));
        Shot("ship_ship");
        for (int i = 0; i < 4; i++)
            await Key(DisplayKey.Down);
        await Key(DisplayKey.Select);
        await Seconds(4);
        Check("and on the map", Enumerable.Range(0, 256 * 150).Count(i => _display.Pixel("COMMS", i % 256, 16 + i / 256) == 3) > 40);
        Shot("ship_map");
        radio.Powered = false;
        await Key(DisplayKey.Back);
        await Key(DisplayKey.Back);
        await Seconds(0.6);
        Check($"with the radio off it says so\n{_display.Text("COMMS")}", _display.Text("COMMS").Contains("RADIO IS OFF"));
        radio.Powered = true;
        await Key(DisplayKey.Back);
        await Seconds(1);
        Check("BACK goes to the desktop", _display.Lent("COMMS") == 0);
        await Picture();
    }

    private ShipBody Shown(string id) => _ship.GetParent().FindChildren("*", "", true, false).OfType<ShipBody>().FirstOrDefault(b => b.RecordId == id);

    // Another of theirs, in the next hangar
    private static CargoShipRecord Second(CargoShipRecord like)
    {
        var ship = new CargoShipRecord
        {
            Id = "T-2", Model = like.Model, Owner = like.Owner, Home = "ALPHA", At = "ALPHA", Dock = like.Dock % 4 + 1, Pad = like.Pad,
            Orders = CargoShipRecord.Hold, State = CargoShipRecord.Waiting, Phase = CargoShipRecord.Parked, Fuel = 8,
        };
        Universe.Current.State.Station("ALPHA").CargoPads[CargoShips.Key(ship.Dock, ship.Pad)] = ship.Id;
        return Universe.Current.State.CargoShips[ship.Id] = ship;
    }

    private string Screen() => _terminal.Computer.ScreenText();

    // The screens as they are drawn; the terminal's in graphics comes with its texture
    private void Shot(string name)
    {
        if (OS.GetEnvironment("XPACE_FLEET_SHOTS") is not { Length: > 0 } dir)
            return;
        Image image = name.StartsWith("terminal") ? _terminal.Computer.Screen?.GetImage() : _display.Screen("COMMS")?.GetImage();
        if (name.StartsWith("ship") && image == null)
            return;
        image?.SavePng($"{dir}/{name}.png");
    }

    // The terminal where it stands
    private async Task Picture()
    {
        if (OS.GetEnvironment("XPACE_FLEET_SHOTS") is not { Length: > 0 } dir || DisplayServer.GetName() == "headless")
            return;
        var eye = new Camera3D { Fov = 60 };
        _terminal.AddChild(eye);
        eye.Position = new Vector3(1.2f, 1.9f, 3.2f);
        eye.LookAt(_terminal.ToGlobal(new Vector3(0.6f, 1.1f, 0)), _terminal.GlobalBasis.Y);
        eye.MakeCurrent();
        await Seconds(1);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        GetViewport().GetTexture().GetImage().SavePng($"{dir}/hangar.png");
    }

    private async Task Press(string key)
    {
        _terminal.Computer.Key(key, true);
        await Seconds(0.08);
        _terminal.Computer.Key(key, false);
        await Seconds(0.25);
    }

    private async Task Key(DisplayKey key)
    {
        _display.PressKeyOn("COMMS", key);
        await Seconds(0.15);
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
        foreach (string file in new[] { Diskette, Diskette + ".factory" })
            DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath(file));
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
