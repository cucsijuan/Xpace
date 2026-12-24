using System;
using System.Collections.Generic;
using System.Linq;

namespace Xpace.World;

/// <summary>
/// How owners grow. Every so often each one with money to spare looks at what it could make: at the prices it knows,
/// what is short and pays for a module soon enough it has built (<see cref="Construction"/>), as a pilot would at the
/// station's terminal. With no place left it has a bigger base built. And a company in trouble can be bought whole by
/// one with the money for it: only the universe's main powers (<see cref="Organisation.Permanent"/>) can't.
/// </summary>
public static class Growth
{
    /// <summary>How often owners look at it, seconds.</summary>
    public const double LookSeconds = 1800;
    /// <summary>A company with this much, or this many stations, is called a corporation from then on.</summary>
    public const long CorporationCredits = 12_000_000;
    public const int CorporationStations = 4;

    private static readonly Personality Ordinary = new();

    public static void Work(UniverseState state, StationBook book, Func<string, IAccount> account)
    {
        if (state.Clock < state.NextGrowth)
            return;
        state.NextGrowth = state.Clock + LookSeconds;
        foreach (OrganisationRecord company in state.Organisations.Values.OrderBy(o => o.Id, StringComparer.Ordinal).ToList())
        {
            if (company.Id == Solvency.Abandoned || company.TakenOverBy != "")
                continue;
            List<StationBook.Station> stations = book.Stations.Where(s => CargoShips.OwnerOf(state, s) == company.Id).ToList();
            if (company.Kind == "" && Kind(company) is not ("Corporation" or "Authority") && (company.Credits >= CorporationCredits || stations.Count >= CorporationStations))
                company.Kind = "Corporation";
            if (company.BrokeSince >= 0)
                Rescue(company, stations, state, book, account);
            else if (stations.Count > 0)
                Expand(company, stations, state, book, account);
        }
    }

    /// <summary>What an organisation is, as players read it.</summary>
    public static string Kind(OrganisationRecord company) => company.Kind != "" ? company.Kind : OrganisationCatalog.Find(company.Id)?.Kind ?? "Company";

    private static void Expand(OrganisationRecord company, List<StationBook.Station> stations, UniverseState state, StationBook book, Func<string, IAccount> account)
    {
        Personality nature = company.Nature ?? Ordinary;
        if (state.Sites.Values.Any(s => s.Owner == company.Id) || state.Clock < company.BuiltLast + nature.BuildEveryHours * 3600)
            return;
        double upkeep = Solvency.Upkeep(company.Id, state, book);
        double spare = Math.Min(company.Credits * nature.Ambition, company.Credits - upkeep * (nature.ReserveHours + nature.GraceHours));
        var ideas = stations.Where(s => !state.Station(s.Id).Abandoned && !state.Station(s.Id).Idle && !state.Sales.ContainsKey($"{SaleRecord.Station}:{s.Id}"))
            .SelectMany(s => BuildCatalog.Current.Modules.Where(m => m != null && m.Lines.Length > 0 && m.Outfits.Length == 0 && book.Suits(m, s.Sector))
                .Select(m => (Station: s, Module: m, Payback: Payback(company, s, m, state, book))))
            .Where(i => i.Payback <= nature.PaybackHours).OrderBy(i => i.Payback).ThenBy(i => i.Station.Id, StringComparer.Ordinal).ThenBy(i => i.Module.Id, StringComparer.Ordinal).ToList();
        // Short for a day and not for a moment
        string thought = ideas.Select(i => Makes(i.Module)).FirstOrDefault() ?? "";
        if (thought != company.Mulling)
            (company.Mulling, company.MullingSince) = (thought, state.Clock);
        if (thought == "" || state.Clock - company.MullingSince < nature.MullHours * 3600)
            return;
        foreach (var idea in ideas.Where(i => Makes(i.Module) == thought))
        {
            StationModule module = idea.Module;
            StationPlan plan = null;
            if (!Construction.Room(state, idea.Station))
            {
                plan = BuildCatalog.Current.Bigger(idea.Station.Slots);
                if (plan == null)
                    continue;
                module = null;
            }
            // A module with nothing to run on is no use: panels first
            else if (Power(idea.Station) < module.Energy && module.Id != Panels)
                module = StationModule.Find(Panels) ?? module;
            long fee = Construction.About(state, book, idea.Station, company.Id, module?.BuildHours ?? plan.BuildHours, account);
            if (fee < 0 || (module?.Worth ?? plan.Worth) * 1.3 + fee > spare)
                continue;
            if (Construction.Order(state, book, idea.Station, company.Id, module, plan) == null)
            {
                company.BuiltLast = state.Clock;
                return;
            }
        }
    }

    private static string Makes(StationModule module) => module.Lines.Select(l => Recipe.IdOf(l.Recipe?.Output)).FirstOrDefault() ?? "";

    private const string Panels = "solar_array";

    /// <summary>The energy a station makes and doesn't use, an hour.</summary>
    public static double Power(StationBook.Station station) =>
        WorkforceSpec.Current?.Energy?.Good is Good energy ? Market.Net(energy.Id, station.Goods, station.Factories) : 0;

    /// <summary>How long a module at that station would take to earn what it costs, hours, at the prices its owner knows (infinite: it wouldn't, or nobody is short of it).</summary>
    public static double Payback(IAccount owner, StationBook.Station station, StationModule module, UniverseState state, StationBook book)
    {
        double hour = -module.UpkeepPerHour;
        // Everyone sees a yard: one of the kind going up already is enough
        if (state.Sites.Values.Any(s => s.Module == module.Id))
            return double.PositiveInfinity;
        bool wanted = false;
        foreach (FactoryLine line in module.Lines.Where(l => l?.Recipe?.Output is Good))
        {
            var good = (Good)line.Recipe.Output;
            if (!good.Traded || Known(owner, good.Id, true, state, book) is not double pays)
                return double.PositiveInfinity;
            wanted |= pays >= good.BasePrice * (owner.Nature ?? Ordinary).BuildAbovePrice;
            hour += line.PerHour * pays;
            // Of what it is made there has to be some to spare, or it would only take it from others
            if (line.Recipe.Inputs.Any(p => p?.Item is Good input && input.Traded && !Plenty(owner, input.Id, state, book)))
                return double.PositiveInfinity;
            foreach (RecipePart part in line.Recipe.Inputs.Where(p => p?.Item is Good))
                hour -= line.PerHour * part.Amount * (Known(owner, ((Good)part.Item).Id, false, state, book) ?? ((Good)part.Item).BasePrice);
        }
        return wanted && hour > 0 ? module.Worth / hour : double.PositiveInfinity;
    }

    // What those who use a good pay for it, or those who make it ask, on the average, as an owner knows it: its own
    // stations as they are, the rest as it last heard
    private static double? Known(IAccount owner, string good, bool selling, UniverseState state, StationBook book)
    {
        var prices = new List<long>();
        foreach (StationBook.Station station in book.Stations)
        {
            if (station.Goods.FirstOrDefault(g => g.Good.Id == good) is not MarketGood line)
                continue;
            double net = Market.Net(good, station.Goods, station.Factories);
            if (selling ? net >= 0 : net <= 0)
                continue;
            StationRecord record = state.Station(station.Id);
            long price = -1;
            if (owner is OrganisationRecord company && CargoShips.OwnerOf(state, station) == company.Id)
                price = selling ? Market.SellPrice(record, line) : Market.BuyPrice(record, line);
            else if (owner.Known.GetValueOrDefault(station.Id)?.Goods.GetValueOrDefault(good) is GoodNews news)
                price = selling ? news.Sell : news.Buy;
            if (price > 0)
                prices.Add(price);
        }
        return prices.Count == 0 ? null : prices.Average();
    }

    // Those who make a good, as far as an owner knows, have more of it than they like to keep
    private static bool Plenty(IAccount owner, string good, UniverseState state, StationBook book)
    {
        double have = 0, like = 0;
        foreach (StationBook.Station station in book.Stations)
        {
            if (station.Goods.FirstOrDefault(g => g.Good.Id == good) is not MarketGood line || Market.Net(good, station.Goods, station.Factories) <= 0)
                continue;
            double stock = owner is OrganisationRecord company && CargoShips.OwnerOf(state, station) == company.Id
                ? state.Station(station.Id).Stock.GetValueOrDefault(good) : owner.Known.GetValueOrDefault(station.Id)?.Goods.GetValueOrDefault(good)?.Stock ?? -1;
            if (stock >= 0)
                (have, like) = (have + stock, like + line.Stock);
        }
        return like > 0 && have >= like * 1.2;
    }

    // Broke: whoever dares and can takes it over with all it has and all it owes, before it is sold bit by bit
    private static void Rescue(OrganisationRecord company, List<StationBook.Station> stations, UniverseState state, StationBook book, Func<string, IAccount> account)
    {
        if (stations.Count == 0 || OrganisationCatalog.Find(company.Id)?.Permanent == true || state.Clock - company.BrokeSince < (company.Nature ?? Ordinary).GraceHours * 1800)
            return;
        double worth = stations.Sum(s => (double)s.Worth) + state.CargoShips.Values.Where(s => s.Owner == company.Id).Sum(s => (double)(CargoShips.ModelOf(s)?.Worth ?? 0));
        double upkeep = Solvency.Upkeep(company.Id, state, book);
        OrganisationRecord buyer = state.Organisations.Values.Where(o => o != company && o.Id != Solvency.Abandoned && o.TakenOverBy == "" && o.BrokeSince < 0 && o.Nature != null)
            .Where(o => worth * o.Nature.TakeoverShare <= o.Credits * o.Nature.Ambition
                        && o.Credits - worth * o.Nature.TakeoverShare >= (upkeep + Solvency.Upkeep(o.Id, state, book)) * (o.Nature.ReserveHours + o.Nature.GraceHours))
            .OrderByDescending(o => o.Nature.Ambition).ThenByDescending(o => o.Credits).ThenBy(o => o.Id, StringComparer.Ordinal).FirstOrDefault();
        if (buyer == null)
            return;
        buyer.Credits -= (long)(worth * buyer.Nature.TakeoverShare);        // to whoever owned it, who leave with it
        TakeOver(state, company, buyer);
    }

    /// <summary>All a company has is another's from now on: its stations, ships, orders, building sites, people and money.</summary>
    public static void TakeOver(UniverseState state, OrganisationRecord company, OrganisationRecord buyer)
    {
        buyer.Credits += company.Credits;
        company.Credits = 0;
        company.TakenOverBy = buyer.Id;
        company.Parent = buyer.Id;
        company.BrokeSince = -1;
        foreach (StationRecord station in state.Stations.Values.Where(s => s.Owner == company.Id))
            station.Owner = buyer.Id;
        foreach (CargoShipRecord ship in state.CargoShips.Values.Where(s => s.Owner == company.Id))
            ship.Owner = buyer.Id;
        foreach (ShipOrderRecord order in state.ShipOrders.Values.Where(o => o.Owner == company.Id))
            order.Owner = buyer.Id;
        foreach (SiteRecord site in state.Sites.Values)
        {
            if (site.Owner == company.Id)
                site.Owner = buyer.Id;
            if (site.Builder == company.Id)
                site.Builder = buyer.Id;
        }
        foreach (PersonRecord person in state.People.Values.Where(p => p.Employer == company.Id))
            person.Employer = buyer.Id;
        foreach (ContractRecord contract in state.Contracts.Values.Where(c => c.Giver == company.Id))
            contract.Giver = buyer.Id;
        foreach (SaleRecord sale in state.Sales.Values.Where(s => s.Seller == company.Id).ToList())
            state.Sales.Remove(sale.Id);
        foreach ((string actor, long price) in company.Bounties)
            buyer.Bounties[actor] = Math.Max(buyer.Bounties.GetValueOrDefault(actor), price);
        company.Bounties.Clear();
    }
}
