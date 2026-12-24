using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Xpace.Cockpit;
using Xpace.Interiors;
using Xpace.OnFoot;
using Xpace.Ship;
using Xpace.Space;
using Xpace.World;

namespace Xpace.Tests;

/// <summary>
/// The transport, a ship one can live in, in the real game: its hangar clears nobody with no docking operator; with one
/// the leaves open and the player's fighter goes in and lands on its pad, with the big ship under way and turning. They
/// get out, take the lift up, walk to the bridge and fly the big ship with the fighter aboard, go back down and leave.
/// XPACE_BIGSHIP_SHOTS=dir (in a window) writes pictures.
/// </summary>
public partial class BigShipTest : Node
{
    /// <summary>The test's second half alone: from the fighter on its pad (big_ship_aboard_test).</summary>
    [Export] public bool AboardOnly;

    private int _failures;
    private SectorHost _main;
    private ShipBody _big, _fighter;
    private StationRadio _traffic;
    private Camera3D _eye;

    public override async void _Ready()
    {
        _main = GD.Load<PackedScene>("res://scenes/main.tscn").Instantiate<SectorHost>();
        AddChild(_main);
        await Seconds(0.5);
        _main.GetNodeOrNull("GuideWindow")?.Free();
        _fighter = _main.Ship;
        foreach (Node n in _main.Sector.FindChildren("*", "", true, false).Where(n => n is Drone || n is ShipBody b && b != _fighter).ToArray())
            n.Free();       // nobody to fight here
        Release(_fighter);
        Put(_fighter, new Vector3(0, 6000, 0), Basis.Identity, Vector3.Zero);
        await Seconds(0.1);
        _big = GD.Load<PackedScene>("res://scenes/ships/transport_01.tscn").Instantiate<ShipBody>();
        _big.Position = _fighter.Position + new Vector3(-120, 0, 0);
        ulong before = Time.GetTicksMsec();
        _main.Sector.AddChild(_big);
        GD.Print($"     made in {Time.GetTicksMsec() - before} ms");
        await Seconds(0.5);
        _traffic = _big.GetNode<StationRadio>("Traffic");
        var desk = DutyPost.Of(_big, DutyPost.DockingOperator);
        HangarDock[] docks = _traffic.Docks.ToArray();
        Check($"its hangar: {docks.Length} docks, {docks.Sum(d => d.Pads.Count)} pads, doors shut", docks.Length == 2 && docks.All(d => d.Pads.Count == 1 && d.Door is LeafDoor { At: 0 }));
        LandingPad pad = docks[0].Pads[0];
        Check($"the fighter fits ({_fighter.Bounds.Size})", pad.Fits(_fighter) && pad.Carrier == _big);
        Check($"{_big.SolidBoxes.Length} hitboxes, {_big.Bounds.Size}", _big.SolidBoxes.Length == 24);
        await Views("shut");

        if (AboardOnly)
        {
            // Already on its pad, the big ship under way: what follows of the test
            Hire();
            Check("a fighter starts on a pad", _traffic.Berth(_fighter.Device<RadioDevice>()));
            await UnderWay();
            await Aboard(docks[0], docks[0].Pads[0], desk);
            Finish();
            return;
        }

        // Nobody at the desk
        var radio = _fighter.Device<RadioDevice>();
        var heard = new List<string>();
        radio.MessageHeard += (from, text, speech) => heard.Add(text);
        radio.Ask(RadioRequest.Docking, _traffic);
        await Seconds(1.5);
        Check($"no operator: nobody is cleared ({heard.LastOrDefault()})", radio.Dock == 0 && heard.Any(h => h.Contains("operator")) && !docks[0].IsOpen);
        Hire();
        Check("someone hired is at the post, on the ship's list and to be seen", desk.Crewed && Crews.At(_big.People, CrewPost.DockingOperator) != null);
        heard.Clear();
        radio.Ask(RadioRequest.Docking, _traffic);
        await Seconds(1.5);
        Check($"an operator at the desk: cleared ({heard.LastOrDefault()})", radio.Dock > 0 && radio.Pad == 1);
        if (radio.Dock == 0)
        {
            Finish();
            return;
        }
        HangarDock dock = docks.First(d => d.Number == radio.Dock);
        pad = dock.Pads[0];
        Check("its leaves open", dock.IsOpen && await Until(() => dock.Door.At >= 1, 12));
        await Seconds(0.3);
        await Views("open");

        // Under way and turning, the fighter comes in through the mouth, keeping up with it
        await UnderWay();
        GD.Print($"     the big ship at {_big.LinearVelocity.Length():0.0} m/s, turning {Mathf.RadToDeg(_big.AngularVelocity.Length()):0.0} deg/s");
        float hull = Hull(_fighter).Left;
        bool taken = await FlyIn(dock, pad);
        Check($"in through the mouth and onto the pad of a ship at {_big.LinearVelocity.Length():0} m/s (hull {Hull(_fighter).Left:0} of {hull:0})", taken && Hull(_fighter).Left >= hull);
        Check("docked, the leaves shut behind it", await Until(() => pad.Docks(_fighter) && !dock.IsOpen, 8) && await Until(() => dock.Door.At <= 0, 12));
        Transform3D held = Rel(_fighter);
        float drift = 0;
        for (int i = 0; i < 120; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            drift = Mathf.Max(drift, Rel(_fighter).Origin.DistanceTo(held.Origin));
        }
        Check($"it rides along, still on its pad ({drift * 1000:0.0} mm)", drift < 0.005f);

        Finish();
    }

    private async Task UnderWay()
    {
        _big.ControlsSource = () => new PilotControls { Throttle = 0.2f, Yaw = 0.3f };
        if (AboardOnly)         // no need to wait for its computer: the thrusters take the controls straight
            _big.LinearVelocity = _big.GlobalBasis * new Vector3(0, 0, -30);
        else
            await Until(() => _big.Computer.ScreenText().Contains("Radio resident"), 60);
        await Seconds(4);
    }

    // From the fore pad's nose to the lift: between the wing and the wall, and round the operator's desk
    private static readonly Vector3[] RoundTheDesk = { new(-4.2f, -9.6f, -15), new(-4.2f, -9.6f, -1), new(2, -9.6f, 2), new(2, -9.6f, 12) };

    private async Task Aboard(HangarDock dock, LandingPad pad, DutyPost desk)
    {
        // Out of the seat, in the hangar of a ship under way
        var seat = _fighter.FindChildren("*", "", true, false).OfType<ShipSeat>().First();
        seat.Leave(pad);
        await Seconds(1);
        Walker walker = Walker.Local;
        Check($"out of the fighter, standing on the deck ({_big.ToLocal(walker.GlobalPosition)})", walker != null && walker.IsOnFloor() && Mathf.Abs(_big.ToLocal(walker.GlobalPosition).Y + 9.6f) < 0.2f);
        Vector3 stood = _big.ToLocal(walker.GlobalPosition);
        await Seconds(2);
        Check($"still while it flies and turns ({_big.ToLocal(walker.GlobalPosition).DistanceTo(stood) * 1000:0} mm)", _big.ToLocal(walker.GlobalPosition).DistanceTo(stood) < 0.02f);
        Shot("hangar_foot");
        Passage lift = _big.GetNode<Passage>("Hangar/Lift");
        foreach (Vector3 way in RoundTheDesk)
            await WalkTo(walker, _big.ToGlobal(way), 10);
        await WalkTo(walker, lift.GlobalPosition, 10);
        Check($"at the lift ({walker.Prompt})", walker.Prompt.Contains("lift"));
        Shot("hangar_lift");
        walker.Offered?.Use(walker);
        await Seconds(1);
        ShipInterior inside = ShipInterior.Shown;
        Check($"up in the ship ({inside?.At(walker.GlobalPosition)?.Id})", inside?.Ship == _big && walker.IsOnFloor() && inside.At(walker.GlobalPosition)?.Id == "lift");
        await Views(null);

        ShipSeat helm = inside.Root.FindChildren("*", "", true, false).OfType<ShipSeat>().First();
        walker.MoveTo(inside.Root, new Transform3D(Basis.Identity, helm.Exit.GlobalPosition));
        await Seconds(0.5);
        helm.Use(walker);
        await Seconds(1);
        Check("at the big ship's controls", helm.Pilot.Seated && _big.ControlsSource != null && _main.Sector.Ship == _big);
        Shot("bridge_helm");
        // Away from the station's mass, the cruise's own key, as a player presses it
        ShipState moored = _big.State;
        _big.State = moored with { Position = moored.Position + new Vector3(0, 60000, 0) };
        await Seconds(1);
        Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = Key.Y, Pressed = true });
        await Seconds(0.3);
        Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = Key.Y, Pressed = false });
        CruiseDevice cruise = _big.Device<CruiseDevice>();
        Check("its key turns the cruise on, and leaves the pilot in the seat", helm.Pilot.Seated && await Until(() => cruise.On, cruise.Spec.SpoolSeconds + 3) && helm.Pilot.Seated);
        cruise.TakeOver(new GeneratorState(), _big);
        _big.State = moored;
        await Seconds(0.5);
        float speed = _big.LinearVelocity.Length();
        Input.ActionPress("throttle_up");
        await Seconds(3);
        Input.ActionRelease("throttle_up");
        await Seconds(4);
        Check($"it flies, the fighter aboard ({speed:0} -> {_big.LinearVelocity.Length():0} m/s)", _big.LinearVelocity.Length() > speed + 5 && pad.Docks(_fighter));
        Input.ActionPress("throttle_down");         // slower before getting up: the clamps let go of nothing while it pushes hard
        await Seconds(1.6);
        Input.ActionRelease("throttle_down");
        helm.GetUp();
        await Seconds(0.5);

        // Down again and away
        walker = Walker.Local;
        Passage down = inside.Root.FindChildren("*", "", true, false).OfType<Passage>().First();
        walker.MoveTo(inside.Root, inside.Root.GlobalTransform.AffineInverse() * down.GlobalTransform.TranslatedLocal(new Vector3(0, 0, -0.8f)));
        await Seconds(0.5);
        walker.Offered?.Use(walker);
        await Seconds(1);
        Check("down in the hangar", ShipInterior.Shown == null && _big.IsAncestorOf(walker) && walker.IsOnFloor());

        // The operator gone, only somebody at the desk can open
        string me = Universe.Current.LocalPilotId, worker = Crews.At(_big.People, CrewPost.DockingOperator);
        Check("the player is on the ship's list, in the hangar", Crews.Member(_big.People, me)?.Compartment == "hangar" && Crews.At(_big.People, CrewPost.Pilot) == null);
        Crews.Leave(_big.People, worker);
        _big.People.Told();
        await Seconds(0.1);
        Check("the operator gone: the hangar has nobody to work it", !_traffic.Manned);
        await WalkTo(walker, _big.ToGlobal(RoundTheDesk[3]), 10);
        await WalkTo(walker, _big.ToGlobal(RoundTheDesk[2]), 10);
        await WalkTo(walker, _big.ToGlobal(RoundTheDesk[1]), 10);
        await WalkTo(walker, desk.GlobalPosition, 10);
        Check("a player at the desk works it", _traffic.Manned && !desk.Crewed);
        Check("and is at the post on the ship's list", await Until(() => Crews.At(_big.People, CrewPost.DockingOperator) == me, 1));
        await WalkTo(walker, _big.ToGlobal(RoundTheDesk[1]), 10);
        Check("away from it, no longer", await Until(() => Crews.At(_big.People, CrewPost.DockingOperator) == null, 1) && Crews.Take(_big.People, CrewPost.DockingOperator, worker));
        _big.People.Told();
        await WalkTo(walker, _big.ToGlobal(RoundTheDesk[1]), 10);
        await WalkTo(walker, _big.ToGlobal(RoundTheDesk[0]), 10);
        await WalkTo(walker, seat.ExitPoint, 10);
        Check($"at the fighter ({walker.Prompt})", walker.Prompt.Contains("board"));
        seat.Board();
        await Seconds(0.5);
        Check("in the fighter's seat", _fighter.FindChildren("*", "", true, false).OfType<Pilot>().First().Seated);
        var radio = _fighter.Device<RadioDevice>();
        radio.AskLaunch();
        Check("cleared for launch, the leaves open", await Until(() => dock.IsOpen, 3));
        Check($"the clamps let it go once the leaves are out of the way and the ship flies steady", await Until(() => !_fighter.Held, 40) && dock.Door.At >= 0.98f && pad.Steady);
        float hull = Hull(_fighter).Left;
        bool away = await FlyOut(dock);
        Check($"and it is out (hull {Hull(_fighter).Left:0} of {hull:0})", away && Hull(_fighter).Left >= hull);
        Check("the leaves shut", await Until(() => !dock.IsOpen, 4) && await Until(() => dock.Door.At <= 0, 12));
    }

    // ---------- flying the fighter by hand: its velocity set each step, what it meets worked out as always ----------

    private async Task<bool> FlyIn(HangarDock dock, LandingPad pad)
    {
        var path = new[] { new Vector3(60, 0, 0), new Vector3(30, 0, 0), new Vector3(14, 0, 0) };
        Vector3 rest = _big.ToLocal(pad.GlobalTransform * pad.Rest(_fighter).Origin);
        Basis nose = _big.GlobalBasis.Inverse() * pad.GlobalBasis;
        float over = rest.Y + 2.8f;
        Put(_fighter, _big.ToGlobal(new Vector3(70, over, rest.Z)), _big.GlobalBasis * nose, _big.LinearVelocity);
        foreach (Vector3 p in path.Append(rest + new Vector3(0, 2.6f, 0)).Append(rest))
        {
            Vector3 to = p == path[0] || p == path[1] || p == path[2] ? new Vector3(p.X, over, rest.Z) : p;
            if (!await Go(to, nose, p == rest ? 1.5f : 8, () => pad.HeldShip == _fighter))
                return false;
            if (pad.HeldShip == _fighter)
                return true;
        }
        return await Until(() => pad.HeldShip == _fighter, 1);
    }

    private async Task<bool> FlyOut(HangarDock dock)
    {
        Vector3 at = _big.ToLocal(_fighter.GlobalPosition);
        return await Go(new Vector3(70, at.Y, at.Z), _big.GlobalBasis.Inverse() * _fighter.GlobalBasis, 8, () => false);
    }

    private async Task<bool> Go(Vector3 to, Basis nose, float speed, Func<bool> done)
    {
        for (int i = 0; i < 60 * 20; i++)
        {
            if (done())
                return true;
            Vector3 here = _big.ToLocal(_fighter.GlobalPosition), way = to - here;
            if (way.Length() < speed / 50)
                return true;
            Vector3 local = way.Normalized() * Mathf.Min(speed, way.Length() * 60);
            _fighter.State = new ShipState
            {
                Position = _fighter.GlobalPosition,
                Orientation = (_big.GlobalBasis * nose).Orthonormalized().GetRotationQuaternion(),
                Velocity = _big.VelocityAt(_fighter.GlobalPosition) + _big.GlobalBasis * local,
                AngularVelocity = _big.AngularVelocity,
            };
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        }
        GD.Print($"     stuck at {_big.ToLocal(_fighter.GlobalPosition)} on the way to {to}");
        return false;
    }

    private async Task WalkTo(Walker walker, Vector3 to, double seconds)
    {
        Vector3 local = _big.ToLocal(to);
        for (int i = 0; i < seconds * 60; i++)
        {
            Vector3 way = local - _big.ToLocal(walker.GlobalPosition);
            way.Y = 0;
            if (way.Length() < 0.5f)
                break;
            Vector3 ahead = walker.GlobalBasis.Inverse() * (_big.GlobalBasis * way);
            walker.LookYaw = Mathf.Atan2(-ahead.X, -ahead.Z);
            Input.ActionPress(OnFootInput.Forward);
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        }
        Input.ActionRelease(OnFootInput.Forward);
        await Seconds(0.3);
    }

    private Transform3D Rel(Node3D node) => _big.GlobalTransform.AffineInverse() * node.GlobalTransform;

    private static ShipHull Hull(ShipBody ship) => ship.Find<ShipHull>();

    // Out of whatever pad it started on
    private static void Release(ShipBody ship)
    {
        ship.Holder = null;
    }

    private static void Put(ShipBody ship, Vector3 at, Basis turn, Vector3 velocity) =>
        ship.State = new ShipState { Position = at, Orientation = turn.Orthonormalized().GetRotationQuaternion(), Velocity = velocity };

    // ---------- pictures ----------

    private static string Dir => System.Environment.GetEnvironmentVariable("XPACE_BIGSHIP_SHOTS");

    private async Task Views(string name)
    {
        if (string.IsNullOrEmpty(Dir) || name == null)
            return;
        Camera3D before = _main.View.GetCamera3D();
        _eye = new Camera3D { Fov = 60, Far = 20000 };
        _big.AddChild(_eye);
        foreach (var (what, from, to) in new[]
                 {
                     ("side", new Vector3(75, 12, -25), new Vector3(10, -3, 5)), ("mouth", new Vector3(45, -4, 3), new Vector3(0, -5, 3)),
                     ("inside", new Vector3(15, -5, 22), new Vector3(-2, -7, -8)), ("far", new Vector3(150, 50, 130), Vector3.Zero),
                     ("back", new Vector3(-30, 20, 140), new Vector3(0, 0, 20)),
                 })
        {
            _eye.Position = from;
            _eye.LookAt(_big.ToGlobal(to), _big.GlobalBasis.Y);
            _eye.MakeCurrent();
            await Seconds(0.3);
            Shot($"{name}_{what}");
        }
        before?.MakeCurrent();
        _eye.QueueFree();
    }

    private void Shot(string name)
    {
        if (!string.IsNullOrEmpty(Dir) && DisplayServer.GetName() != "headless")
            GetViewport().GetTexture().GetImage().SavePng($"{Dir}/{name}.png");
    }

    private void Finish()
    {
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private void Hire() => Check("an operator comes aboard", _big.People.Enlist(CrewPost.DockingOperator) != null);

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
