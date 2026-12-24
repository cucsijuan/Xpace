using System;
using Godot;

namespace Xpace.World;

/// <summary>
/// What the insurer charges a pilot who loses their ship (assets/insurance/rules.tres, on the sector map). Being picked
/// up out of a wreck costs much more than coming in in an escape pod; neither ever leaves a pilot with nothing.
/// </summary>
[GlobalClass]
public partial class InsuranceRules : Resource
{
    /// <summary>Credits for finding the pilot and giving them a ship like the one they lost.</summary>
    [Export] public int Rescue = 2000;

    /// <summary>Credits for the ship alone, when they got to a station by themselves in a pod.</summary>
    [Export] public int AfterPod = 200;

    /// <summary>The most it takes: this share of what the pilot has.</summary>
    [Export(PropertyHint.Range, "0,1,0.05")] public float MostShare = 0.5f;

    /// <summary>The rules of the universe this machine runs.</summary>
    public static InsuranceRules Current { get; set; } = new();

    /// <summary>
    /// The pilot pays for the ship that takes the place of the one they lost, a hull of that path (nothing for the free
    /// courtesy ship). What was charged.
    /// </summary>
    public long Charge(PilotRecord pilot, string hull, bool pod)
    {
        long fee = hull == ShipRecord.CourtesyHull ? 0 : Math.Min(pod ? AfterPod : Rescue, (long)(Math.Max(0, pilot.Credits) * MostShare));
        pilot.Credits -= fee;
        pilot.InsurerTook = fee;
        return fee;
    }
}
