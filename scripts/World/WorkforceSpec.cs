using System;
using Godot;

namespace Xpace.World;

/// <summary>What one worker uses up in an hour (assets/stations/workforce.tres), the same at every station.</summary>
[GlobalClass]
public partial class WorkforceSpec : Resource
{
    /// <summary>By good: <see cref="MarketGood.Uses"/> is one worker's, <see cref="MarketGood.Stock"/> what a market with modules wants of it at the least.</summary>
    [Export] public MarketGood[] Needs = Array.Empty<MarketGood>();
    /// <summary>What modules draw their energy from.</summary>
    [Export] public MarketGood Energy;

    public static WorkforceSpec Current => _current ??= ResourceCache.Load<WorkforceSpec>("res://assets/stations/workforce.tres");
    private static WorkforceSpec _current;
}
