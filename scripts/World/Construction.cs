using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Xpace.World;

/// <summary>Something being built at a station: a production module, or a bigger base beside it.</summary>
public sealed class SiteRecord
{
    public string Id { get; set; }
    /// <summary>The station it is for: its market buys the materials, and they pile up in the yard set up beside it.</summary>
    public string Station { get; set; }
    /// <summary>The <see cref="StationModule"/> to put up, by id (empty: a base).</summary>
    public string Module { get; set; } = "";
    /// <summary>The <see cref="StationPlan"/> to build, by id (empty: a module).</summary>
    public string Plan { get; set; } = "";
    /// <summary>The <see cref="StationShape"/> the base is built in, by id, and its hull's paint (a material's path).</summary>
    public string Shape { get; set; } = "";
    public string Paint { get; set; } = "";
    /// <summary>Who has it built, and pays.</summary>
    public string Owner { get; set; }
    public double Posted { get; set; }
    /// <summary>Tonnes of each good in the yard.</summary>
    public Dictionary<string, double> Laid { get; set; } = new();
    /// <summary>The construction ship hired for it (empty: none yet), whose it was, and its hire, put aside until the work is done.</summary>
    public string Ship { get; set; } = "";
    public string Builder { get; set; } = "";
    public long Fee { get; set; }
    /// <summary>A ship waited here for materials in vain and left: the next one comes once they are all in.</summary>
    public bool Stood { get; set; }
    /// <summary>When something last came in.</summary>
    public double Moved { get; set; }
    /// <summary>The universe times the work started and will be done (0: not started).</summary>
    public double Started { get; set; }
    public double Ready { get; set; }

    [System.Text.Json.Serialization.JsonIgnore] public StationModule What => StationModule.Find(Module);
    [System.Text.Json.Serialization.JsonIgnore] public StationPlan Base => StationPlan.Find(Plan);
    [System.Text.Json.Serialization.JsonIgnore] public string Name => What?.Name ?? Base?.Name ?? "";
    [System.Text.Json.Serialization.JsonIgnore] public double BuildHours => What?.BuildHours ?? Base?.BuildHours ?? 0;

    /// <summary>Tonnes of each good it takes in all.</summary>
    public Dictionary<string, double> Materials() => Construction.Tonnes(What?.Materials ?? Base?.Materials);

    /// <summary>Tonnes of a good still to come.</summary>
    public double Missing(string good) => Math.Max(0, Materials().GetValueOrDefault(good) - Laid.GetValueOrDefault(good));

    /// <summary>How much of the materials is in, 0 to 1.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public double Share
    {
        get
        {
            double all = Materials().Values.Sum();
            return all <= 0 ? 1 : Math.Clamp(Laid.Values.Sum() / all, 0, 1);
        }
    }
}

/// <summary>
/// Building in space, the same for a company and a pilot. Whoever owns a station with a free place orders a module for
/// it, or a bigger base (<see cref="Order"/>). A construction ship is hired from whoever has one free
/// (<see cref="ShipModel.Builder"/>): it flies there, too big for any pad, moors beside the station and sets up a yard.
/// The station's market asks for the materials and whoever sells them there, freighters, free traders or pilots, is paid
/// by the station's owner as for any good; what comes in goes to the yard. With all of it there the ship builds, and
/// goes home paid.
/// </summary>
public static class Construction
{
    /// <summary>How long a ship waits at a yard where nothing comes in, hours.</summary>
    public const double StandHours = 24;
    /// <summary>What a yard leaves in the stores of a good the station uses, of what it likes to have.</summary>
    public const double KeepShare = 0.25;

    public static Dictionary<string, double> Tonnes(IEnumerable<RecipePart> parts)
    {
        var all = new Dictionary<string, double>();
        foreach (RecipePart part in parts ?? Array.Empty<RecipePart>())
            if (part?.Item is Good good && part.Amount > 0)
                all[good.Id] = all.GetValueOrDefault(good.Id) + part.Amount;
        return all;
    }

    /// <summary>What an owner has put into building since its stations were set up: the modules added, the stations bought or built, and what is in its yards.</summary>
    public static long Invested(UniverseState state, StationBook book, string owner) =>
        book.Stations.Where(s => CargoShips.OwnerOf(state, s) == owner).Sum(s => s.Owner != owner ? s.Worth : (state.Station(s.Id).Modules ?? new List<string>()).Skip(s.Modules.Length).Sum(m => StationModule.Find(m)?.Worth ?? 0))
        + state.Sites.Values.Where(s => s.Owner == owner).Sum(s => s.Fee + s.Laid.Sum(l => (long)(l.Value * (GoodsCatalog.Find(l.Key)?.BasePrice ?? 0))));

    /// <summary>What is being built at a station, or null.</summary>
    public static SiteRecord At(UniverseState state, string station) => state.Sites.Values.FirstOrDefault(s => s.Station == station);

    /// <summary>What a station's market deals in on top of the rest while something is built there: the site's materials.</summary>
    public static MarketGood[] Demand(UniverseState state, string station) =>
        At(state, station)?.Materials().Where(m => GoodsCatalog.Find(m.Key) != null)
            .Select(m => new MarketGood { Good = GoodsCatalog.Find(m.Key), Stock = (int)Math.Ceiling(m.Value) }).ToArray() ?? Array.Empty<MarketGood>();

    /// <summary>An offer to build something: whose ship, for how much, and how long it takes to get there.</summary>
    public readonly record struct Quote(CargoShipRecord Ship, string Builder, long Fee, double Seconds);

    /// <summary>The cheapest free construction ship for so many hours' work at a station for that owner; one of their own works for nothing.</summary>
    public static Quote? Cheapest(UniverseState state, StationBook book, StationBook.Station station, string owner, double hours, Func<string, IAccount> account) =>
        Fleet(state).Where(s => s.Ship.Site == "" && s.Ship.Phase is CargoShipRecord.Parked or CargoShipRecord.Moored)
            .Select(s => Ask(s.Ship, s.Model, book, station, owner, hours, account)).Where(q => q != null)
            .OrderBy(q => q.Value.Fee).ThenBy(q => q.Value.Seconds).ThenBy(q => q.Value.Ship.Id, StringComparer.Ordinal).FirstOrDefault();

    /// <summary>What the work would cost with any of the construction ships there are, busy or not (below 0: nobody would).</summary>
    public static long About(UniverseState state, StationBook book, StationBook.Station station, string owner, double hours, Func<string, IAccount> account) =>
        Fleet(state).Select(s => Ask(s.Ship, s.Model, book, station, owner, hours, account)).Where(q => q != null).Select(q => q.Value.Fee).DefaultIfEmpty(-1).Min();

    private static IEnumerable<(CargoShipRecord Ship, ShipModel Model)> Fleet(UniverseState state) =>
        state.CargoShips.Values.Select(s => (Ship: s, Model: CargoShips.ModelOf(s))).Where(s => s.Model?.Builder == true);

    private static Quote? Ask(CargoShipRecord ship, ShipModel model, StationBook book, StationBook.Station station, string owner, double hours, Func<string, IAccount> account)
    {
        if (book.Find(ship.Home) is not StationBook.Station home || book.Way(home.Sector, station.Sector) == null || Reactions.Shuts(account(ship.Owner), Staff.ActorOf(owner)))
            return null;
        double way = home == station ? 0 : book.Seconds(home, station, model, 0);
        double margin = account(ship.Owner)?.Margin ?? 0;
        long fee = ship.Owner == owner ? 0 : (long)Math.Ceiling((hours + 2 * way / 3600) * model.HirePerHour * (1 + margin) + CargoShips.TollsBetween(book, home, station) * 2);
        return new Quote(ship, ship.Owner, fee, way);
    }

    /// <summary>A station has a place free for another module.</summary>
    public static bool Room(UniverseState state, StationBook.Station station) => (state.Station(station.Id).Modules?.Count ?? station.Modules.Length) < station.Slots;

    /// <summary>Its owner has something built at a station: null if it is under way, else why it can't be. A base goes up in its owner's style (<see cref="StationShape.StyleOf"/>), or in the shape and paint a pilot picked.</summary>
    public static string Order(UniverseState state, StationBook book, StationBook.Station station, string owner, StationModule module, StationPlan plan = null, string shape = "", string paint = "")
    {
        if (CargoShips.OwnerOf(state, station) != owner)
            return "Only its owner can build here.";
        if (state.Station(station.Id).Abandoned)
            return "Nobody runs this station.";
        if (At(state, station.Id) != null)
            return "Something is being built here already.";
        if (module == null && plan == null)
            return "Nobody builds that.";
        if (module != null && !Room(state, station))
            return "There is no place free.";
        var site = new SiteRecord { Id = $"site-{++state.SitesEver}", Station = station.Id, Module = module?.Id ?? "", Plan = plan?.Id ?? "", Owner = owner, Posted = state.Clock, Moved = state.Clock };
        if (plan != null)
            (site.Shape, site.Paint) = StationShape.StyleOf(owner, station, shape, paint);
        state.Sites[site.Id] = site;
        Changed(state, station);
        return null;
    }

    /// <summary>It is called off: what was in the yard goes to the station's stores, and the hire back to whoever put it up, unless the work had started.</summary>
    public static void CallOff(UniverseState state, StationBook book, SiteRecord site, Func<string, IAccount> account)
    {
        state.Sites.Remove(site.Id);
        StationRecord record = state.Station(site.Station);
        foreach ((string good, double tonnes) in site.Laid)
            record.Stock[good] = record.Stock.GetValueOrDefault(good) + tonnes;
        if (account(site.Ready > 0 ? site.Builder : site.Owner) is IAccount to)
            to.Credits += site.Fee;
        if (state.CargoShips.GetValueOrDefault(site.Ship) is CargoShipRecord ship)
            ship.Site = "";
        if (book.Find(site.Station) is StationBook.Station station)
            Changed(state, station);
    }

    // What its market deals in follows. What it starts to deal in it has none of: only a new universe's stations open stocked
    private static void Changed(UniverseState state, StationBook.Station station)
    {
        StationRecord record = state.Station(station.Id);
        station.Fit(record.Modules ?? new List<string>(), Demand(state, station.Id));
        foreach (string id in record.Stock.Count == 0 ? Array.Empty<string>() : station.Goods.Select(g => g.Good.Id).Concat(station.Outfits.Select(o => o.Id)))
            record.Stock.TryAdd(id, 0);
        Universe.Current?.TellWorks(station.Id);
    }

    public static void Work(UniverseState state, StationBook book, Func<string, IAccount> account)
    {
        foreach (SiteRecord site in state.Sites.Values.OrderBy(s => s.Posted).ThenBy(s => s.Id, StringComparer.Ordinal).ToList())
        {
            if (book.Find(site.Station) is not StationBook.Station station || site.What == null && site.Base == null)
            {
                state.Sites.Remove(site.Id);
                continue;
            }
            // Sold, or left with nobody to run it: whoever has it now starts again if they want
            if (CargoShips.OwnerOf(state, station) != site.Owner || state.Station(station.Id).Abandoned)
            {
                CallOff(state, book, site, account);
                continue;
            }
            Work(site, station, state, book, account);
        }
    }

    private static void Work(SiteRecord site, StationBook.Station station, UniverseState state, StationBook book, Func<string, IAccount> account)
    {
        CargoShipRecord ship = state.CargoShips.GetValueOrDefault(site.Ship);
        if (site.Ship != "" && ship == null)
        {
            // Lost: its owner gives the hire back, and another has to be found
            Release(site, null, state, account);
            Tell(site, state, $"The ship building your {site.Name.ToLowerInvariant()} at {{0}} was lost. Another will be hired.");
        }
        if (site.Ready > 0)
        {
            if (state.Clock >= site.Ready)
                Finish(site, station, ship, state, book, account);
            return;
        }
        StationRecord record = state.Station(station.Id);
        bool whole = true;
        foreach ((string good, double tonnes) in site.Materials())
        {
            double missing = tonnes - site.Laid.GetValueOrDefault(good);
            if (missing <= 1e-6)
                continue;
            // Its works need some of it too: the yard leaves them that much
            double keep = Market.Net(good, station.Goods, station.Factories) < 0 ? (station.Bare.With((record.Modules ?? new List<string>()).Select(StationModule.Find)).Goods.FirstOrDefault(g => g.Good.Id == good)?.Stock ?? 0) * KeepShare : 0;
            double take = Math.Min(missing, record.Stock.GetValueOrDefault(good) - keep);
            if (take > 0)
            {
                record.Stock[good] -= take;
                Market.PassOn(record, good, take);
                site.Laid[good] = site.Laid.GetValueOrDefault(good) + take;
                site.Moved = state.Clock;
            }
            whole &= missing - take <= 1e-6;
        }
        if (ship == null)
        {
            if ((whole || !site.Stood) && Cheapest(state, book, station, site.Owner, site.BuildHours, account) is Quote quote)
                Hire(site, quote, state, account);
            return;
        }
        if (ship.Phase != CargoShipRecord.Moored || ship.At != station.Id)
            return;
        if (whole)
        {
            site.Started = state.Clock;
            site.Ready = state.Clock + site.BuildHours * 3600;
            Universe.Current?.TellWorks(station.Id);
        }
        else if (state.Clock - Math.Max(site.Moved, ship.Arrives) > StandHours * 3600)
        {
            site.Stood = true;
            Release(site, ship, state, account);
            Tell(site, state, $"The ship hired for your {site.Name.ToLowerInvariant()} at {{0}} waited for materials in vain and left. Another comes when they are in.");
        }
    }

    private static void Hire(SiteRecord site, Quote quote, UniverseState state, Func<string, IAccount> account)
    {
        if (quote.Fee > 0)
        {
            if (account(site.Owner) is not IAccount payer || payer.Credits < quote.Fee)
                return;
            payer.Credits -= quote.Fee;
        }
        site.Fee = quote.Fee;
        site.Builder = quote.Builder;
        site.Ship = quote.Ship.Id;
        quote.Ship.Site = site.Id;
        quote.Ship.NextLook = state.Clock;
        Universe.Current?.TellWorks(site.Station);
    }

    // Its ship goes, unpaid
    private static void Release(SiteRecord site, CargoShipRecord ship, UniverseState state, Func<string, IAccount> account)
    {
        if (account(site.Owner) is IAccount payer)
            payer.Credits += site.Fee;
        site.Fee = 0;
        site.Ship = site.Builder = "";
        site.Started = site.Ready = 0;
        if (ship != null)
            ship.Site = "";
        Universe.Current?.TellWorks(site.Station);
    }

    private static void Finish(SiteRecord site, StationBook.Station station, CargoShipRecord ship, UniverseState state, StationBook book, Func<string, IAccount> account)
    {
        state.Sites.Remove(site.Id);
        if (account(site.Builder) is IAccount builder)
            builder.Credits += site.Fee;
        if (ship != null)
        {
            ship.Site = "";
            ship.Delivered += (long)site.Laid.Values.Sum();
        }
        if (site.What != null)
        {
            var modules = new List<string>(state.Station(station.Id).Modules ?? new List<string>()) { site.Module };
            state.Station(station.Id).Modules = modules;
            Changed(state, station);
            Tell(site, state, $"Your {site.Name.ToLowerInvariant()} at {{0}} is finished and at work.");
        }
        else
        {
            Bases.Open(site, station, state, book, account);
            Changed(state, station);
        }
    }

    private static void Tell(SiteRecord site, UniverseState state, string text)
    {
        if (Staff.IsPilot(site.Owner))
            Notices.Tell(state, site.Owner, text, site.Station);
    }
}
