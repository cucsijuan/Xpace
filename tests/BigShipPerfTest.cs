using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Xpace.Interiors;
using Xpace.OnFoot;
using Xpace.Ship;
using Xpace.Space;

namespace Xpace.Tests;

/// <summary>
/// The trial scene, and what a frame costs aboard a big ship in the real sector, by where the player is: in their
/// fighter outside, in its hangar, on foot there, in a room with no windows, on the bridge looking out. In a window,
/// with no --fixed-fps and --disable-vsync, each place's average has to be within a frame at 60 a second (16.67 ms);
/// headless only the places are checked. XPACE_BIGSHIP_SHOTS=dir writes a picture of each.
///
/// Run: Godot --disable-vsync --resolution 2560x1368 --path . res://tests/big_ship_perf_test.tscn
/// </summary>
public partial class BigShipPerfTest : Node
{
    private int _failures;

    public override async void _Ready()
    {
        var trial = GD.Load<PackedScene>("res://scenes/debug/big_ship_trial.tscn").Instantiate<Xpace.Debug.BigShipTrial>();
        trial.Aboard = false;
        AddChild(trial);
        SectorHost main = trial.GetChildren().OfType<SectorHost>().First();
        for (int i = 0; i < 600 && trial.Ship?.IsInsideTree() != true; i++)
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        main.GetNodeOrNull("GuideWindow")?.Free();
        ShipBody big = trial.Ship, fighter = main.Ship;
        await Seconds(4);
        await Measure("in the station's hangar or beside it, as the game starts");
        fighter.Holder = null;
        fighter.State = new ShipState { Position = big.ToGlobal(new Vector3(130, 10, 60)), Orientation = big.GlobalBasis.LookingAwayTo(new Vector3(-130, -10, -60)) };
        await Seconds(1);
        await Measure("in the fighter, outside, facing it");
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        big.GetNode<StationRadio>("Traffic").Berth(fighter.Device<RadioDevice>());
        await Seconds(1);
        Check("the fighter is on a pad", fighter.Carrier == big);
        await Measure("in the fighter, in the hangar");
        ShipSeat seat = fighter.FindChildren("*", "", true, false).OfType<ShipSeat>().First();
        seat.Leave((LandingPad)fighter.Holder);
        await Seconds(1);
        await Measure("on foot in the hangar");
        big.GetNode<Passage>("Hangar/Lift").Use(Walker.Local);
        await Seconds(1);
        ShipInterior inside = ShipInterior.Shown;
        Check("in the interior", inside?.Ship == big);
        await Measure("by the lift, in the interior, no windows");
        Compartment corridor = inside.Room("corridor");
        Walker.Local.MoveTo(inside.Root, corridor.Transform.TranslatedLocal(new Vector3(0, 0.1f, 25)));
        await Seconds(1);
        await Measure("along the corridor");
        ShipSeat helm = inside.Root.FindChildren("*", "", true, false).OfType<ShipSeat>().First();
        helm.SitDown(Walker.Local);
        await Seconds(1);
        await Measure("at the helm, looking out");
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private async Task Measure(string where)
    {
        for (int i = 0; i < 30; i++)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        var frames = new System.Collections.Generic.List<double>();
        double all = 0;
        ulong last = Time.GetTicksUsec();
        // What the frame goes on: the game's steps and scripts, preparing the drawing, and the card's drawing it
        var views = GetTree().Root.FindChildren("*", nameof(SubViewport), true, false).OfType<Viewport>().Append(GetViewport()).Select(v => v.GetViewportRid()).ToList();
        views.ForEach(v => RenderingServer.ViewportSetMeasureRenderTime(v, true));
        double physics = 0, scripts = 0, prepare = 0, card = 0;
        while (all < 3000)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            physics += Performance.GetMonitor(Performance.Monitor.TimePhysicsProcess) * 1000;
            scripts += Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000;
            prepare += RenderingServer.GetFrameSetupTimeCpu() + views.Sum(v => RenderingServer.ViewportGetMeasuredRenderTimeCpu(v));
            card += views.Sum(v => RenderingServer.ViewportGetMeasuredRenderTimeGpu(v));
            ulong now = Time.GetTicksUsec();
            frames.Add((now - last) / 1000.0);
            all += frames[^1];
            last = now;
        }
        frames.Sort();
        double mean = all / frames.Count, slow = frames[(int)(frames.Count * 0.99)];
        string what = $"{where}: {mean:0.0} ms a frame, 1 in 100 over {slow:0.0}, {Performance.GetMonitor(Performance.Monitor.RenderTotalPrimitivesInFrame) / 1000:0}k triangles";
        if (DisplayServer.GetName() == "headless")
        {
            GD.Print("     " + where);
            return;
        }
        Check(what, mean < 16.67);
        GD.Print($"       a step {physics / frames.Count:0.0}, scripts {scripts / frames.Count:0.0}, preparing the drawing {prepare / frames.Count:0.0}, the card {card / frames.Count:0.0} ms");
        if (System.Environment.GetEnvironmentVariable("XPACE_BIGSHIP_SHOTS") is { Length: > 0 } dir)
            GetViewport().GetTexture().GetImage().SavePng($"{dir}/perf_{where.Split(',')[0].Replace(' ', '_')}{(where.Contains("outside") ? "_outside" : where.Contains("fighter") ? "_hangar" : "")}.png");
    }

    private void Check(string what, bool ok)
    {
        GD.Print((ok ? "ok   " : "FAIL ") + what);
        if (!ok)
            _failures++;
    }

    private async Task Seconds(double seconds)
    {
        for (int i = 0; i < seconds * Engine.PhysicsTicksPerSecond; i++)
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
    }
}

internal static class LookingAway
{
    /// <summary>A turn, from this one, whose nose points that way of its frame.</summary>
    public static Quaternion LookingAwayTo(this Basis basis, Vector3 way) =>
        (basis.Orthonormalized() * Basis.LookingAt(way.Normalized(), Vector3.Up)).GetRotationQuaternion();
}
