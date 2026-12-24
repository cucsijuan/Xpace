using System;
using System.Collections.Generic;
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
/// The works terminal in the real game:
///   - the walker at the works kiosk sees the station's modules and who runs it, and can't build at another's;
///   - at a station of their own the free places can be built on: the list says what each module makes and costs;
///   - one order, and the page shows it: a construction ship on its way, then beside the station, the yard at the next
///     free place with its loads, and what is missing;
///   - done, the module's piece takes the yard's place and the page has it.
///
/// Run: Godot --headless --fixed-fps 60 --path . res://tests/base_kiosk_test.tscn
/// XPACE_BASE_SHOTS=dir (in a window) writes pictures. Exits with 0 if every check passed.
/// </summary>
public partial class BaseKioskTest : Node
{
    /// <summary>The second part, a scene of its own to run beside the first: a bigger base (tests/base_bigger_test.tscn).</summary>
    [Export] public bool Bigger;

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
        Node3D station = main.Sector.GetNode<Node3D>("Quartz");
        var radio = station.GetNode<StationRadio>("Radio");
        HangarDock dock = station.FindChildren("*", "", true, false).OfType<HangarDock>().First();
        var kiosk = station.FindChildren("*", "", true, false).OfType<StationKiosk>().First(k => k.WindowScene?.ResourcePath.Contains("base_window") == true);
        var modules = station.GetNode<StationModules>("Modules");
        dock.Use(null, true);
        await Seconds(1);
        LandingPad pad = dock.Pads.First(p => p.Fits(_ship) && p.Occupant == null && !CargoShips.Taken(universe.State, "QUARTZ", dock.Number, p.Number));
        for (int i = 0; i < 5 && !radio.DockedHere(_ship); i++)
        {
            _ship.State = new ShipState { Position = (pad.GlobalTransform * pad.Rest(_ship).TranslatedLocal(new Vector3(0, 1, 0))).Origin, Orientation = pad.GlobalBasis.Orthonormalized().GetRotationQuaternion() };
            await Until(() => radio.DockedHere(_ship), (float)pad.SettleSeconds + 3);
        }
        Check("docked at Quartz", radio.DockedHere(_ship));
        await Until(() => _ship.Computer.ScreenText().Contains("Radio resident"), 90);
        await Until(() => _ship.Holder is LandingPad { State: LandingPad.PadState.Docked }, (float)pad.SettleSeconds + 3);
        await Press(OnFootInput.LeaveSeat);
        Walker walker = seat.Walker;
        if (walker == null)
        {
            Check($"out of the seat ({_ship.Holder}, {(_ship.Holder as LandingPad)?.State}, {seat.Pilot?.Seated}, typing {seat.Pilot?.Typing}, menu {GameMenu.IsOpen}, {radio.DockedHere(_ship)}, wrecked {_ship.Wrecked}, exit {seat.Interior})", false);
            Finish();
            return;
        }
        Node3D front = kiosk.GetNode<Node3D>("Front");
        walker.GlobalPosition = front.GlobalPosition + front.GlobalBasis.Y * 0.3f;
        walker.LookYaw = Mathf.Pi;
        await Seconds(0.5);
        await Press(OnFootInput.Interact);
        await Seconds(0.3);
        if (kiosk.Window is not BaseWindow window)
        {
            Check($"using the kiosk opens the works terminal ({walker.Prompt})", false);
            Finish();
            return;
        }
        Check($"the terminal has the modules ({window.View?.Modules.Count} of {window.View?.Slots}, run by {window.View?.Owner})", window.View?.Modules.Count == 2 && window.View.Slots == 6 && !window.View.Mine && window.View.Choices.Count == 0);
        window.Ask(new BaseRequest { Do = BaseRequest.Build, What = "machine_shop" });
        await Seconds(0.2);
        Check($"nobody builds at another's ({window.View?.Message})", window.View?.Site == null);

        string me = PilotRecord.OwnerPrefix + universe.Me.Id;
        universe.Transfer("QUARTZ", me);
        universe.Me.Credits = 5_000_000;
        foreach (CargoShipRecord s in universe.State.CargoShips.Values.Where(s => s.Home == "QUARTZ"))
            s.Owner = me;
        if (Bigger)
        {
            window.Close();
            await Seconds(0.2);
            await BiggerBase(universe, main, station, modules, me);
            Finish();
            return;
        }
        window.Ask(new BaseRequest());
        await Seconds(0.2);
        Check($"its owner can choose among {window.View?.Choices.Count}", window.View?.Mine == true && window.View.Choices.Count > 15 && window.View.Choices.Any(c => c.Base) && !window.View.Choices.Any(c => c.Id == "veilite_mine"));
        await Shot("base_1");
        BuildLine shop = window.View?.Choices.First(c => c.Id == "machine_shop");
        window.Choose(shop, true);
        Check($"a machine shop: {shop?.Makes}; {shop?.Materials:N0} in materials and {shop?.Hire:N0} for the ship", shop?.Why == "" && shop.Materials > 50_000 && shop.Hire > 0);
        await Shot("base_2");
        window.Choose(window.View?.Choices.First(c => c.Base), true);
        Check($"a bigger base starts as this one is ({window.Shape})", window.Shape == "keel" && window.Paint.Contains("synty_station_works"));
        window.Look("cabinet", "res://assets/materials/synty_station_cucsicorp.tres");
        Check("and comes in other shapes and colours", window.Shape == "cabinet" && window.Paint.Contains("cucsicorp"));
        await Seconds(1);
        await Shot("base_look");
        window.Choose(shop, true);
        window.Build();
        await Seconds(0.3);
        Check($"ordered ({window.View?.Site?.Stage})", window.View?.Site?.Name == "Machine shop" && window.View.Site.Missing.Count == 5);
        SiteRecord site = Construction.At(universe.State, "QUARTZ");
        Check("a ship is hired", await Until(() => site.Ship != "", 40));
        CargoShipRecord builder = universe.State.CargoShips.GetValueOrDefault(site.Ship);
        await Seconds(4);
        Check($"and the page says so ({window.View?.Site?.Stage})", window.View?.Site?.Stage.Contains("on its way") == true && modules.Yard == null);
        await Shot("base_3");
        // The trip and the hauling are the records' own tests: here it has come, with half of it
        Arrive(builder, universe);
        foreach ((string good, double tonnes) in site.Materials())
            site.Laid[good] = tonnes / 2;
        Check("beside the station, its yard goes up at the next place", await Until(() => modules.Yard != null, 20) && modules.Yard.GetParent() == modules.Slots.ElementAt(2));
        Check($"with half its loads ({modules.Yard?.Loads})", await Until(() => modules.Yard?.Loads is >= 5 and <= 7, 5));
        await Seconds(4);
        Check($"the page: {window.View?.Site?.Stage}, {window.View?.Site?.Share:P0}", window.View?.Site?.Share is > 0.4 and < 0.7);
        await Shot("base_4");
        Node3D shown = await Shown(builder, universe, main);
        Check($"the construction ship is there to be seen ({shown?.GlobalPosition.DistanceTo(station.GlobalPosition):0} m off)", shown != null);
        if (Directory != "")
        {
            window.Visible = false;
            var camera = new Camera3D { Far = 60000, Fov = 55 };
            station.AddChild(camera);
            Vector3 ship = shown?.GlobalPosition ?? station.GlobalPosition;
            Vector3 middle = (ship + station.GlobalPosition) / 2;
            foreach (CanvasLayer over in main.FindChildren("*", "CanvasLayer", true, false).OfType<CanvasLayer>())
                over.Visible = false;
            camera.GlobalPosition = middle + new Vector3(700, 260, 700);
            camera.LookAt(middle);
            camera.MakeCurrent();
            await Shot("base_5");
            camera.GlobalPosition = ship + new Vector3(-260, 110, -300);
            camera.LookAt(ship);
            await Shot("base_6");
            Node3D yard = modules.Yard;
            camera.GlobalPosition = yard.GlobalPosition + yard.GlobalBasis * new Vector3(130, 60, -150);
            camera.LookAt(yard.GlobalPosition + yard.GlobalBasis * new Vector3(0, 0, -30));
            await Shot("base_7");
            camera.QueueFree();
            window.Visible = true;
        }
        foreach ((string good, double tonnes) in site.Materials())
            site.Laid[good] = tonnes;
        Check("all of it in, the work starts", await Until(() => site.Ready > 0, 30));
        await Seconds(4);
        Check($"the page: {window.View?.Site?.Stage}", window.View?.Site?.Building == true);
        int pieces = modules.Shown;
        site.Ready = universe.State.Clock;
        Check("done, the module's piece is up and the yard gone", await Until(() => modules.Shown == pieces + 1 && modules.Yard == null, 30));
        window.Ask(new BaseRequest());
        await Seconds(0.3);
        Check($"and the page has it ({window.View?.Modules.LastOrDefault()?.Name})", window.View?.Modules.Count == 3 && window.View.Site == null);
        await Shot("base_8");
        window.Close();
        await Seconds(0.2);
        Check("closed, the walker is free", !walker.Busy);
        Finish();
    }

    // A bigger base, the same way: it stands in the sector as soon as it is done
    private async Task BiggerBase(Universe universe, SectorHost main, Node3D station, StationModules modules, string me)
    {
        Check("a bigger one is ordered", Construction.Order(universe.State, universe.Book, universe.Book.Find("QUARTZ"), me, null, StationPlan.Find("keel_base"), "gantry", "res://assets/materials/synty_station_dunmore.tres") == null);
        SiteRecord site = Construction.At(universe.State, "QUARTZ");
        Check("a ship is hired for it", await Until(() => site.Ship != "", 40));
        CargoShipRecord second = universe.State.CargoShips[site.Ship];
        await Seconds(4);
        Arrive(second, universe);
        foreach ((string good, double tonnes) in site.Materials())
            site.Laid[good] = tonnes;
        Check($"its work starts ({second.Phase}, at {second.At}, {second.State}, {second.Arrives - universe.State.Clock:0} s to go)", await Until(() => site.Ready > 0, 20));
        site.Ready = universe.State.Clock;
        Check("done, it stands in the sector", await Until(() => main.Sector.GetNodeOrNull("BASE1") != null, 15));
        if (main.Sector.GetNodeOrNull<Node3D>("BASE1") is Node3D fresh)
        {
            await Seconds(1);
            Check($"with the modules in it, the old one bare ({fresh.GetNode<StationModules>("Modules").Shown} and {modules.Shown})", fresh.GetNode<StationModules>("Modules").Shown == 2 && modules.Shown == 0);
            Check($"in the shape and colours picked ({StationShape.Of(fresh)}, {PaintTheme.HullPaint(fresh)})", StationShape.Of(fresh) == "gantry" && PaintTheme.HullPaint(fresh).Contains("dunmore"));
            Check($"the sign has its owner's name ({fresh.FindChildren("*", "", true, false).OfType<OwnerSign>().First().Shown})", fresh.FindChildren("*", "", true, false).OfType<OwnerSign>().All(o => o.Shown == me));
            Check($"it answers by its name ({fresh.GetNode<StationRadio>("Radio").ShownName})", fresh.GetNode<StationRadio>("Radio").ShownName == "Quartz II" || fresh.GetNode<StationRadio>("Radio").ShownName.EndsWith(" II"));
            if (Directory != "")
            {
                foreach (CanvasLayer over in main.FindChildren("*", "CanvasLayer", true, false).OfType<CanvasLayer>())
                    over.Visible = false;
                var camera = new Camera3D { Far = 60000, Fov = 60 };
                fresh.AddChild(camera);
                Vector3 between = (fresh.GlobalPosition + station.GlobalPosition) / 2, across = station.GlobalPosition - fresh.GlobalPosition;
                camera.GlobalPosition = between + across.Cross(Vector3.Up).Normalized() * across.Length() * 0.9f + Vector3.Up * 250;
                camera.LookAt(between);
                camera.MakeCurrent();
                await Shot("base_9");
            }
        }
    }

    private static void Arrive(CargoShipRecord ship, Universe universe) => ship.Arrives = universe.State.Clock;

    private async Task<Node3D> Shown(CargoShipRecord record, Universe universe, Node main)
    {
        Node3D Find() => main.FindChildren("*", "", true, false).OfType<ShipBody>().FirstOrDefault(b => b.Spec?.ResourcePath.Contains("constructor") == true);
        await Until(() => Find() != null, 20);
        return Find();
    }

    private static string Directory => System.Environment.GetEnvironmentVariable("XPACE_BASE_SHOTS") ?? "";

    private async Task Shot(string name)
    {
        if (Directory == "")
            return;
        await Seconds(0.5);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        GetViewport().GetTexture().GetImage().SavePng($"{Directory}/{name}.png");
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
        ulong frames = Engine.GetPhysicsFrames(), now = Time.GetTicksMsec();
        if (System.Environment.GetEnvironmentVariable("XPACE_BASE_TIMES") == "1" && frames > _frames)
            GD.Print($"     {frames - _frames} steps, {(now - _then) / (double)(frames - _frames):0.0} ms each; {GetTree().GetNodeCount()} nodes, {FindChildren("*", "", true, false).OfType<ShipBody>().Count()} ships");
        (_frames, _then) = (frames, now);
        GD.Print($"{(ok ? "ok  " : "FAIL")} {what}");
        if (!ok)
            _failures++;
    }

    private ulong _frames, _then;
}
