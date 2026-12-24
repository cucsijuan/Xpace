using Godot;

namespace Xpace.Space;

/// <summary>The sectors there are, and the one a new pilot starts in.</summary>
[GlobalClass]
public partial class SectorMap : Resource
{
    [Export] public Godot.Collections.Array<Sector> Sectors = new();
    /// <summary>The Id of the sector a new pilot starts in (empty: the first).</summary>
    /// <summary>The free people of a universe of these sectors.</summary>
    [Export] public Xpace.World.PopulationSpec Population;

    /// <summary>How owners post work on their stations' contract boards (none: the defaults).</summary>
    [Export] public Xpace.World.ContractRules Contracts;

    /// <summary>What pilots pay their insurer for a ship lost (none: the defaults).</summary>
    [Export] public Xpace.World.InsuranceRules Insurance;

    /// <summary>The story chains told by contracts, each to every pilot.</summary>
    [Export] public Xpace.World.StoryChain[] Story = System.Array.Empty<Xpace.World.StoryChain>();

    /// <summary>How long a message takes through a gate with no beacon by it: carried by whoever crosses next (seconds).</summary>
    [Export] public double CourierSeconds = 900;

    [Export] public string Start = "";

    /// <summary>The station (its <see cref="StationRadio.Id"/>, in the start sector) a new pilot starts docked at; empty: in space at the sector's PlayerStart.</summary>
    [Export] public string StartStation = "";

    public Sector Find(string id)
    {
        foreach (Sector s in Sectors)
            if (s != null && s.Id == id)
                return s;
        return null;
    }

    public Sector First => Find(Start) ?? (Sectors.Count > 0 ? Sectors[0] : null);
}
