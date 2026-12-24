using Godot;

namespace Xpace.Computer;

/// <summary>The processors a ship's computer may have, as vm86 numbers them.</summary>
public enum Processor
{
    I8086,
    /// <summary>All of an 8086, a few instructions more, and more done in each clock.</summary>
    I80186,
}

/// <summary>
/// A model of ship's computer, a .tres in assets/ship/computers. They all run the
/// same programs; a better one has a faster processor of the same family, so the programs take less of its time, or it
/// can run more of them.
/// </summary>
[GlobalClass]
public partial class ComputerSpec : Space.Outfit
{
    [Export] public Processor Processor;

    /// <summary>The processor's clock, as its plate says.</summary>
    [Export] public float Megahertz = 4.77f;

    /// <summary>Instructions a second.</summary>
    [Export] public uint InstructionsPerSecond = 400_000;

    public override string About => "A ship's computer.";
    public override string Details => $"{(Processor == Processor.I80186 ? "80186" : "8086")} at {Megahertz.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)} MHz";
}
