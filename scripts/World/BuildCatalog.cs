using System;
using System.Linq;
using Godot;

namespace Xpace.World;

/// <summary>What can be built in play (assets/stations/catalog.tres): the modules on offer to whoever has a station, the bases, smallest first, and the shapes and colours they come in.</summary>
[GlobalClass]
public partial class BuildCatalog : Resource
{
    [Export] public StationModule[] Modules = Array.Empty<StationModule>();
    [Export] public StationPlan[] Plans = Array.Empty<StationPlan>();

    [Export] public StationShape[] Shapes = Array.Empty<StationShape>();
    /// <summary>What a hull can be painted with, by the name a pilot picks it by.</summary>
    [Export] public Godot.Collections.Dictionary<string, Material> Hulls = new();

    public static BuildCatalog Current => _current ??= ResourceCache.Load<BuildCatalog>("res://assets/stations/catalog.tres");
    private static BuildCatalog _current;

    /// <summary>The next size up from a station with so many places (null: there is none).</summary>
    public StationPlan Bigger(int slots) => Plans.Where(p => p != null && p.Slots > slots).OrderBy(p => p.Slots).FirstOrDefault();
}
