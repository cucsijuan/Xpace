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

    [ExportGroup("Pay")]
    /// <summary>What someone of ordinary skills asks an hour, and how many times that an expert does (a novice, as many times less).</summary>
    [Export] public double WagePerHour = 60;
    [Export] public double ExpertPay = 4;
    /// <summary>How much of it each point of goodwill for the employer takes off, or a grudge puts on, and how far that goes either way.</summary>
    [Export] public double FeelingPay = 0.2;
    [Export] public double LeastPay = 0.7, MostPay = 2;
    /// <summary>With a grudge of this much they won't work for someone at any price.</summary>
    [Export] public double RefuseBelow = -1;
    /// <summary>How many hours' pay an employer must have in hand for someone to sign on, and how often they are paid, hours.</summary>
    [Export] public double SignOnHours = 24, PayEveryHours = 1;
    /// <summary>Once their skills are worth this many times their pay, they are paid what they are worth.</summary>
    [Export] public double RaiseAbove = 1.2;

    [ExportGroup("Looking for work")]
    /// <summary>How many look for work at each station, how long until someone takes the place of one hired, and how long one stays without finding any, hours.</summary>
    [Export] public int Candidates = 3;
    [Export] public double ReplaceHours = 4, StayHours = 36;
}
