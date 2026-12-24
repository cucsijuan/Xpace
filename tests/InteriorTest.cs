using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Xpace.Cockpit;
using Xpace.Interiors;
using Xpace.OnFoot;
using Xpace.Ship;
using Xpace.Space;

namespace Xpace.Tests;

/// <summary>
/// A ship's inside, in the real game: a freighter with the transport's interior. Someone on foot inside walks the
/// corridor from one end to the other, through the doors of every room and up to the captain's seat; they sit at the
/// controls and fly the ship, and get up while it goes. Where no window is in view the sector isn't drawn; on the
/// bridge it is, from where the eye is. XPACE_INTERIOR_SHOTS=dir (in a window) writes pictures.
/// </summary>
public partial class InteriorTest : Node
{
    private int _failures;
    private ShipInterior _inside;
    private Walker _walker;

    public override async void _Ready()
    {
        var main = GD.Load<PackedScene>("res://scenes/main.tscn").Instantiate<SectorHost>();
        AddChild(main);
        await Seconds(0.5);
        main.GetNodeOrNull("GuideWindow")?.Free();
        main.Ship.GetNode<Pilot>("Pilot").Stand();
        var ship = GD.Load<PackedScene>("res://scenes/ships/ai_freighter.tscn").Instantiate<ShipBody>();
        ship.GetNode("Pilot").Free();
        _inside = new ShipInterior { Name = "Interior", Scene = GD.Load<PackedScene>("res://scenes/interiors/transport_01_interior.tscn"),
                                     Outside = new[] { ship.GetNode<Node3D>("Exterior") } };
        ship.AddChild(_inside);
        ship.Position = main.Ship.Position + new Vector3(300, 40, -400);
        main.Sector.AddChild(ship);
        await Seconds(0.5);

        ulong before = Time.GetTicksMsec();
        Check("the interior is made", _inside.Load());
        GD.Print($"     in {Time.GetTicksMsec() - before} ms");
        string rooms = string.Join(" ", _inside.Compartments.Select(c => c.Id));
        Check($"its rooms: {rooms}", _inside.Compartments.Count == 10);
        _walker = GD.Load<PackedScene>("res://scenes/characters/walker.tscn").Instantiate<Walker>();
        main.Sector.AddChild(_walker);
        _inside.Admit(_walker, At(0, 25, 0));
        Check("on foot in it, its camera the view of its own world", _walker.Camera.Current && _inside.World.GetCamera3D() == _walker.Camera &&
              _walker.GetWorld3D() != ship.GetWorld3D() && _walker.GetWorld3D() == _inside.World.FindWorld3D());
        Check("it stands on the deck", await Until(() => _walker.IsOnFloor(), 2) && Mathf.Abs(_walker.Position.Y - 3.2f) < 0.15f);
        GD.Print($"     at {_walker.Position}");
        await Seconds(1);
        Shot("0_corridor");
        float arm = _walker.Camera.GlobalPosition.DistanceTo(_walker.Pitch.GlobalPosition);
        Check($"the camera behind them in the corridor ({arm:0.0} m)", arm > 1.5f);
        Check("no window in view: the sector isn't drawn", !_inside.WindowInView && ship.GetViewport().Disable3D);

        Enclosed();

        foreach (Compartment c in _inside.Compartments)
        {
            if (c.Kind is "corridor" or "bridge")
                continue;
            // From the corridor in front of its door, straight in
            int side = Math.Sign(c.Position.X);
            float door = _inside.Root.FindChildren("*", "", true, false).OfType<AutoDoor>().Select(d => d.GetParent().GetParent<Node3D>())
                .Where(d => Mathf.Abs(d.GlobalPosition.X) < 0.1f && Mathf.Abs(d.GlobalPosition.Z) < 26 && (d.GlobalBasis * Vector3.Forward).X * side > 0.5f)
                .Select(d => d.GlobalPosition.Z).OrderBy(z => Mathf.Abs(z - c.Position.Z)).First();
            _walker.MoveTo(_inside.Root, At(0, door, side > 0 ? -90 : 90));
            await Seconds(0.2);
            await Walk(1.6);
            Check($"into {c.Title} ({_walker.Position})", c.Holds(_walker.Position) && _walker.IsOnFloor());
            if (c.Id is "engineering" or "quarters" or "galley" or "lift")
            {
                _walker.LookYaw += side * 0.6f;
                await Seconds(0.6);
                Shot("1_" + c.Id);
            }
        }

        // To the bridge, down the corridor and round the captain's platform
        _walker.MoveTo(_inside.Root, At(0, 0, 0));
        await Seconds(0.2);
        await Walk(10.5);
        Check($"along the corridor to its fore end ({_walker.Position.Z:0.0})", _walker.Position.Z < -26);
        _walker.MoveTo(_inside.Root, At(5, -25.5f, 0));
        await Seconds(0.2);
        await Walk(2.2);
        Check($"onto the bridge ({_walker.Position})", _inside.At(_walker.Position)?.Id == "bridge" && _walker.IsOnFloor());
        await Seconds(1);
        Shot("2_bridge");
        Check("its windows in view: the sector is drawn, seen from here", _inside.WindowInView && !ship.GetViewport().Disable3D &&
              ship.GetViewport().GetCamera3D() == _inside.Eye);
        Transform3D expected = ship.GlobalTransform * _walker.Camera.GlobalTransform;
        Check("from the same place and way", _inside.Eye.GlobalPosition.DistanceTo(expected.Origin) < 0.05f && _inside.Eye.GlobalBasis.Z.AngleTo(expected.Basis.Z) < 0.01f);

        // Up the platform's steps, to the captain's seat
        ShipSeat seat = _inside.Root.FindChildren("*", "", true, false).OfType<ShipSeat>().First();
        _walker.MoveTo(_inside.Root, At(4.5f, -30.7f, 90));
        await Seconds(0.2);
        await Walk(0.85);
        Check($"up the steps of the captain's platform ({_walker.Position})", _walker.Position.Y > 3.9f && _walker.IsOnFloor());
        _walker.MoveTo(_inside.Root, new Transform3D(Basis.Identity, seat.Exit.GlobalPosition));
        await Seconds(0.5);
        Check($"beside the captain's seat ({_walker.Prompt})", _walker.Prompt.Contains("sit"));
        Shot("3_seat");
        seat.Use(_walker);
        await Seconds(0.5);
        Check("sitting at the controls", seat.Pilot.Seated && _walker.Seated && ship.ControlsSource != null &&
              _inside.World.GetCamera3D() == seat.Pilot.GetNode<Camera3D>("Camera3D"));
        await Until(() => ship.Computer.ScreenText().Contains("Radio resident"), 60);
        await Seconds(1);
        Shot("4_helm");
        Vector3 from = ship.GlobalPosition;
        for (int i = 0; i < 90; i++)
        {
            Input.ActionPress("throttle_up");
            await Seconds(1 / 60.0);
        }
        Input.ActionRelease("throttle_up");
        await Seconds(3);
        float speed = ship.LinearVelocity.Length();
        Check($"it flies from there ({speed:0} m/s)", speed > 5);
        seat.GetUp();
        await Seconds(1);
        Check("on foot again", !seat.Pilot.Seated && Walker.Local == _walker && _walker.Camera.Current && _walker.IsOnFloor());
        Check($"the ship goes on ({ship.LinearVelocity.Length():0} m/s)", ship.LinearVelocity.Length() > speed * 0.8f);
        Vector3 stood = _walker.Position;
        await Seconds(1);
        Check("and they stand still in it", _walker.Position.DistanceTo(stood) < 0.01f);
        Shot("5_up");

        _inside.Leave();
        Check("out of it: the sector is drawn as before", !ship.GetViewport().Disable3D && !_inside.Eye.Current);
        Finish();
    }

    private static Transform3D At(float x, float z, float yaw) => new(new Basis(Vector3.Up, Mathf.DegToRad(yaw)), new Vector3(x, 3.25f, z));

    // Nobody can walk out of it into nothing: deck on both sides of every door that opens, and a wall whichever way one looks
    private void Enclosed()
    {
        PhysicsDirectSpaceState3D space = _walker.GetWorld3D().DirectSpaceState;
        bool Hits(Vector3 from, Vector3 to) => space.IntersectRay(PhysicsRayQueryParameters3D.Create(from, to, WalkSurface.Layer)).Count > 0;
        var nowhere = new System.Collections.Generic.List<string>();
        int doors = 0;
        foreach (AutoDoor door in _inside.Root.FindChildren("*", "", true, false).OfType<AutoDoor>().Where(d => !d.Locked))
        {
            Node3D model = door.GetParent<Node3D>();
            MeshInstance3D[] leaves = door.Meshes.Select(m => model.FindChild(m, true, false) as MeshInstance3D).Where(m => m != null).ToArray();
            Vector3 middle = leaves.Aggregate(Vector3.Zero, (sum, m) => sum + m.GlobalTransform * m.GetAabb().GetCenter()) / leaves.Length;
            Vector3 through = model.GetParent<Node3D>().GlobalBasis.Z.Normalized();
            doors++;
            foreach (int side in new[] { -1, 1 })
                if (!Hits(middle + through * side * 1.2f, middle + through * side * 1.2f + Vector3.Down * 3))
                    nowhere.Add($"{model.GetParent().Name} at {middle}");
        }
        Check($"{doors} doors, deck on both sides of each{(nowhere.Count > 0 ? ", but not " + string.Join("; ", nowhere) : "")}", doors > 8 && nowhere.Count == 0);

        var gaps = new System.Collections.Generic.List<string>();
        foreach (Compartment c in _inside.Compartments)
            for (float z = c.Box.Position.Z + 2.5f; z < c.Box.End.Z; z += 2.5f)
            {
                Vector3 eye = c.GlobalTransform * new Vector3(0, 1, z);
                for (int i = 0; i < 72; i++)
                {
                    Vector3 way = Vector3.Forward.Rotated(Vector3.Up, Mathf.Tau * i / 72);
                    if (!Hits(eye, eye + way * 80))
                        gaps.Add($"{c.Id} from {eye} to {i * 5} deg");
                }
            }
        Check($"walls all round every room{(gaps.Count > 0 ? $", but {gaps.Count} gaps: " + string.Join("; ", gaps.Take(6)) : "")}", gaps.Count == 0);
    }

    private async Task Walk(double seconds)
    {
        Input.ActionPress(OnFootInput.Forward);
        await Seconds(seconds);
        Input.ActionRelease(OnFootInput.Forward);
        await Seconds(0.2);
    }

    private void Finish()
    {
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private void Shot(string name)
    {
        string dir = System.Environment.GetEnvironmentVariable("XPACE_INTERIOR_SHOTS");
        if (!string.IsNullOrEmpty(dir) && DisplayServer.GetName() != "headless")
            GetViewport().GetTexture().GetImage().SavePng($"{dir}/{name}.png");
    }

    private void Check(string what, bool ok)
    {
        GD.Print((ok ? "ok   " : "FAIL ") + what);
        if (!ok)
            _failures++;
    }

    private async Task<bool> Until(Func<bool> done, double seconds)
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
        for (int i = 0; i < seconds * Engine.PhysicsTicksPerSecond; i++)
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
    }
}
