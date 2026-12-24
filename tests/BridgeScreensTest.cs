using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Xpace.Computer;
using Xpace.Ship;
using Xpace.Space;

namespace Xpace.Tests;

/// <summary>
/// The transport's better screens, drawn by its display card from the lists its programs write: on its own diskette and
/// its 80186 the stock programs run as on any ship, and SCOPE, THREATS and STATUS say what the devices say: who is out
/// there, who has the ship locked, a missile coming and what to do about it, the weapon and the power.
///
/// Run: Godot --headless --fixed-fps 60 --path . res://tests/bridge_screens_test.tscn
/// XPACE_BRIDGE_SHOTS=dir writes the pictures.
/// </summary>
public partial class BridgeScreensTest : Node3D
{
    private int _failures;
    private ShipBody _ship;
    private DisplayDevice _display;
    private PilotControls _controls;

    public override async void _Ready()
    {
        AddChild(new Projectiles());
        _ship = GD.Load<PackedScene>("res://scenes/ships/transport_01.tscn").Instantiate<ShipBody>();
        _ship.GetNode("NetBody").Free();
        AddChild(_ship);
        _ship.ControlsSource = () => _controls;
        _display = _ship.Find<DisplayDevice>();
        ShipComputer pc = _ship.Computer;
        pc.Watch();                 // as a screen in the bridge does: nothing is drawn for nobody

        double booted = 0;
        Check("the bridge's programs are resident", await Until(() => { booted += 1.0 / 60; return pc.ScreenText().Contains("Bridge status resident"); }, 90));
        GD.Print($"     booted in {booted:0.0} s, at {pc.Speed} instructions a second\n{pc.ScreenText()}");
        Check("its card takes lists", pc.Bus[DisplayDevice.Slot, 1] == DisplayDevice.ListVersion);
        await Seconds(1);
        Check($"nothing seen: it says so\n{Page("SCOPE")}", Page("SCOPE").Contains("NOTHING SEEN") && Page("SCOPE").Contains("NO TARGET"));
        Check("nobody looks at it", Page("THREAT").Contains("NOBODY IS LOOKING"));
        Check($"the weapon FIRECTL has chosen, and the power\n{Page("STATUS")}", Page("STATUS").Contains("TURRET") && Page("STATUS").Contains("SYS") && Page("STATUS").Contains("100"));
        Check("the hull reads whole", pc.Bus[ShieldDevice.Slot, 5] == 255);

        // Two ships ahead, one with its radio on; a drone's radar sweeps the ship from the right and a fighter's has it locked
        Dummy("Prey", new Vector3(900, 0, -4200), "FR-0412");
        Dummy("Quiet", new Vector3(-2000, 100, -5200), null);
        Emitter("D", new Vector3(3000, 0, 100), 0);
        RadarEmitter hunter = Emitter("F", new Vector3(-2000, 100, -5200), 10000);
        await Seconds(4);
        Check($"two contacts, one by its callsign\n{Page("SCOPE")}", Page("SCOPE").Contains("FR-0412"));
        Check("the one whose radar has us locked shows it: a letter beside it", Page("SCOPE").Split('\n').Contains("F"));
        Check($"the threat board has both radars\n{Page("THREAT")}", Page("THREAT").Contains("LOCKED ON US") && Page("THREAT").Contains("DRONE"));
        for (int i = 0; i < 6 && _ship.Find<RadarDevice>().Locked == null; i++)
        {
            _controls.TargetAhead = true;
            await Seconds(0.1);
            _controls.TargetAhead = false;
            await Seconds(0.6);
        }
        await Seconds(0.5);
        Check($"T locks a target, as ever, and its range is over the fan\n{Page("SCOPE")}", _ship.Find<RadarDevice>().Locked != null && !Page("SCOPE").Contains("NO TARGET") && Page("SCOPE").Contains("DB"));
        Shots("quiet");

        string range = Page("SCOPE").Split('\n')[2];
        _display.PressKeyOn("SCOPE", DisplayKey.ZoomIn);
        await Seconds(0.6);
        Check($"the zoom key shortens the range ({range} to {Page("SCOPE").Split('\n')[2]} km)", range == "16" && Page("SCOPE").Split('\n')[2] == "8");
        _display.PressKeyOn("THREAT", DisplayKey.Sound);
        await Seconds(0.6);
        Check("the sound key silences the receiver", (pc.Bus[RwrDevice.Slot, 5] & 1) == 1 && Page("THREAT").Contains("SOUND OFF"));
        _display.PressKeyOn("THREAT", DisplayKey.Sound);

        // A missile
        var missile = GD.Load<PackedScene>("res://scenes/weapons/ir_missile.tscn").Instantiate<Missile>();
        missile.GetNodeOrNull("NetBody")?.Free();
        missile.Target = _ship.Find<ShipSignature>();
        missile.Position = new Vector3(-600, 0, -3600);
        AddChild(missile);
        missile.LookAt(_ship.GlobalPosition, Vector3.Up);
        missile.Velocity = -missile.GlobalBasis.Z * 300;
        missile.SeekerLook = -missile.GlobalBasis.Z;
        bool warned = false, timed = false;
        for (int i = 0; i < 60 * 12 && IsInstanceValid(missile) && !missile.IsQueuedForDeletion(); i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            string page = Page("THREAT");
            if (!warned && page.Contains("THROW FLARES"))
                GD.Print($"     warned {i / 60.0:0.0} s after the launch");
            warned |= page.Contains("THROW FLARES");
            if (page.Contains("HITS IN") && !timed)
            {
                timed = true;
                Shots("missile");
                GD.Print($"     timed {i / 60.0:0.0} s after the launch\n{page}");
            }
        }
        Check("a missile coming: flares", warned);
        Check("and how long it has", timed);

        Check($"the card drew them ({_display.ListsDrawn} pictures)", _display.ListsDrawn > 100 && Ink("SCOPE") > 2000 && Ink("THREAT") > 2000 && Ink("STATUS") > 2000);
        hunter.On = false;
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private string Page(string screen) => _display.ListText(screen);

    // Pixels that are not the screen's ground
    private int Ink(string screen)
    {
        Image picture = _display.Picture(screen);
        Color ground = picture.GetPixel(3, picture.GetHeight() - 1);
        int n = 0;
        for (int y = 0; y < picture.GetHeight(); y++)
            for (int x = 0; x < picture.GetWidth(); x++)
                n += picture.GetPixel(x, y) != ground ? 1 : 0;
        return n;
    }

    private void Dummy(string name, Vector3 at, string callsign)
    {
        var ship = GD.Load<PackedScene>("res://scenes/ships/ai_freighter.tscn").Instantiate<ShipBody>();
        ship.Name = name;
        ship.GetNodeOrNull("NetBody")?.Free();
        foreach (FighterAi ai in ship.FindChildren("*", "", true, false).OfType<FighterAi>().ToArray())
            ai.Free();
        ship.Position = at;
        foreach (RadioDevice radio in ship.FindChildren("*", "", true, false).OfType<RadioDevice>())
            (radio.Callsign, radio.Powered) = (callsign ?? "", callsign != null);
        AddChild(ship);
        ship.ControlsSource = () => default;
    }

    private RadarEmitter Emitter(string signature, Vector3 at, float lockRange)
    {
        var host = new Node3D { Position = at + Vector3.Up };
        AddChild(host);
        host.LookAt(Vector3.Zero, Vector3.Up);
        var emitter = new RadarEmitter { Signature = signature, PowerAt1Km = signature == "F" ? 4e4f : 1e4f, LockRange = lockRange, Target = _ship };
        host.AddChild(emitter);
        return emitter;
    }

    private void Shots(string name)
    {
        if (OS.GetEnvironment("XPACE_BRIDGE_SHOTS") is not { Length: > 0 } dir)
            return;
        foreach (string screen in new[] { "SCOPE", "THREAT", "STATUS" })
            _display.Picture(screen).SavePng($"{dir}/{name}_{screen.ToLowerInvariant()}.png");
    }

    private async Task<bool> Until(Func<bool> what, double seconds)
    {
        for (int i = 0; i < seconds * 60; i++)
        {
            if (what())
                return true;
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        }
        return what();
    }

    private async Task Seconds(double s)
    {
        for (int i = 0; i < s * 60; i++)
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
    }

    private void Check(string what, bool ok)
    {
        GD.Print((ok ? "ok   " : "FAIL ") + what);
        if (!ok)
            _failures++;
    }
}
