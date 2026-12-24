using Godot;

namespace Xpace.Ship;

/// <summary>
/// A model of display card, a .tres in assets/ship/displays/cards. The plain one shows text and pictures of three
/// colours; one with a drawing processor (<see cref="Lists"/>) also draws by itself, in sixteen colours, what a
/// program lists for it (<see cref="DisplayDevice"/>): sharper, larger pages for little of the computer's time.
/// </summary>
[GlobalClass]
public partial class DisplayCardSpec : Space.Outfit
{
    /// <summary>It takes drawing lists.</summary>
    [Export] public bool Lists;

    /// <summary>The largest picture it makes, in pixels.</summary>
    [Export] public Vector2I Largest = new(320, 200);

    public override string About => Lists ? "A display card that draws by itself, in sixteen colours." : "A display card for text and simple pictures.";
    public override string Details => $"Up to {Largest.X} x {Largest.Y}, {(Lists ? "16 colours, drawing processor" : "3 colours")}";
}
