using System;
using System.Linq;
using Godot;

namespace Xpace.World;

/// <summary>
/// A production module (a .tres per model, in assets/stations/modules): the works inside it and what they need. A
/// station takes as many as it has places for (<see cref="Xpace.Space.ModuleSlot"/>) and makes the sum of what they
/// make (<see cref="StationPlant"/>): to make more, its owner adds modules.
/// </summary>
[GlobalClass]
public partial class StationModule : Resource
{
    [Export] public string Name = "";
    /// <summary>What it is, for whoever is about to buy one.</summary>
    [Export(PropertyHint.MultilineText)] public string About = "";

    /// <summary>What it makes, from what and how fast.</summary>
    [Export] public FactoryLine[] Lines = Array.Empty<FactoryLine>();
    /// <summary>The goods its station's market deals in because of it, and how much of each it wants to have.</summary>
    [Export] public MarketGood[] Goods = Array.Empty<MarketGood>();
    /// <summary>The equipment its station's dealer sells because of it.</summary>
    [Export] public OutfitLine[] Outfits = Array.Empty<OutfitLine>();
    /// <summary>What it makes comes out of the rocks round the station: it only goes where they hold it (<see cref="Xpace.Space.Sector.Ores"/>).</summary>
    [Export] public bool Mined;
    /// <summary>The ships that can be built in it (a slipway's).</summary>
    [Export] public ShipModel[] Ships = Array.Empty<ShipModel>();

    [ExportGroup("Running it")]
    /// <summary>Who works in it: they eat, drink and fall ill (<see cref="WorkforceSpec"/>).</summary>
    [Export] public int Workers = 10;
    /// <summary>Energy it uses in an hour.</summary>
    [Export] public float Energy = 1;
    /// <summary>What it adds to its station's upkeep, credits an hour.</summary>
    [Export] public double UpkeepPerHour = 50;

    [ExportGroup("Building it")]
    /// <summary>What it is built of.</summary>
    [Export] public RecipePart[] Materials = Array.Empty<RecipePart>();
    /// <summary>How long one construction ship takes to put it up with everything at hand.</summary>
    [Export] public double BuildHours = 4;
    /// <summary>What is seen of it from outside, put at its place on the station (none: nothing).</summary>
    [Export] public PackedScene Piece;

    /// <summary>Its file's name, which records keep.</summary>
    public string Id => _id ?? (string.IsNullOrEmpty(ResourcePath) ? "" : _id = ResourcePath.GetFile().GetBaseName());
    private string _id;

    /// <summary>What it is worth: its materials at their base prices.</summary>
    public long Worth => (long)Materials.Where(p => p?.Item is Good).Sum(p => p.Amount * ((Good)p.Item).BasePrice);

    /// <summary>The module of that id, or null.</summary>
    public static StationModule Find(string id)
    {
        string path = $"res://assets/stations/modules/{id}.tres";
        return !string.IsNullOrEmpty(id) && ResourceLoader.Exists(path) ? ResourceCache.Load<StationModule>(path) : null;
    }
}
