using System;
using Godot;

namespace Xpace.World;

/// <summary>
/// Something people are good or bad at, a .tres in assets/crew/skills listed in the <see cref="SkillCatalog"/>: from 0
/// (a novice) to 1 (an expert). It rolls no dice: it changes the numbers their hands and heads work with (how fine
/// they aim, how soon they react), by its <see cref="Effects"/>, and it grows by doing (<see cref="Lessons"/>). A new
/// skill is a new .tres.
/// </summary>
[GlobalClass]
public partial class Skill : Resource
{
    /// <summary>What an ordinary pilot has: every number is as its ship's model or its AI says.</summary>
    public const double Ordinary = 0.5;

    [Export] public string Id = "";
    [Export] public string Name = "";
    [Export(PropertyHint.MultilineText)] public string About = "";
    [Export] public SkillEffect[] Effects = Array.Empty<SkillEffect>();
    [Export] public SkillLesson[] Lessons = Array.Empty<SkillLesson>();
}
