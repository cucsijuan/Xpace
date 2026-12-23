using System;
using Godot;

namespace Xpace.World;

/// <summary>The people who fly for others, as a designer sets them up (<see cref="PopulationSpec.Crew"/>): what they are like when they start.</summary>
[GlobalClass]
public partial class CrewSpec : Resource
{
    /// <summary>Their characters, in turn.</summary>
    [Export] public Personality[] Personalities = Array.Empty<Personality>();
    /// <summary>How good a newcomer is at each skill, from the worst to the best.</summary>
    [Export(PropertyHint.Range, "0,1,0.05")] public double LeastSkill = 0.3;
    [Export(PropertyHint.Range, "0,1,0.05")] public double MostSkill = 0.7;
    [Export] public int MemoryRoom = 8;
}
