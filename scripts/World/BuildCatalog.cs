using System;
using System.Linq;
using Godot;

namespace Xpace.World;

/// <summary>What can be built in play (assets/stations/catalog.tres): the modules on offer to whoever has a station, and the bases, smallest first.</summary>
[GlobalClass]
public partial class BuildCatalog : Resource
{
    [Export] public StationModule[] Modules = Array.Empty<StationModule>();
    [Export] public StationPlan[] Plans = Array.Empty<StationPlan>();

    public static BuildCatalog Current => _current ??= ResourceCache.Load<BuildCatalog>("res://assets/stations/catalog.tres");
    private static BuildCatalog _current;

    /// <summary>The next size up from a station with so many places (null: there is none).</summary>
    public StationPlan Bigger(int slots) => Plans.Where(p => p != null && p.Slots > slots).OrderBy(p => p.Slots).FirstOrDefault();
}
