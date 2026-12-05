using Godot;

namespace Xpace.World;

/// <summary>
/// Someone a story needs out there for each pilot it is told to: a free person like any other (<see cref="People"/>),
/// living as their <see cref="Line"/> says, made the first time a step in <see cref="FromStep"/>..<see cref="ToStep"/>
/// is offered to the pilot, and made again while those steps last if they die. While those steps last they fly as
/// <see cref="PosesAs"/> (a false callsign kept usable) and keep docking at <see cref="Haunt"/> under it, so what the
/// story says of them is there to be found (that station's logbook, the ship itself). Steps' texts name them as {name},
/// their full name; a hunt step's target is the role's <see cref="Name"/>.
/// </summary>
[GlobalClass]
public partial class StoryRole : Resource
{
    [Export] public string Name = "";
    /// <summary>How they live, with what ship and character (its Count and Home are not used: they start at <see cref="Home"/>).</summary>
    [Export] public PeopleLine Line;
    /// <summary>The station they start from, by id.</summary>
    [Export] public string Home = "";
    /// <summary>The callsign they send while the role lasts, as a step's text (facts allowed, e.g. "{borrowed}"; empty: their own).</summary>
    [Export] public string PosesAs = "";
    /// <summary>The station they keep coming back to while the role lasts, by id (empty: none), and how often at least, hours.</summary>
    [Export] public string Haunt = "";
    [Export] public double HauntHours = 4;
    /// <summary>The steps (indices) the role lasts for.</summary>
    [Export] public int FromStep;
    [Export] public int ToStep;
}
