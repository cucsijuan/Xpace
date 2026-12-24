using Godot;

namespace Xpace.Ship;

/// <summary>A model of shield generator (a .tres per model, in assets/ship/shields): what a <see cref="ShieldDevice"/> holds round the ship.</summary>
[GlobalClass]
public partial class ShieldSpec : Xpace.Space.Outfit
{
    public ShieldSpec() => Model = "SG-150";

    public override string About => "Shield generator";
    public override string Details => $"{Strength:0} points, {RechargePerSecond:0.#} back a second, {CollapseSeconds:0.#} s down once it falls";

    /// <summary>Damage it takes before it falls.</summary>
    [Export] public float Strength = 150f;
    [Export] public float RechargePerSecond = 8f;
    /// <summary>What each point back takes from the systems capacitor.</summary>
    [Export] public float MegajoulesPerPoint = 0.5f;
    /// <summary>How long it stays down once it has fallen.</summary>
    [Export] public double CollapseSeconds = 8;
}
