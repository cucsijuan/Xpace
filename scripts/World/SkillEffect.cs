using Godot;

namespace Xpace.World;

/// <summary>What a skill does to one number: what it is multiplied by for a novice and for an expert; an ordinary pilot leaves it as it is.</summary>
[GlobalClass]
public partial class SkillEffect : Resource
{
    /// <summary>The number, by name: those of <see cref="Xpace.Ship.FighterAi.FlownBy"/>, and tune_seconds, handling_seconds, wait_seconds and fuel_margin of a <see cref="ShipModel"/>.</summary>
    [Export] public string Stat = "";
    [Export] public double Novice = 1;
    [Export] public double Expert = 1;

    public double At(double level) =>
        level < Skill.Ordinary ? Mathf.Lerp(Novice, 1, level / Skill.Ordinary) : Mathf.Lerp(1, Expert, (level - Skill.Ordinary) / (1 - Skill.Ordinary));
}
