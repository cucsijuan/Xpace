using Godot;
using Xpace.OnFoot;
using Xpace.Ship;
using Xpace.World;

namespace Xpace.Interiors;

/// <summary>
/// The hatch of an escape pod inside a ship (<see cref="PodBay"/>): from when the hull gives way until it breaks up,
/// whoever is on foot at it can get in, if nobody took that pod before. The universe's owner says
/// (<see cref="Escapes.Desk"/>), and then the pod leaves with them at its controls (<see cref="Escapes.Leave"/>).
/// </summary>
public partial class PodHatch : Node3D, IWalkerUse
{
    /// <summary>The bay it opens on (<see cref="PodBay.Id"/>).</summary>
    [Export] public string Bay = "pod";
    [Export] public string Offering = "get into the escape pod";
    [Export] public float UseDistance = 1.8f;

    private double _asked = -1e9;

    public override void _Ready() => AddToGroup(Walker.UsesGroup);

    private ShipBody Ship => ShipBody.Of(this);

    public string Offer(Walker walker) =>
        walker.GlobalPosition.DistanceTo(GlobalPosition) < UseDistance && Escapes.Open(Ship) && Escapes.BayOf(Ship, Bay) != null ? Offering : null;

    public void Use(Walker walker)
    {
        // One question at a time: the answer comes back from the universe's owner
        double now = Time.GetTicksMsec() / 1000.0;
        if (now - _asked < 1)
            return;
        _asked = now;
        Escapes.Ask(Ship, Bay);
    }
}
