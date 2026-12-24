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
/// The transport through a gate with the player inside, on foot, and their fighter on one of its pads: everything
/// aboard is in the other sector with it, where it was. Then through again with the player walking in the hangar.
/// Blown up, what is aboard goes with it: the fighter, and the player, who comes back with the insurer's new ship in the
/// sector it started in; the wreck stays behind.
/// </summary>
public partial class BigShipJumpTest : Node
{
    private int _failures;
    private SectorHost _main;
    private ShipBody _big, _fighter;

    public override async void _Ready()
    {
        Universe.Current.Forget();
        _main = GD.Load<PackedScene>("res://scenes/main.tscn").Instantiate<SectorHost>();
        AddChild(_main);
        await Seconds(0.5);
        _fighter = _main.Ship;
        foreach (Node n in _main.Sector.FindChildren("*", "", true, false).Where(n => n is Drone || n is ShipBody b && b != _fighter).ToArray())
            n.Free();
        _fighter.Holder = null;
        JumpGate gate = Gate("Gate2");
        _fighter.GlobalPosition = gate.ToGlobal(new Vector3(0, 0, 700));
        await Seconds(0.2);
        gate = Gate("Gate2");
        _big = GD.Load<PackedScene>("res://scenes/ships/transport_01.tscn").Instantiate<ShipBody>();
        _main.Sector.AddChild(_big);
        _big.GlobalPosition = gate.ToGlobal(new Vector3(0, 0, 400));
        await Seconds(0.2);
        var traffic = _big.GetNode<StationRadio>("Traffic");
        Check("the fighter is on a pad of the big ship", traffic.Berth(_fighter.Device<RadioDevice>()));
        await Seconds(0.3);
        LandingPad pad = traffic.Docks.SelectMany(d => d.Pads).First(p => p.HeldShip == _fighter);
        ShipSeat seat = _fighter.FindChildren("*", "", true, false).OfType<ShipSeat>().First();
        seat.Leave(pad);
        await Seconds(0.3);
        _big.GetNode<Passage>("Hangar/Lift").Use(Walker.Local);
        await Seconds(0.5);
        ShipInterior inside = ShipInterior.Shown;
        Vector3 stood = Walker.Local.Position;
        Check("the player is inside it, on foot", inside?.Ship == _big && _main.Vessel == _big && Walker.Local.IsOnFloor());

        // Through the ring
        Fly(gate, 60);
        bool there = await Until(() => _main.Here.Id == "sector_02", 4);
        gate = Gate("Gate1");
        Check("through the ring: the second sector, with the fighter", there && _main.SectorIdOf(_big) == "sector_02" && _main.SectorIdOf(_fighter) == "sector_02");
        Check("in the tunnel, the fighter still on its pad", _big.Holder is GateTransit && pad.Docks(_fighter) && traffic.DockedHere(_fighter));
        Check($"past the other gate whole ({gate.ToLocal(_big.GlobalPosition).Z:0} m)", Mathf.Abs(gate.ToLocal(_big.GlobalPosition).Z) > 70);
        Check($"the player inside, where they stood ({Walker.Local.Position.DistanceTo(stood) * 100:0} cm)", ShipInterior.Shown == inside && Walker.Local.Position.DistanceTo(stood) < 0.05f && await Until(() => Walker.Local.IsOnFloor(), 0.2));
        Check("the sector left behind is let go", _main.Root("sector_01") == null);
        Check("out of the tunnel, going on", await Until(() => _big.Holder == null, gate.TransitSeconds + 1) && _big.LinearVelocity.Length() > 40);
        await Seconds(0.5);
        Check("the origin follows the big ship", _main.Sector.Ship == _big);

        // Back, walking in the hangar this time
        inside.Root.FindChildren("*", "", true, false).OfType<Passage>().First().Use(Walker.Local);
        await Seconds(0.5);
        stood = _big.ToLocal(Walker.Local.GlobalPosition);
        Fly(gate, 60);
        await Until(() => _main.Here.Id == "sector_01", 4);
        await Until(() => _big.Holder == null, 6);
        await Seconds(0.3);
        Check($"back in the first, standing in the hangar ({_big.ToLocal(Walker.Local.GlobalPosition).DistanceTo(stood) * 100:0} cm)",
              _main.Here.Id == "sector_01" && _big.IsAncestorOf(Walker.Local) && Walker.Local.IsOnFloor() && _big.ToLocal(Walker.Local.GlobalPosition).DistanceTo(stood) < 0.05f && pad.Docks(_fighter));

        // And again to the second, to lose it there
        Fly(Gate("Gate2"), 60);
        await Until(() => _main.Here.Id == "sector_02", 4);
        await Until(() => _big.Holder == null, 6);
        var hull = _fighter.Find<ShipHull>();
        _big.Find<ShipHull>().Destroy(1);       // (no time to get away)
        await Seconds(0.3);
        Check("blown up: the fighter in its hangar goes with it", hull.Wrecked && _fighter.Holder == null);
        Check("and the player, back at the seat of their own ship", Walker.Local == null && ShipInterior.Shown == null &&
              _fighter.FindChildren("*", "", true, false).OfType<Cockpit.Pilot>().First().Seated && _main.Vessel == _fighter);
        await Until(() => !hull.Wrecked, 8);
        await Seconds(0.3);
        Check($"the insurer's ship is where the first one started ({_main.Here.Id})", _main.Here.Id == "sector_01" && _main.SectorIdOf(_fighter) == "sector_01" && _main.Sector.Ship == _fighter);

        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    // Towards the gate's middle from this side, near enough to be through in a couple of seconds
    private void Fly(JumpGate gate, float speed)
    {
        float side = Mathf.Sign(gate.ToLocal(_big.GlobalPosition).Z);
        Vector3 way = gate.GlobalBasis * new Vector3(0, 0, -side);
        _big.Place(new Transform3D(Basis.LookingAt(way, gate.GlobalBasis.Y), gate.ToGlobal(new Vector3(0, 0, side * 90))));
        _big.LinearVelocity = way * speed;
        _big.ControlsSource = () => new PilotControls { Throttle = 0.4f };
    }

    private JumpGate Gate(string name) => (JumpGate)_main.Sector.FindChild(name, true, false);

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
