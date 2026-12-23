using Godot;

namespace Xpace.World;

/// <summary>What doing something teaches of a skill: this share of what is left to learn, for each one of it done.</summary>
[GlobalClass]
public partial class SkillLesson : Resource
{
    /// <summary>What was done (<see cref="Crews"/>): flown (hours), landed, traded (loads), killed (ships), tuned (minutes held against a beam).</summary>
    [Export] public string Activity = "";
    [Export] public double Gain = 0.001;
}
