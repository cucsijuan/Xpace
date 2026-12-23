using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Xpace.World;

/// <summary>Every skill there is (assets/crew/skills/catalog.tres).</summary>
[GlobalClass]
public partial class SkillCatalog : Resource
{
    public const string Path = "res://assets/crew/skills/catalog.tres";

    [Export] public Skill[] Skills = Array.Empty<Skill>();

    private static SkillCatalog _all;

    public static SkillCatalog All => _all ??= ResourceCache.Load<SkillCatalog>(Path) ?? new SkillCatalog();

    public static Skill Find(string id) => All.Skills.FirstOrDefault(s => s?.Id == id);

    /// <summary>
    /// What a number called <paramref name="stat"/> is multiplied by in the hands of a crew with these
    /// <paramref name="levels"/>, by skill (null: nobody in particular, 1). Several skills on one number all count.
    /// </summary>
    public static double Factor(IReadOnlyDictionary<string, double> levels, string stat)
    {
        double factor = 1;
        if (levels == null)
            return factor;
        foreach (Skill skill in All.Skills)
            foreach (SkillEffect effect in skill.Effects)
                if (effect.Stat == stat)
                    factor *= effect.At(levels.TryGetValue(skill.Id, out double level) ? level : 0);
        return factor;
    }
}
