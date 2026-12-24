using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Xpace.Interiors;
using Xpace.OnFoot;
using Xpace.Ship;
using Xpace.Space;
using Xpace.World;

namespace Xpace.Tests;

/// <summary>
/// Escape pods in the real game:
///
///   - a freighter's hull gives way: it doesn't blow up at once; its pilot leaves in a pod, seen flying away from it on its
///     engine, before it does;
///   - a player aboard a transport as its hull gives way is told, gets to a hatch and leaves in a pod: a small ship with an
///     engine of its own, which answers their controls; whoever else was aboard gets away in another; the fighter in the
///     hangar goes with the ship;
///   - docked at a station, their fighter is there again, whole and with its weapons;
///   - lost in the pod, the insurer's ship is the one they had.
///
/// XPACE_POD_SHOTS=dir (in a window) writes pictures.
/// Run: Godot --headless --fixed-fps 60 --path . res://tests/escape_pod_test.tscn
/// Exits with 0 if every check passed.
/// </summary>
public partial class EscapePodTest : Node
{
    private int _failures;
    private SectorHost _main;
    private Universe _universe;
    private ShipBody _own;

    public override async void _Ready()
    {
        try
        {
            _universe = Universe.Current;
            _universe.Forget();
            _main = GD.Load<PackedScene>("res://scenes/main.tscn").Instantiate<SectorHost>();
            AddChild(_main);
            await Seconds(0.5);
            _main.GetNodeOrNull("GuideWindow")?.Free();
            _own = _main.Ship;
            foreach (CargoShipRecord other in _universe.State.CargoShips.Values)
                other.NextLook = 1e12;
            await Freighter();
            await Transport();
        }
        catch (Exception e)
        {
            GD.PrintErr(e);
            _failures++;
        }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private async Task Freighter()
    {
        var view = _main.GetNode<CargoView>("CargoView");
        UniverseState state = _universe.State;
        CargoShipRecord record = state.CargoShips["ALPHA-1-1"];
        ShipModel model = GD.Load<ShipModel>(record.Model);
        // (a test's universe has no people of its own)
        state.People["person-t"] = new PersonRecord { Id = "person-t", First = "Tess", Last = "Ray", Livelihood = nameof(Livelihood.Crew), Line = -1, Employer = record.Owner };
        Crews.Board(record, "person-t", CrewPost.Pilot);
        Crews.Take(record, CrewPost.Pilot, "person-t");
        // Under way, a few km off the station
        CargoShips.Follow(record, model, "sector_01", new Vector3(9000, 0, 9000), _universe.Book.Find("QUARTZ"), state, _universe.Book, _universe.Account);
        state.CargoShips["ALPHA-1-1"].State = CargoShipRecord.Returning;
        ShipBody ship = null;
        Check("a freighter under way is shown", await Until(() => view.Shown.TryGetValue(record.Id, out ship), 5));
        if (ship == null)
            return;
        await Seconds(1);
        string pilot = Crews.At(record, CrewPost.Pilot);
        var before = state.CargoShips.Keys.ToHashSet();
        ship.Find<ShipHull>().Burn(ship.Find<ShipHull>().Left + 60);        // (its shield down)
        Check($"its hull gives way: a wreck, that holds together {ship.BreakUpSeconds:0.0} s", ship.Wrecked && !ship.BrokenUp && ship.BreakUpSeconds is > 10 and < 11.5);
        CargoShipRecord pod = null;
        Check("its pilot gets into a pod", await Until(() => (pod = state.CargoShips.Values.FirstOrDefault(s => !before.Contains(s.Id))) != null, 3) && Crews.At(pod, CrewPost.Pilot) == pilot);
        if (pod == null)
            return;
        ShipBody small = null;
        Check($"which is seen leaving before it breaks up ({ship.DownFor:0.0} s)", await Until(() => view.Shown.TryGetValue(pod.Id, out small), 8) && !ship.BrokenUp);
        if (small == null)
            return;
        float near = small.GlobalPosition.DistanceTo(ship.GlobalPosition);
        Check($"from beside the hull ({near:0} m off), {small.Bounds.Size} m", near is > 5 and < 400 && small.Bounds.Size.Z < 4);
        Look(small, ship);
        await Seconds(1);
        Shot("freighter_pod");
        Check("the wreck then blows up", await Until(() => ship.BrokenUp, 12) && !small.Wrecked);
        await Seconds(3);
        Check($"the pod goes on ({small.LinearVelocity.Length():0} m/s, {small.GlobalPosition.DistanceTo(ship.GlobalPosition):0} m off), for {pod.Going}", small.IsInsideTree() && small.GlobalPosition.DistanceTo(ship.GlobalPosition) > near);
        // Shot down, whoever is in it is dead
        small.Find<ShipHull>().Hit(1000);
        Check("shot down, its pilot is dead", await Until(() => !state.CargoShips.ContainsKey(pod.Id), 3) && !state.People.ContainsKey(pilot));
    }

    private async Task Transport()
    {
        _own.Holder = null;
        string had = _universe.Me.Ship.Hull, mounted = _own.Fitted;
        float whole = _own.Find<ShipHull>().Integrity;
        _own.State = new ShipState { Position = new Vector3(0, 6000, 0), Orientation = Quaternion.Identity };
        await Seconds(0.2);
        var big = GD.Load<PackedScene>("res://scenes/ships/transport_01.tscn").Instantiate<ShipBody>();
        big.Position = _own.Position + new Vector3(-150, 0, 0);
        _main.Sector.AddChild(big);
        await Seconds(0.5);
        PersonRecord hand = big.People.Enlist(CrewPost.DockingOperator);
        Check("the player's fighter in a transport's hangar, an operator aboard", hand != null && big.GetNode<StationRadio>("Traffic").Berth(_own.Device<RadioDevice>()));
        await Seconds(0.5);
        var seat = _own.FindChildren("*", "", true, false).OfType<ShipSeat>().First();
        seat.Leave((LandingPad)_own.Holder);
        await Seconds(0.3);
        Walker walker = Walker.Local;
        var interior = big.Find<ShipInterior>();
        interior.Load();
        PodHatch[] hatches = interior.Root.FindChildren("*", "", true, false).OfType<PodHatch>().ToArray();
        Check($"{hatches.Length} hatches, one to each bay", hatches.Select(h => h.Bay).OrderBy(b => b).SequenceEqual(big.Spec.Pods.Select(p => p.Id).OrderBy(b => b)));
        PodHatch hatch = hatches.First(h => h.Bay == "pod_4");
        interior.Admit(walker, new Transform3D(new Basis(Vector3.Up, -Mathf.Pi / 2), hatch.GlobalPosition + new Vector3(-1.2f, 0.1f, 0)));
        await Seconds(0.7);
        Check($"in the pods' room ({interior.At(walker.Position)?.Title}), its hatches shut", interior.At(walker.Position)?.Id == "pods" && walker.IsOnFloor() && walker.Offered == null);
        Shot("room");
        big.LinearVelocity = new Vector3(0, 0, -80);

        big.Find<ShipHull>().Destroy();
        await Seconds(0.5);
        Check($"the hull gives way: {big.BreakUpSeconds:0} s; the player is still aboard", big.Wrecked && !big.BrokenUp && ShipInterior.Shown == interior && !_own.Wrecked);
        Check($"the hatch opens ({walker.Prompt})", walker.Offered is PodHatch);
        Shot("alarm");
        CargoShipRecord other = _universe.State.CargoShips.Values.FirstOrDefault(s => Crews.Member(s, hand.Id) != null);
        Check($"the operator gets to one too, from the hangar: a pod for {other?.Going}", other is { Phase: CargoShipRecord.Boarding });
        big.PodsGone.Add("pod_4");
        (walker.Offered as PodHatch)?.Use(walker);
        await Seconds(0.2);
        Check("a pod that is gone takes nobody", ShipInterior.Shown == interior && _universe.Me.Ship.Escaped == "");
        big.PodsGone.Remove("pod_4");
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        Escapes.Ask(big, "pod_4");
        await Seconds(0.2);
        Check("in it, the player is out of the ship and at its controls", ShipInterior.Shown == null && _main.Vessel == _own && await Until(() => seat.Taken, 1) && Walker.Local == null);
        Check($"their ship is the pod: {_own.Mass:0} kg, {_own.Bounds.Size} m, hull {_own.Find<ShipHull>().Left}, engine {_own.Device<EngineDevice>().Spec.Model}, no weapons",
              _own.Mass == 6000 && _own.Bounds.Size.Z < 4 && _own.Find<ShipHull>().Left == 100 && _own.Device<EngineDevice>().Spec.Model == "P-6" && _own.Device<CruiseDevice>().Spec.Model == "G-05" && _own.Fitted == "");
        float off = _own.GlobalPosition.DistanceTo(big.GlobalPosition);
        Check($"clear of the hull ({off:0} m from its middle), going as it goes ({(_own.LinearVelocity - big.LinearVelocity).Length():0} m/s from it)", !_own.Held && off is > 25 and < 80 && (_own.LinearVelocity - big.LinearVelocity).Length() < 25);
        _own.ControlsSource = () => new PilotControls { Throttle = 1 };
        await Seconds(6);
        Check($"it answers the controls ({(_own.LinearVelocity - big.LinearVelocity).Length():0} m/s from the wreck)", (_own.LinearVelocity - big.LinearVelocity).Length() > 30);
        Look(_own, big);
        await Seconds(0.1);
        Shot("own_pod");
        big.BreakUp(1);
        await Seconds(2.5);
        Check($"the ship breaks up; the pod is whole ({_own.Find<ShipHull>().Left:0})", big.BrokenUp && !_own.Wrecked && _own.Find<ShipHull>().Left == 100);
        big.QueueFree();

        // To a station
        StationRadio alpha = StationRadio.Called("ALPHA");
        RadioDevice radio = _own.Device<RadioDevice>();
        _own.ControlsSource = () => default;
        _universe.Me.Credits = 10000;
        HangarDock dock = alpha.Docks.First();
        Place(dock.GlobalTransform * new Transform3D(Basis.Identity, new Vector3(0, 0, 500)));
        await Seconds(0.5);
        radio.Ask(RadioRequest.Docking, alpha);
        Check("cleared at a station", await Until(() => radio.Dock > 0 && radio.Pad > 0, 5));
        dock = alpha.Docks.First(d => d.Number == radio.Dock);
        LandingPad pad = dock.PadNumbered(radio.Pad);
        Check("the door opens", await Until(() => dock.Door.At >= dock.PassableAt, 20));
        Place((pad.GlobalTransform * pad.Rest(_own)).TranslatedLocal(new Vector3(0, 1.5f, 0)));
        Check("down on the pad", await Until(() => pad.Docks(_own), 12));
        Check("their own ship is there, as good as the one they lost", await Until(() => _universe.Me.Ship.Escaped == "" && _own.Spec.ResourcePath == had, 2) && _own.Shell == null &&
              _own.Find<ShipHull>().Left == whole && _own.Fitted == mounted && _own.Bounds.Size.Z > 8 && _own.Device<EngineDevice>().Spec.Model != "P-6");
        InsuranceRules rules = InsuranceRules.Current;
        Check($"the insurer charges little for it ({_universe.Me.InsurerTook} cr)", rules.AfterPod < rules.Rescue && _universe.Me.InsurerTook == rules.AfterPod && _universe.Me.Credits == 10000 - rules.AfterPod);
        await Seconds(0.5);
        Check($"standing on the pad ({_own.GlobalPosition.DistanceTo((pad.GlobalTransform * pad.Rest(_own)).Origin):0.00} m off)", pad.State == LandingPad.PadState.Docked && pad.Docks(_own));

        // Lost in a pod
        _own.Holder = null;
        Place(new Transform3D(Basis.Identity, dock.GlobalTransform * new Vector3(0, 0, 900)));
        Escapes.Take(_universe.Me, GD.Load<ShipSpec>("res://assets/ship/hulls/hull_transport.tres").Pods[0]);
        await Seconds(0.3);
        Check("in a pod again", _own.Shell != null);
        _own.Find<ShipHull>().Hit(1000);
        Check("lost in it, the insurer's ship is the one they had", _own.Wrecked && _universe.Me.Ship.Escaped == "" && await Until(() => !_own.Wrecked, 12));
        Check($"rescued, they pay much more, once ({_universe.Me.InsurerTook} cr)", _universe.Me.InsurerTook == rules.Rescue && _universe.Me.Credits == 10000 - rules.AfterPod - rules.Rescue);
        _universe.Me.Credits = 1000;
        Check("never all they have", rules.Charge(_universe.Me, had, false) == 500 && _universe.Me.Credits == 500);
        Check("and nothing for the courtesy ship", rules.Charge(_universe.Me, ShipRecord.CourtesyHull, false) == 0);
        await Seconds(0.3);
        Check("whole, and with its weapons", _own.Shell == null && _own.Spec.ResourcePath == had && _own.Find<ShipHull>().Left == whole && _own.Fitted == mounted);
    }

    private void Place(Transform3D at) => _own.State = new ShipState { Position = at.Origin, Orientation = at.Basis.Orthonormalized().GetRotationQuaternion() };

    // ---------- pictures ----------

    private static readonly string Shots = OS.GetEnvironment("XPACE_POD_SHOTS");
    private Camera3D _eye;

    // The pod in front, what it leaves behind it
    private void Look(ShipBody pod, ShipBody from)
    {
        if (Shots == "")
            return;
        _eye?.QueueFree();
        _eye = new Camera3D { Far = 50000 };
        pod.GetParent().AddChild(_eye);
        Vector3 away = (pod.GlobalPosition - from.GlobalPosition).Normalized();
        _eye.LookAtFromPosition(pod.GlobalPosition + away * 12 + Vector3.Up * 3, pod.GlobalPosition);
        _eye.MakeCurrent();
        if (pod == _own)
            pod.ShellSeen = true;
    }

    private void Shot(string name)
    {
        if (Shots != "")
            GetViewport().GetTexture().GetImage().SavePng($"{Shots}/pod_{name}.png");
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
