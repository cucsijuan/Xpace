using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Xpace.Space;

namespace Xpace.World;

/// <summary>A base built in play: no sector's scene has it, its record says where it is.</summary>
public sealed class BaseRecord
{
    /// <summary>The station's id, as every station has one.</summary>
    public string Id { get; set; }
    /// <summary>Its order among all those ever built.</summary>
    public int Number { get; set; }
    /// <summary>The <see cref="StationPlan"/> it was built to, by id.</summary>
    public string Plan { get; set; }
    public string Sector { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
    public double Z { get; set; }
    /// <summary>What it is called, until its owner calls it something else.</summary>
    public string Title { get; set; } = "";
    public string Callsign { get; set; } = "";
    /// <summary>The station whose works, ships and people moved into it.</summary>
    public string Replaces { get; set; } = "";
    /// <summary>The colours of the station it took the place of: its hull's material (empty: as the plan's scene has it).</summary>
    public string Paint { get; set; } = "";
    [System.Text.Json.Serialization.JsonIgnore] public Vector3 At => new((float)X, (float)Y, (float)Z);
}

/// <summary>
/// Bases built in play. One goes up beside the station it takes the place of; when it is done the modules, the stock,
/// the fleet and the people move over, and the old station, empty now, goes on sale.
/// </summary>
public static class Bases
{
    /// <summary>How far apart the two stand, hull to hull, metres.</summary>
    public const float Apart = 1200;

    /// <summary>The book has every base there is, each with the fleet of the station it took the place of.</summary>
    public static void Add(UniverseState state, StationBook book)
    {
        foreach (BaseRecord record in state.Bases.Values.OrderBy(b => b.Number))
        {
            if (book.Find(record.Id) != null)
                continue;
            if (Make(record) is not Node3D station)
                continue;
            var root = new Node3D();
            root.AddChild(station);
            book.Add(record.Sector, root);
            root.Free();
            if (book.Find(record.Id) is StationBook.Station made && book.Find(record.Replaces) is StationBook.Station old)
            {
                made.Fleet = old.Fleet;
                old.Fleet = Array.Empty<FleetLine>();
            }
        }
    }

    /// <summary>The station itself, to go into its sector's scene (null: its plan is gone).</summary>
    public static Node3D Make(BaseRecord record)
    {
        if (StationPlan.Find(record.Plan) is not StationPlan plan || plan.Scene?.Instantiate() is not Node3D station)
            return null;
        station.Name = record.Id;
        station.Position = record.At;
        if (!string.IsNullOrEmpty(record.Paint) && ResourceLoader.Exists(record.Paint))
        {
            if (station.GetNodeOrNull(PaintTheme.NodeName) is not PaintTheme theme)
            {
                station.AddChild(theme = new PaintTheme { Name = PaintTheme.NodeName });
                station.MoveChild(theme, 0);
            }
            theme.Swaps = new() { [ResourceCache.Load<Material>(PaintTheme.Hull)] = ResourceCache.Load<Material>(record.Paint) };
        }
        if (station.GetNodeOrNull<StationRadio>("Radio") is StationRadio radio)
        {
            radio.StationId = record.Id;
            radio.Title = record.Title;
            radio.Callsign = record.Callsign;
        }
        if (station.GetNodeOrNull<StationMarket>("Market") is StationMarket market)
        {
            market.Goods = plan.Goods;
            market.Outfits = Array.Empty<OutfitLine>();
            market.Modules = Array.Empty<StationModule>();
            market.Fleet = Array.Empty<FleetLine>();
            market.UpkeepPerHour = plan.UpkeepPerHour;
            market.Worth = plan.Worth;
        }
        return station;
    }

    /// <summary>Where a bigger base would stand beside a station: on the side with the most room.</summary>
    public static Vector3 PlaceFor(StationBook.Station old, StationPlan plan, StationBook book)
    {
        List<Vector3> others = book.Stations.Where(s => s != old && s.Sector == old.Sector).Select(s => s.At)
            .Concat(book.Gates.Where(g => g.Sector == old.Sector).Select(g => g.At))
            .Concat(book.Beacons.Where(b => b.Sector == old.Sector).Select(b => b.At)).ToList();
        float off = old.Radius + RadiusOf(plan) + Apart;
        return Enumerable.Range(0, 8).Select(i => old.At + new Vector3(Mathf.Cos(i * Mathf.Tau / 8), 0, Mathf.Sin(i * Mathf.Tau / 8)) * off)
            .MaxBy(p => others.Count == 0 ? 0 : others.Min(o => o.DistanceTo(p)));
    }

    private static readonly Dictionary<StationPlan, float> Radii = new();

    private static float RadiusOf(StationPlan plan)
    {
        if (Radii.TryGetValue(plan, out float radius))
            return radius;
        if (plan.Scene?.Instantiate() is Node3D station)
        {
            radius = StationBook.RadiusOf(station, station.Position);
            station.Free();
        }
        return Radii[plan] = radius;
    }

    /// <summary>A base is finished: it is there from now on, and what the old station had is in it.</summary>
    public static void Open(SiteRecord site, StationBook.Station old, UniverseState state, StationBook book, Func<string, IAccount> account)
    {
        int number = ++state.BasesEver;
        Vector3 at = PlaceFor(old, site.Base, book);
        StationRecord was = state.Station(old.Id);
        string title = string.IsNullOrEmpty(was.Title) ? old.Title : was.Title;
        var made = new BaseRecord
        {
            Id = $"BASE{number}", Number = number, Plan = site.Plan, Sector = old.Sector, X = at.X, Y = at.Y, Z = at.Z, Replaces = old.Id, Paint = old.Paint,
            Title = NextTitle(title), Callsign = $"BASE-{number}",
        };
        state.Bases[made.Id] = made;
        StationRecord now = state.Station(made.Id);
        now.Owner = site.Owner;
        now.Mustered = true;                            // its fleet is the one that comes over
        now.UpdatedAt = was.UpdatedAt;
        now.ExtraShips = was.ExtraShips;
        now.Ordered = was.Ordered;
        now.LastSold = was.LastSold;
        now.Modules = was.Modules ?? new List<string>();
        was.Modules = new List<string>();
        was.ExtraShips = 0;
        (now.Stock, was.Stock) = (was.Stock, new Dictionary<string, double>());
        (now.Fenced, was.Fenced) = (was.Fenced, new Dictionary<string, double>());
        foreach (MarketGood line in old.Bare.Goods)
            was.Stock[line.Good.Id] = 0;                // empty, not as a new market stands
        foreach (CargoShipRecord ship in state.CargoShips.Values.Where(s => s.Owner == site.Owner))
        {
            if (ship.Home == old.Id)
                ship.Home = made.Id;
            if (ship.OrderStation == old.Id)
                ship.OrderStation = made.Id;
        }
        foreach (ShipOrderRecord order in state.ShipOrders.Values.Where(o => o.Owner == site.Owner && o.Home == old.Id))
            order.Home = made.Id;
        foreach (ShipOrderRecord order in state.ShipOrders.Values.Where(o => o.Yard == old.Id))
            order.Yard = made.Id;                       // the slipway went over with what is on it
        foreach (PersonRecord person in state.People.Values.Where(p => p.Employer == site.Owner && p.Ashore == old.Id))
            person.Ashore = made.Id;
        book.Fit(state);
        Solvency.Offer(old.Id, site.Owner, book, state, true);
        Universe.Current?.TellWorks(made.Id);
        if (Staff.IsPilot(site.Owner))
            Notices.Tell(state, site.Owner, $"Your new base, {made.Title}, is open beside {{0}}. The modules, the ships and the people have moved in; the old one is on sale.", old.Id);
    }

    // The same name, and the next number after it
    private static string NextTitle(string title)
    {
        string[] numerals = { "", " II", " III", " IV", " V", " VI" };
        for (int i = numerals.Length - 2; i > 0; i--)
            if (title.EndsWith(numerals[i], StringComparison.Ordinal))
                return title[..^numerals[i].Length] + numerals[i + 1];
        return title + " II";
    }
}
