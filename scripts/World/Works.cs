using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace Xpace.World;

/// <summary>What anyone can see of a station's works: whose it is, its modules, and what is being built.</summary>
public sealed class WorksView
{
    public List<string> Modules { get; set; }
    /// <summary>Its owner's id and name (null: not known yet).</summary>
    public string Owner { get; set; }
    public string OwnerName { get; set; }
    /// <summary>The module or the plan going up (empty: nothing), whether a ship is at it, how much of its materials is in, and whether the work has started.</summary>
    public string Module { get; set; } = "";
    public string Plan { get; set; } = "";
    public bool Yard { get; set; }
    public double Share { get; set; }
    public bool Building { get; set; }
}

/// <summary>
/// The works of every station as this machine knows them, for what is seen of them: on the universe's owner out of the
/// records; on a guest as the owner told it (the "works" document), the bases built in play among them.
/// </summary>
public sealed class Works
{
    public const string Topic = "works";

    private sealed class Document
    {
        public Dictionary<string, WorksView> Stations { get; set; } = new();
        public List<BaseRecord> Bases { get; set; } = new();
    }

    private Document _told = new();

    public static WorksView Of(UniverseState state, string station)
    {
        SiteRecord site = Construction.At(state, station);
        string owner = state.Stations.GetValueOrDefault(station)?.Owner;
        return new WorksView
        {
            Owner = owner, OwnerName = Universe.Current?.OwnerName(owner),
            Modules = state.Stations.GetValueOrDefault(station)?.Modules, Module = site?.Module ?? "", Plan = site?.Plan ?? "", Share = site == null ? 0 : Math.Round(site.Share, 1),
            Building = site?.Ready > 0, Yard = site != null && state.CargoShips.GetValueOrDefault(site.Ship) is { Phase: CargoShipRecord.Moored } ship && ship.At == station,
        };
    }

    public static string Write(UniverseState state) => JsonSerializer.Serialize(new Document
    {
        Stations = state.Stations.Where(s => s.Value.Modules != null || !string.IsNullOrEmpty(s.Value.Owner)).ToDictionary(s => s.Key, s => Of(state, s.Key)),
        Bases = state.Bases.Values.OrderBy(b => b.Number).ToList(),
    });

    /// <summary>A guest is told; false: it can't be read.</summary>
    public bool Read(string text)
    {
        try
        {
            _told = JsonSerializer.Deserialize<Document>(text) ?? _told;
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    public void Forget() => _told = new Document();
    public WorksView Told(string station) => _told.Stations.GetValueOrDefault(station);
    public IReadOnlyList<BaseRecord> Bases => _told.Bases;
}
