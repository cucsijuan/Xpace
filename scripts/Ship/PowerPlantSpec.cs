using Godot;

namespace Xpace.Ship;

/// <summary>A model of power plant with its three capacitors (a .tres per model, in assets/ship/plants): what a <see cref="PowerDevice"/> gives.</summary>
[GlobalClass]
public partial class PowerPlantSpec : Xpace.Space.Outfit
{
    public PowerPlantSpec() => Model = "PP-20";

    public override string About => "Power plant and capacitors";
    public override string Details => $"{Megawatts:0} MW, {SystemsMegajoules:0} / {EnginesMegajoules:0} / {WeaponsMegajoules:0} MJ stored";

    [Export] public float Megawatts = 20f;
    [Export] public float SystemsMegajoules = 30f;
    [Export] public float EnginesMegajoules = 30f;
    [Export] public float WeaponsMegajoules = 30f;
    /// <summary>The share of what it gives that ends as heat in the ship.</summary>
    [Export(PropertyHint.Range, "0,1")] public float WasteHeat = 0.35f;
}
