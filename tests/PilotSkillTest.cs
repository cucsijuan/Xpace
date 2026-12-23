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
/// The same fighter, with the same computer and programs, flown by a novice, an ordinary pilot and an expert, each in
/// skies of their own after a target that turns away hard: nothing is rolled, only their hands differ, and the better
/// one lands more of what they fire.
///
/// Run: Godot --headless --fixed-fps 60 --path . res://tests/pilot_skill_test.tscn
/// Exits with 0 if every check passed.
/// </summary>
public partial class PilotSkillTest : Node
{
    private const double FightSeconds = 90;
    private static readonly double[] Levels = { 0, 0.5, 1 };
    private static readonly Vector3[] Starts = { new(-400, 150, -2500), new(500, -200, -2000), new(0, 400, -3000), new(-700, 0, -1500),
        new(300, 300, -2200), new(-200, -400, -2700), new(900, 100, -1800), new(100, 100, -2400) };

    private int _failures;

    public override async void _Ready()
    {
        var fights = new List<(double Level, ShipBody Ship, Drone Target)>();
        foreach (double level in Levels)
            foreach (Vector3 start in Starts)
            {
                var sky = new SubViewport { OwnWorld3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled };
                AddChild(sky);
                var world = new Node3D();
                sky.AddChild(world);
                world.AddChild(new Projectiles());
                var target = new Drone { Speed = 120, Health = 1e6f, Defends = false, Position = start };
                var ship = GD.Load<PackedScene>("res://scenes/ships/ai_fighter.tscn").Instantiate<ShipBody>();
                var pilot = ship.GetNode<FighterAi>("Pilot");
                pilot.UsesMissiles = false;
                pilot.FlownBy(SkillCatalog.All.Skills.ToDictionary(s => s.Id, _ => level));
                world.AddChild(ship);
                world.AddChild(target);
                fights.Add((level, ship, target));
            }
        for (int i = 0; i < 60 * 60 && fights.Any(f => !f.Ship.Computer.ScreenText().Contains("Threat warning resident")); i++)
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        int[] hitsBefore = fights.Select(f => f.Target.Hits).ToArray(), firedBefore = fights.Select(f => f.Ship.Find<LaserDevice>().PulsesFired).ToArray();
        for (int i = 0; i < FightSeconds * 60; i++)
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);

        var shares = new List<double>();
        var landed = new List<int>();
        foreach (double level in Levels)
        {
            int[] mine = Enumerable.Range(0, fights.Count).Where(i => fights[i].Level == level).ToArray();
            int[] hits = mine.Select(i => fights[i].Target.Hits - hitsBefore[i]).ToArray(), fired = mine.Select(i => fights[i].Ship.Find<LaserDevice>().PulsesFired - firedBefore[i]).ToArray();
            landed.Add(hits.Sum());
            shares.Add(hits.Sum() / Math.Max(1.0, fired.Sum()));
            GD.Print($"  skill {level:0.0}: {hits.Sum()} hits of {fired.Sum()} pulses ({100 * shares[^1]:0} %), by fight {string.Join(" ", hits.Zip(fired, (h, f) => $"{h}/{f}"))}");
        }
        Check($"the better the pilot, the more they land ({string.Join(", ", landed)} hits)", landed[0] < landed[1] && landed[1] < landed[2]);
        Check($"an expert lands more than a novice ({landed[2]} and {landed[0]} hits)", landed[2] > landed[0] * 1.2);
        Check($"and wastes less ({100 * shares[2]:0} % and {100 * shares[0]:0} %)", shares[2] > shares[0]);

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
