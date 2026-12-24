using System;
using System.Linq;
using Godot;

namespace Xpace.World;

/// <summary>
/// A base that can be built in play, a .tres in assets/stations/plans: its scene, what it takes to build, and what it is
/// before any module goes into it.
/// </summary>
[GlobalClass]
public partial class StationPlan : Resource
{
    [Export] public string Name = "";
    [Export(PropertyHint.MultilineText)] public string About = "";
    /// <summary>The station itself, with its Radio, its Market and its Modules' places.</summary>
    [Export] public PackedScene Scene;
    /// <summary>How many modules it takes, and how many hangars it has: what whoever is about to build one is told.</summary>
    [Export] public int Slots = 6;
    [Export] public int Hangars = 1;

    [ExportGroup("Building it")]
    [Export] public RecipePart[] Materials = Array.Empty<RecipePart>();
    [Export] public double BuildHours = 24;

    [ExportGroup("Running it")]
    /// <summary>What it deals in with no modules, and its upkeep then, credits an hour.</summary>
    [Export] public MarketGood[] Goods = Array.Empty<MarketGood>();
    [Export] public double UpkeepPerHour = 160;

    public string Id => _id ??= string.IsNullOrEmpty(ResourcePath) ? "" : ResourcePath.GetFile().GetBaseName();
    private string _id;

    /// <summary>What it is worth: its materials at their base prices.</summary>
    public long Worth => (long)Materials.Where(p => p?.Item is Good).Sum(p => p.Amount * ((Good)p.Item).BasePrice);

    /// <summary>The plan of that id, or null.</summary>
    public static StationPlan Find(string id)
    {
        string path = $"res://assets/stations/plans/{id}.tres";
        return !string.IsNullOrEmpty(id) && ResourceLoader.Exists(path) ? ResourceCache.Load<StationPlan>(path) : null;
    }
}
