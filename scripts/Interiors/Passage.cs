using System.Linq;
using Godot;
using Xpace.OnFoot;
using Xpace.Ship;

namespace Xpace.Interiors;

/// <summary>
/// One end of a way between a ship's interior and its hangar, which are in different worlds: a lift's cabin and the
/// lift's door in the hangar. Whoever is at it and uses it comes out at the other end, the passage of the same
/// <see cref="Id"/> on the other side, a step in front of it (its -Z).
/// </summary>
public partial class Passage : Node3D, IWalkerUse
{
    [Export] public string Id = "lift";
    /// <summary>What using it does, for the prompt.</summary>
    [Export] public string Offering = "take the lift";
    [Export] public float UseDistance = 1.6f;
    /// <summary>How far in front of it people come out (m).</summary>
    [Export] public float StepOut = 0f;

    public override void _Ready() => AddToGroup(Walker.UsesGroup);

    public Transform3D Way => GlobalTransform.Orthonormalized().TranslatedLocal(new Vector3(0, 0, -StepOut));

    public string Offer(Walker walker) => walker.GlobalPosition.DistanceTo(GlobalPosition) < UseDistance && Interior is { Exists: true } ? Offering : null;

    private ShipInterior Interior => ShipInterior.Of(this) ?? ShipBody.Of(this)?.Find<ShipInterior>();

    /// <summary>The other end, or null (the interior is made for it, if it isn't).</summary>
    public Passage Other()
    {
        ShipInterior interior = Interior;
        bool inside = ShipInterior.Of(this) != null;
        if (interior == null || !interior.Load())
            return null;
        Node where = inside ? interior.Ship : interior.Root;
        return where.FindChildren("*", "", true, false).OfType<Passage>().FirstOrDefault(p => p.Id == Id && (ShipInterior.Of(p) != null) != inside);
    }

    public void Use(Walker walker)
    {
        if (Other() is not Passage other)
            return;
        ShipInterior interior = Interior;
        if (ShipInterior.Of(this) == null)
            interior.Admit(walker, other.Way);
        else
        {
            interior.Leave();
            var ground = other.GetParent<Node3D>();
            walker.MoveTo(ground, ground.GlobalTransform.Orthonormalized().AffineInverse() * other.Way);
        }
        walker.Blink();
    }
}
