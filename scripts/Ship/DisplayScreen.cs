using Godot;

namespace Xpace.Ship;

/// <summary>
/// One screen on the ship's display card. Programs find their screen by its
/// name, so a cockpit can have any set of screens: a program whose screen
/// is not there just does not draw. Each screen shows text (character and
/// attribute cells, as on a CGA) or graphics (2 bits a pixel), whichever
/// the program picks.
/// </summary>
[GlobalClass]
public partial class DisplayScreen : Resource
{
    /// <summary>Up to 6 characters, upper case: RADAR, WEAPON, FLIGHT...</summary>
    [Export] public string Name = "SCREEN";

    /// <summary>Text mode: cells of 8 x 16 pixels.</summary>
    [Export(PropertyHint.Range, "1,80")] public int Columns = 40;
    [Export(PropertyHint.Range, "1,50")] public int Rows = 16;

    /// <summary>Graphics mode, in pixels; the width is a multiple of 4.</summary>
    [Export(PropertyHint.Range, "4,640,4")] public int Width = 160;
    [Export(PropertyHint.Range, "1,480")] public int Height = 128;

    /// <summary>The phosphor's colour in graphics mode.</summary>
    [Export] public Color Phosphor = new(0.35f, 1f, 0.4f);

    /// <summary>
    /// What the pixel values 1, 2 and 3 light in graphics mode, on a tube of several colours. Empty: the phosphor's
    /// colour at 30%, 60% and 100%.
    /// </summary>
    [Export] public Color[] Palette = System.Array.Empty<Color>();

    /// <summary>
    /// It shows only text and what a drawing processor makes (<see cref="DisplayCardSpec.Lists"/>), at any size: its
    /// picture is not in the computer's memory, only its list is.
    /// </summary>
    [Export] public bool ListsOnly;

    /// <summary>Drawing lists: the sixteen colours they pick from.</summary>
    [Export] public Color[] Colours = System.Array.Empty<Color>();

    /// <summary>What every screen of a card with a drawing processor has for its lists, bytes.</summary>
    public const int ListBytes = 4096;

    /// <summary>Seconds the phosphor takes to fade to a tenth after the beam leaves.</summary>
    [Export(PropertyHint.Range, "0.01,3,0.01")] public float Persistence = 0.3f;

    /// <summary>Bytes of memory it needs: enough for any of its modes.</summary>
    public int MemorySize => Mathf.Max(Columns * Rows * 2, ListsOnly ? ListBytes : Width / 4 * Height);
}
