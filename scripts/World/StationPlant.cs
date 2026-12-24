using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Xpace.Space;

namespace Xpace.World;

/// <summary>
/// All a station deals in, makes and costs: what it is of itself (its docks and offices, <see cref="StationMarket"/>'s
/// lists) and what each of its modules adds. Everyone reads a station's works here, never the station's own lists.
/// </summary>
public sealed class StationPlant
{
    public MarketGood[] Goods { get; private init; }
    public OutfitLine[] Outfits { get; private init; }
    public FactoryLine[] Factories { get; private init; }
    public ShipModel[] Shipyard { get; private init; }
    public double Upkeep { get; private init; }
    public long Worth { get; private init; }
    public int Workers { get; private init; }

    /// <summary>A station as its scene has it, without modules.</summary>
    public static StationPlant Bare(StationMarket market) => new()
    {
        Goods = market.Goods.Where(g => g?.Good != null).ToArray(), Outfits = market.Outfits.Where(o => o?.Item != null).ToArray(),
        Factories = Array.Empty<FactoryLine>(), Shipyard = market.Shipyard, Upkeep = market.UpkeepPerHour, Worth = market.Worth,
    };

    /// <summary>The same station with those modules, dealing too in the materials of what is being built there.</summary>
    public StationPlant With(IEnumerable<StationModule> installed, MarketGood[] sites = null)
    {
        List<StationModule> modules = installed.Where(m => m != null).ToList();
        var goods = new List<(Good Good, int Own, int Added, double Uses)>();
        void Deal(Good good, int own, int added, double uses)
        {
            int at = goods.FindIndex(g => g.Good.Id == good.Id);
            if (at < 0)
                goods.Add((good, own, added, uses));
            else
                goods[at] = (goods[at].Good, Math.Max(goods[at].Own, own), goods[at].Added + added, goods[at].Uses + uses);
        }
        foreach (MarketGood line in Goods)
            Deal(line.Good, line.Stock, 0, line.Uses);
        var outfits = new List<(Outfit Item, int Own, int Added)>();
        void Sell(Outfit item, int own, int added)
        {
            int at = outfits.FindIndex(o => o.Item.Id == item.Id);
            if (at < 0)
                outfits.Add((item, own, added));
            else
                outfits[at] = (item, Math.Max(outfits[at].Own, own), outfits[at].Added + added);
        }
        foreach (OutfitLine line in Outfits)
            Sell(line.Item, line.Stock, 0);
        int workers = modules.Sum(m => m.Workers);
        foreach (StationModule module in modules)
        {
            foreach (MarketGood line in module.Goods.Where(g => g?.Good != null))
                Deal(line.Good, 0, line.Stock, line.Uses);
            foreach (OutfitLine line in module.Outfits.Where(o => o?.Item != null))
                Sell(line.Item, 0, line.Stock);
        }
        if (modules.Count > 0 && WorkforceSpec.Current is WorkforceSpec needs)
        {
            foreach (MarketGood need in needs.Needs.Where(n => n?.Good != null))
                Deal(need.Good, need.Stock, 0, need.Uses * workers);
            if (needs.Energy?.Good != null)
                Deal(needs.Energy.Good, needs.Energy.Stock, 0, modules.Sum(m => m.Energy));
        }
        foreach (MarketGood line in sites ?? Array.Empty<MarketGood>())
            Deal(line.Good, 0, 0, 0);
        int Building(Good good) => sites?.FirstOrDefault(s => s.Good.Id == good.Id)?.Stock ?? 0;
        return new StationPlant
        {
            Goods = goods.Select(g => new MarketGood { Good = g.Good, Stock = Math.Max(g.Own, g.Added) + Building(g.Good), Uses = (float)g.Uses }).ToArray(),
            Outfits = outfits.Select(o => new OutfitLine { Item = o.Item, Stock = Math.Max(o.Own, o.Added) }).ToArray(),
            Factories = Merged(modules.SelectMany(m => m.Lines)),
            Shipyard = Shipyard.Concat(modules.SelectMany(m => m.Ships)).Where(s => s != null).Distinct().ToArray(),
            Upkeep = Upkeep + modules.Sum(m => m.UpkeepPerHour),
            Worth = Worth + modules.Sum(m => m.Worth),
            Workers = workers,
        };
    }

    // Modules of a kind run as one line, as fast as all of them together
    private static FactoryLine[] Merged(IEnumerable<FactoryLine> lines) =>
        lines.Where(l => l?.Recipe != null).GroupBy(l => l.Recipe).Select(g => g.Count() == 1 ? g.First() : new FactoryLine { Recipe = g.Key, PerHour = g.Sum(l => l.PerHour) }).ToArray();
}
