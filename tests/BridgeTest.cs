using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Xpace.Cockpit;
using Xpace.Controls;
using Xpace.Interiors;
using Xpace.OnFoot;
using Xpace.Ship;
using Xpace.Space;
using Xpace.World;

namespace Xpace.Tests;

/// <summary>
/// The transport's bridge: every button, key and slider of its desk works what it says, the captain flies from one seat
/// and the first officer, from the other, only works the panels; one of the crew at that post minds the defences by
/// themselves (jammer, flares), with the same buttons.
///
/// Run: Godot --headless --fixed-fps 60 --path . res://tests/bridge_test.tscn
/// XPACE_BRIDGE_SHOTS=dir writes pictures (needs a window).
/// </summary>
public partial class BridgeTest : Node3D
{
    private int _failures;
    private ShipBody _ship;

    public override async void _Ready()
    {
        AddChild(new Projectiles());
        _ship = GD.Load<PackedScene>("res://scenes/ships/transport_01.tscn").Instantiate<ShipBody>();
        _ship.GetNode("NetBody").Free();
        AddChild(_ship);
        var inside = _ship.Find<ShipInterior>();
        inside.Enter();
        ShipSeat[] seats = inside.Seats.ToArray();
        ShipSeat helm = seats[0], post = seats[1];
        Check("two seats: the captain's and the first officer's", seats.Length == 2 && helm.Post == CrewPost.Pilot && post.Post == CrewPost.FirstOfficer);
        helm.SitDown(null);
        Check("the ship's programs are up", await Until(() => _ship.Computer.ScreenText().Contains("Bridge status resident"), 90));
        await Seconds(1);
        CockpitScreen[] screens = inside.Root.FindChildren("*", "MeshInstance3D", true, false).OfType<CockpitScreen>().ToArray();
        Check($"{screens.Length} screens, all lit", screens.Length == 5 && screens.All(s => s.Computer != null));
        await Shots(inside, "quiet");

        // Every button of the desk and the monitors
        PushButton[] buttons = inside.Root.FindChildren("*", "", true, false).OfType<PushButton>().ToArray();
        int right = 0;
        foreach (PushButton b in buttons.Where(b => b.Method == "PressButton"))
        {
            var button = (ShipButton)b.Arguments[0].AsInt32();
            Func<bool> power = button switch
            {
                ShipButton.RadarPower => () => _ship.Device<RadarDevice>().Powered,
                ShipButton.WarningPower => () => _ship.Device<RwrDevice>().Powered,
                ShipButton.RadioPower => () => _ship.Device<RadioDevice>().Powered,
                _ => null,
            };
            bool was = power?.Invoke() ?? false;
            b.Press();
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            var want = new PilotControls();
            want.Press(button);
            bool ok = power != null ? power() != was : _ship.Controls.Equals(want) && !want.Equals(default(PilotControls));
            if (!ok)
                Check($"{b.GetPath()} works {button}", false);
            right += ok ? 1 : 0;
            if (power != null)
                b.Press();
            await Seconds(0.2);
        }
        Check($"every ship button works its own ({right})", right >= 17);
        string[] keyed = buttons.Where(b => b.Method == "PressKeyOn").Select(b => b.Arguments[0].AsString()).ToArray();
        Check($"every screen key is of a screen the ship has ({keyed.Length})", keyed.Length >= 9 && keyed.All(k => _ship.Device<DisplayDevice>().IndexOf(k) >= 0));
        var tone = inside.Root.FindChildren("*", "", true, false).OfType<RwrTone>().Single();
        SliderControl slider = inside.Root.FindChildren("*", "", true, false).OfType<SliderControl>().First(s => s.Works == tone);
        tone.Volume = 0;
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        slider.Drag(new Vector2(0, -125));
        Check($"a slider sets the warnings' loudness ({tone.Volume:0.00})", Mathf.Abs(tone.Volume - 0.5f) < 0.02f);
        // Whatever the buttons left on
        foreach ((Func<bool> on, ShipButton b) in new (Func<bool>, ShipButton)[] { (() => _ship.Device<JammerDevice>().Mode != JamMode.Off, ShipButton.Jammer), (() => _ship.Device<CruiseDevice>() is { } c && (c.On || c.Charging), ShipButton.Cruise) })
            for (int i = 0; i < 4 && on(); i++)
            {
                _ship.PressButton(b);
                await Seconds(0.5);
            }

        // The first officer: the panels, not the ship
        helm.GetUp();
        post.SitDown(Walker.Local);
        await Seconds(0.3);
        Check("in the first officer's seat, the mouse looks round", post.Taken && post.Pilot.Mode == Pilot.MouseUse.Looking && !helm.Taken);
        var decoys = _ship.Device<DispenserDevice>();
        int chaff = decoys.ChaffLeft;
        Input.ActionPress("throttle_up");
        Tap(Key.C, true);
        await Seconds(0.1);
        Tap(Key.C, false);
        await Seconds(1);
        Input.ActionRelease("throttle_up");
        Check("the chaff key throws one", decoys.ChaffLeft == chaff - 1);
        Check("and the throttle's does nothing", _ship.Controls.Throttle == 0);
        await Shots(inside, "officer");
        post.GetUp();
        await Seconds(0.5);

        // One of the crew there
        var officer = _ship.Find<DefenceOfficer>();
        var jammer = _ship.Device<JammerDevice>();
        RadarEmitter hunter = Emitter("F", new Vector3(-2000, 100, -5200), 10000);
        await Seconds(3);
        Check("locked, with nobody at the post: the jammer stays off", officer.Working == null && _ship.Device<RwrDevice>().LockWarning && jammer.Mode == JamMode.Off);
        Check("someone is hired for it", _ship.People.Enlist(CrewPost.FirstOfficer) != null);
        Check("they turn the jammer on", await Until(() => jammer.Mode != JamMode.Off, 3));
        DutyPost figure = DutyPost.Of(inside.Root, CrewPost.FirstOfficer);
        Check("they are seen in the seat, and it is taken", figure.Crewed && figure.GetChildren().OfType<Node3D>().Any(n => n.Visible) && Walker.Local != null && post.Offer(Walker.Local) == null);
        await Shots(inside, "hired");
        hunter.On = false;
        hunter.Target = null;
        Check("and off once nobody looks", await Until(() => jammer.Mode == JamMode.Off, 12));
        int flares = decoys.FlaresLeft;
        var missile = GD.Load<PackedScene>("res://scenes/weapons/ir_missile.tscn").Instantiate<Missile>();
        missile.GetNodeOrNull("NetBody")?.Free();
        missile.Target = _ship.Find<ShipSignature>();
        missile.Position = new Vector3(-600, 0, -3600);
        AddChild(missile);
        missile.LookAt(_ship.GlobalPosition, Vector3.Up);
        missile.Velocity = -missile.GlobalBasis.Z * 300;
        missile.SeekerLook = -missile.GlobalBasis.Z;
        Check("a missile coming: they throw flares", await Until(() => decoys.FlaresLeft < flares, 12));

        inside.Leave();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private static void Tap(Key key, bool down) => Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = key, Pressed = down });

    private async Task Shots(ShipInterior inside, string name)
    {
        if (OS.GetEnvironment("XPACE_BRIDGE_SHOTS") is not { Length: > 0 } dir)
            return;
        await Seconds(0.5);
        GetViewport().GetTexture().GetImage().SavePng($"{dir}/bridge_{name}.png");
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
