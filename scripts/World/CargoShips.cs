using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Xpace.World;

/// <summary>
/// The universe's work, whether anyone is looking or not: every station brought up to date, and every cargo ship
/// (<see cref="CargoShipRecord"/>) doing its job by the same rules as a pilot. A ship works for its home station, for
/// its owner: when the home runs short of something it uses it goes to the cheapest maker of it that has some, pays
/// the market's prices and the tolls out of its owner's money, and brings it back. Voyages take what the ship's real
/// numbers say. It asks each station for a pad as it comes near: the nearest free one that fits; none free, it holds
/// there, in line with everyone else who waits for one (<see cref="PadQueue"/>). It stands on that pad and leaves from it. Only the universe's owner runs it.
/// </summary>
public static class CargoShips
{
    /// <summary>Gives each station the fleet it starts with, once: after that, ships are ordered and built.</summary>
    public static void Muster(UniverseState state, StationBook book, Func<string, IAccount> account)
    {
        book.Fit(state);
        foreach (StationBook.Station station in book.Stations.ToList())
        {
            StationRecord record = state.Station(station.Id);
            if (record.Mustered)
                continue;
            record.Mustered = true;
            for (int line = 0; line < (station.Fleet?.Length ?? 0); line++)
                for (int n = 0, count = station.Fleet[line]?.Model?.Scout == true ? Scouts(station, OwnerOf(state, station), station.Fleet[line], state, book, account) : station.Fleet[line]?.Count ?? 0;
                     station.Fleet[line]?.Model != null && !station.Fleet[line].WhenThreatened && n < count; n++)
                {
                    string id = $"{station.Id}-{line + 1}-{n + 1}";
                    if (state.CargoShips.ContainsKey(id))
                        continue;
                    var ship = new CargoShipRecord
                    {
                        Id = id, Model = station.Fleet[line].Model.ResourcePath, Owner = OwnerOf(state, station), Home = station.Id, At = station.Id,
                        NextLook = state.Clock + n * 60,
                    };
                    state.CargoShips[id] = ship;
                    if (station.Fleet[line].Model.Builder)
                    {
                        Moor(ship, station, state);
                        continue;
                    }
                    // From the far end of the station's pads: the first hangars stay open for those who come
                    if (station.Pads.LastOrDefault(p => book.Fits(p, station.Fleet[line].Model) && Free(station, p, state)) is StationBook.Pad pad)
                        Take(ship, station, pad, state);
                }
        }
    }

    /// <summary>The free people as they are set up, for what they do.</summary>
    public static PopulationSpec Population;

    /// <summary>A ship of someone's own, on a pad at a station, from the start.</summary>
    public static void Enlist(string owner, string id, ShipModel model, StationBook.Station at, UniverseState state, StationBook book)
    {
        var ship = new CargoShipRecord { Id = id, Model = model.ResourcePath, Owner = owner, Home = at.Id, At = at.Id, NextLook = state.Clock, Pilot = state.People.GetValueOrDefault(owner)?.Name ?? "" };
        state.CargoShips[id] = ship;
        if (at.Pads.LastOrDefault(p => book.Fits(p, model) && Free(at, p, state)) is StationBook.Pad pad)
            Take(ship, at, pad, state);
    }

    /// <summary>The nearest yard to a station that builds the model, or null.</summary>
    public static StationBook.Station YardFor(ShipModel model, StationBook.Station home, StationBook book) =>
        book.Stations.Where(s => s.Shipyard?.Contains(model) == true && book.Way(home.Sector, s.Sector) != null).OrderBy(s => book.Way(home.Sector, s.Sector).Count).FirstOrDefault();

    /// <summary>Someone orders a ship of their own, to stand at a station, from the nearest yard that builds it.</summary>
    public static void OrderFor(string owner, ShipModel model, StationBook.Station home, UniverseState state, StationBook book)
    {
        if (YardFor(model, home, book) is not StationBook.Station yard)
            return;
        string id = $"{owner}-ship";
        state.ShipOrders[id] = new ShipOrderRecord { Id = id, Model = model.ResourcePath, Owner = owner, Home = home.Id, Yard = yard.Id };
    }

    /// <summary>It flies to a station with nothing to do there but be there.</summary>
    public static bool Hop(CargoShipRecord ship, ShipModel model, StationBook.Station to, UniverseState state, StationBook book, Func<string, IAccount> account)
    {
        ship.Home = to.Id;
        ship.State = CargoShipRecord.Returning;
        Depart(ship, model, to, state, book, account);
        return true;
    }

    /// <summary>It goes to fetch a good, for its <see cref="CargoShipRecord.Home"/>, as a working ship does.</summary>
    public static bool FetchFor(CargoShipRecord ship, ShipModel model, string good, StationBook.Station from, UniverseState state, StationBook book, Func<string, IAccount> account, string contract = "")
    {
        ship.Contract = contract;
        Fetch(ship, model, good, from, state, book, account);
        return true;
    }

    /// <summary>The station lets the actor in: its owner has no price on their head (<see cref="Reactions.Shuts"/>).</summary>
    public static bool Welcomes(StationBook.Station station, string actor, UniverseState state, Func<string, IAccount> account) =>
        !Reactions.Shuts(account(OwnerOf(state, station)), Staff.ActorOf(actor));

    /// <summary>The station will let them dock: it has nothing against them, or they carry a false callsign that will pass.</summary>
    public static bool Admits(StationBook.Station station, string actor, UniverseState state, Func<string, IAccount> account) =>
        Welcomes(station, actor, state, account) || account(actor) is PersonRecord person && Registries.Usable(state, person) != null;

    /// <summary>
    /// The callsign the ship's crew has its radio send to dock at the station ("": its own): a person who goes outside the
    /// law docks at a lawful station as someone else, to copy its registry, if they carry a false callsign that will
    /// pass; one with a price on their head there has no other way in. Someone who keeps coming back to a station under a
    /// callsign (<see cref="PersonRecord.HauntAs"/>, a story's role) sends that one there.
    /// </summary>
    public static string Disguise(CargoShipRecord ship, StationBook.Station station, UniverseState state, Func<string, IAccount> account) =>
        account(ship.Owner) is not PersonRecord person ? ""
        : person.Haunt == station.Id && person.HauntAs != "" && Registries.Usable(state, person.HauntAs) != null ? person.HauntAs
        : Registries.Usable(state, person) is ForgedRecord forged && (Heist(station, person, state, account) || !Welcomes(station, ship.Owner, state, account)) ? forged.Callsign : "";

    /// <summary>A person whose nature goes outside the law as far as fences' owners do (<see cref="PopulationSpec.FenceShadiness"/>).</summary>
    public static bool Shady(PersonRecord person) =>
        (person.Personality?.Shadiness ?? 0) >= (Universe.Current?.Population?.FenceShadiness ?? 0.5);

    /// <summary>A shady person would copy this lawful station's registry: it keeps one, and it has something new for them.</summary>
    public static bool Heist(StationBook.Station station, PersonRecord person, UniverseState state, Func<string, IAccount> account) =>
        Shady(person) && station.RegistryMax > 0 && !People.Fences(station, Universe.Current?.Population, state, account) &&
        Registries.Fresh(state.Station(station.Id), person.Id, station.RegistryFreshHours, state.Clock) &&
        !(person.Spotted.TryGetValue(station.Id, out double seen) && state.Clock - seen < (person.Personality?.SpottedHours ?? 24) * 3600);

    /// <summary>What the gates between two stations ask.</summary>
    public static long TollsBetween(StationBook book, StationBook.Station from, StationBook.Station to) => Tolls(book, from, to);

    /// <summary>
    /// A ship on a record was destroyed there: those of its crew with a pod to get to and the time get away
    /// (<see cref="Escapes"/>), and the ship is gone (<see cref="Lose"/>).
    /// </summary>
    public static void Destroyed(UniverseState state, CargoShipRecord ship, Escapes.Wreck wreck, StationBook book, Func<string, IAccount> account)
    {
        List<CargoShipRecord> pods = Escapes.Abandon(state, ship, ship.Owner, ship.Model, wreck, book, account);
        Lose(state, ship.Id);
        if (pods.Count > 0)
            Notices.Tell(state, ship.Owner, $"{Escapes.Names(pods.SelectMany(p => p.Aboard).Select(m => m.Actor), state)} got away in an escape pod, for {{0}}.", pods[0].Going, wreck.Sector);
    }

    /// <summary>A ship is gone, and what it carried with it: its owner has one less, and its pad is free. A person's only ship takes them with it.</summary>
    public static void Lose(UniverseState state, string id)
    {
        Release(state, id);
        if (state.CargoShips.GetValueOrDefault(id)?.Owner is string owner && state.People.ContainsKey(owner) &&
            !state.CargoShips.Values.Any(s => s.Id != id && s.Owner == owner && (ModelOf(s)?.Pod != true || Crews.Member(s, owner) != null)))
            People.Died(state, owner);
        if (!state.CargoShips.Remove(id, out CargoShipRecord ship))
            return;
        if (Staff.IsPilot(ship.Owner))
            Notices.Tell(state, ship.Owner, $"Your {ModelOf(ship)?.Name} {CallsignOf(ship.Id)} was lost{(state.People.TryGetValue(Crews.At(ship, CrewPost.Pilot) ?? "", out PersonRecord pilot) ? $", and {pilot.Name} with it" : "")}.", "", FleetNet.LastSector(state, ship.Owner, ship.Id));
        Crews.Lost(state, ship, ship.Owner);
        if (ship.Dock == 0)
            return;
        state.Station(ship.Phase == CargoShipRecord.Landing ? ship.Going : ship.At).CargoPads.Remove(Key(ship.Dock, ship.Pad));
    }

    // Its escorts have done with it
    private static void Release(UniverseState state, string ward)
    {
        foreach (CargoShipRecord escort in state.CargoShips.Values.Where(s => s.Ward == ward))
            escort.Ward = "";
    }

    public static ShipModel ModelOf(CargoShipRecord ship) => ResourceLoader.Exists(ship.Model) ? Xpace.World.ResourceCache.Load<ShipModel>(ship.Model) : null;

    // An owner short of the fleet a station needs orders what is missing from the nearest yard that builds it
    private static void Order(UniverseState state, StationBook book, Func<string, IAccount> account)
    {
        foreach (StationBook.Station station in book.Stations)
            foreach (FleetLine line in station.Fleet ?? Array.Empty<FleetLine>())
            {
                if (line?.Model == null)
                    continue;
                string owner = OwnerOf(state, station);
                if (state.Station(station.Id).Abandoned)
                    continue;
                if (line.WhenThreatened && !Reactions.Threatened(account(owner) as OrganisationRecord, OrganisationCatalog.Find(owner)?.Personality, state.Clock))
                    continue;
                string model = line.Model.ResourcePath;
                int fleet = line.Model.Scout ? Scouts(station, owner, line, state, book, account)
                    : line.Count + (line.WhenThreatened || line.Model.Builder ? 0 : Grown(station, owner, line, state, account));
                int have = state.CargoShips.Values.Count(s => s.Home == station.Id && s.Owner == owner && s.Model == model && s.Orders == "") + state.ShipOrders.Values.Count(o => o.Home == station.Id && o.Owner == owner && o.Model == model && !o.Private);
                StationBook.Station yard = book.Stations.Where(s => s.Shipyard?.Contains(line.Model) == true && book.Way(station.Sector, s.Sector) != null)
                    .OrderBy(s => book.Way(station.Sector, s.Sector).Count).ThenBy(s => s.At.DistanceTo(station.At)).FirstOrDefault();
                for (; yard != null && have < fleet; have++)
                {
                    StationRecord record = state.Station(station.Id);
                    string id = $"{station.Id}-R{++record.Ordered}";
                    var wanted = line.Fitting.Count > 0 ? line.Fitting : line.Model.Hull.Fitting;
                    state.ShipOrders[id] = new ShipOrderRecord
                    {
                        Id = id, Model = model, Owner = OwnerOf(state, station), Home = station.Id, Yard = yard.Id,
                        Fittings = wanted.Where(f => f.Value != null).ToDictionary(f => f.Key, f => f.Value.ResourcePath),
                    };
                }
            }
    }

    // Deep and lasting demand that its own ships and the free traders together can't meet, with money to spare: that is when
    // an owner adds a ship. Short for a while only leaves room for free traders, and a good nobody wants leaves it as it is
    private static int Grown(StationBook.Station station, string owner, FleetLine line, UniverseState state, Func<string, IAccount> account)
    {
        StationRecord record = state.Station(station.Id);
        if (account(owner) is not OrganisationRecord company || OrganisationCatalog.Find(owner)?.Personality is not Personality nature)
            return record.ExtraShips;
        bool shortOf = station.Goods.Any(g => g.Good.Traded && Market.Net(g.Good.Id, station.Goods, station.Factories) < 0 && record.Stock.GetValueOrDefault(g.Good.Id) < g.Stock * nature.GrowShortBelow);
        bool busy = !state.CargoShips.Values.Any(s => s.Home == station.Id && s.Owner == owner && s.Phase is CargoShipRecord.Parked or CargoShipRecord.Moored && s.State == CargoShipRecord.Waiting);
        if (!shortOf || !busy)
        {
            record.ShortSince = -1;
            return record.ExtraShips;
        }
        if (record.ShortSince < 0)
            record.ShortSince = state.Clock;
        if (state.Clock - record.ShortSince >= nature.GrowAfterHours * 3600 && record.ExtraShips < nature.MostExtraShips && company.Credits * nature.Ambition >= line.Model.Worth * 2)
        {
            record.ExtraShips++;
            record.ShortSince = -1;
        }
        return record.ExtraShips;
    }

    // How many scouts keep the news of a home's trading partners good: one round of them all, nearest next, against half the
    // time news stays good (a station is looked at again once what is known of it is that old). No more than the line's count,
    // and none more than it has while its owner hasn't the money to spare
    private static int Scouts(StationBook.Station home, string owner, FleetLine line, UniverseState state, StationBook book, Func<string, IAccount> account)
    {
        int have = state.CargoShips.Values.Count(s => s.Home == home.Id && s.Owner == owner && s.Model == line.Model.ResourcePath)
                   + state.ShipOrders.Values.Count(o => o.Home == home.Id && o.Owner == owner && o.Model == line.Model.ResourcePath);
        double round = Round(home, owner, line.Model, state, book, account);
        int wanted = round <= 0 ? 0 : Math.Min(line.Count, (int)Math.Ceiling(round / (line.Model.NewsHours * 3600 / 2)));
        bool spare = account(owner) is IAccount money && money.Credits * (OrganisationCatalog.Find(owner)?.Personality?.Ambition ?? 0.5f) >= line.Model.Worth * 2;
        return wanted > have && !spare ? have : wanted;
    }

    private static readonly Dictionary<(string Home, string Owner, string Model), (double Clock, double Seconds)> Rounds = new();

    /// <summary>How long a scout takes to look at every station its home trades with and come back (s; 0: there are none). Worked out again every hour.</summary>
    public static double Round(StationBook.Station home, string owner, ShipModel model, UniverseState state, StationBook book, Func<string, IAccount> account)
    {
        var key = (home.Id, owner, model.ResourcePath);
        if (Rounds.TryGetValue(key, out var known) && Math.Abs(state.Clock - known.Clock) < 3600)
            return known.Seconds;
        List<StationBook.Station> left = Partners(home, owner, model, state, book, account).ToList();
        double seconds = 0;
        StationBook.Station at = home;
        while (left.Count > 0)
        {
            StationBook.Station next = left.OrderBy(s => book.Seconds(at, s, model, 0)).First();
            seconds += book.Seconds(at, next, model, 0);
            left.Remove(next);
            at = next;
        }
        if (at != home)
            seconds += book.Seconds(at, home, model, 0);
        Rounds[key] = (state.Clock, seconds);
        return seconds;
    }

    /// <summary>
    /// The stations a home trades with that another owner runs and lets the owner in: those that make a good the home uses,
    /// or use a good it makes; a pad there takes the ship.
    /// </summary>
    public static IEnumerable<StationBook.Station> Partners(StationBook.Station home, string owner, ShipModel model, UniverseState state, StationBook book, Func<string, IAccount> account) =>
        book.Stations.Where(s => s != home && OwnerOf(state, s) != owner && book.Way(home.Sector, s.Sector) != null
                                 && s.Pads.Any(p => book.Fits(p, model)) && Welcomes(s, owner, state, account)
                                 && home.Goods.Any(g => g.Good.Traded && Opposite(g.Good.Id, home, s)));

    private static bool Opposite(string good, StationBook.Station home, StationBook.Station other)
    {
        double ours = Market.Net(good, home.Goods, home.Factories);
        double theirs = other.Goods.Any(g => g.Good.Id == good) ? Market.Net(good, other.Goods, other.Factories) : 0;
        return ours != 0 && theirs != 0 && Math.Sign(ours) != Math.Sign(theirs);
    }

    // A scout goes to the partner its owner knows least freshly, once that news is half as old as news stays good, and on
    // from there while what it carries will still be good when it gets home; then home, to tell
    private static bool Scout(CargoShipRecord ship, ShipModel model, UniverseState state, StationBook book, Func<string, IAccount> account)
    {
        if (book.Find(ship.At) is not StationBook.Station here || book.Find(ship.Home) is not StationBook.Station home || account(ship.Owner) is not IAccount money)
            return false;
        double good = model.NewsHours * 3600;
        double Known(StationBook.Station s) => Math.Max(money.Known.GetValueOrDefault(s.Id)?.AsOf ?? double.MinValue, ship.News.GetValueOrDefault(s.Id)?.AsOf ?? double.MinValue);
        double oldest = ship.News.Count == 0 ? state.Clock : ship.News.Values.Min(n => n.AsOf);
        foreach (StationBook.Station next in Partners(home, ship.Owner, model, state, book, account)
                     .Where(s => s != here && state.Clock - Known(s) >= good / 2)
                     .OrderBy(Known).ThenBy(s => book.Seconds(here, s, model, 0)))
        {
            double back = book.Seconds(here, next, model, 0) + book.Seconds(next, home, model, 0);
            if (state.Clock + back - Math.Min(oldest, state.Clock + book.Seconds(here, next, model, 0)) > good)
                continue;                               // what it would bring home would be no use by then
            if (money.Credits < Tolls(book, here, next) + Tolls(book, next, home) || Feared(book, model, here, next, state.Clock, money, 0))
                continue;
            ship.State = CargoShipRecord.Scouting;
            Depart(ship, model, next, state, book, account);
            return true;
        }
        if (here == home)
            return false;
        ship.State = CargoShipRecord.Returning;
        Depart(ship, model, home, state, book, account);
        return true;
    }

    // A yard starts on an order when it has the materials and the buyer the money, and hands the ship over on a free pad
    private static void Build(UniverseState state, StationBook book, Func<string, IAccount> account)
    {
        foreach (ShipOrderRecord order in state.ShipOrders.Values.OrderBy(o => o.Id, StringComparer.Ordinal).ToList())
        {
            if (book.Find(order.Yard) is not StationBook.Station yard || !ResourceLoader.Exists(order.Model) || Xpace.World.ResourceCache.Load<ShipModel>(order.Model) is not ShipModel model || model.Recipe == null)
                continue;
            if (order.Ready == 0)
                Start(order, yard, model, state, book, account);
            else if (state.Clock >= order.Ready && (model.Builder ? null : FreeFor(order.Id, yard, model, state, book).FirstOrDefault()) is var pad && (pad != null || model.Builder))
            {
                var ship = new CargoShipRecord
                {
                    Id = order.Id, Model = order.Model, Owner = order.Owner, Home = order.Home, At = yard.Id, NextLook = state.Clock,
                    State = order.Home == yard.Id ? CargoShipRecord.Waiting : CargoShipRecord.Returning, Fittings = order.Fittings,
                    Pilot = state.People.GetValueOrDefault(order.Owner)?.Name ?? "",
                };
                if (order.Private)
                {
                    ship.Orders = CargoShipRecord.Hold;
                    ship.State = CargoShipRecord.Waiting;
                    Notices.Tell(state, ship.Owner, $"Your {model.Name} {CallsignOf(ship.Id)} is ready at {{0}}. It needs a pilot.", yard.Id);
                }
                state.CargoShips[ship.Id] = ship;
                if (model.Builder)
                    Moor(ship, yard, state);
                else
                    Take(ship, yard, pad, state);
                state.ShipOrders.Remove(order.Id);
            }
        }
    }

    /// <summary>What a yard asks for its work: the model's fee, and part of what keeping the yard going has cost since it last sold one. Ships sell slowly, so each has to pay for the wait, up to what anyone would pay.</summary>
    public static long YardFee(ShipModel model, StationBook.Station yard, UniverseState state)
    {
        Personality nature = OrganisationCatalog.Find(OwnerOf(state, yard))?.Personality ?? new Personality();
        double waited = Math.Max(0, state.Clock - state.Station(yard.Id).LastSold) / 3600;
        return (long)Math.Min(model.BuildFee * nature.YardMostFee, model.BuildFee + yard.Upkeep * waited * nature.YardRecovers);
    }

    /// <summary>About what a yard would ask for a ship as it comes from the factory, at today's prices (what it can't get now at its base price).</summary>
    public static long PriceOf(ShipModel model, StationBook.Station yard, UniverseState state, StationBook book, Func<string, IAccount> account) =>
        PriceOf(model, model.Hull.Fitting.Values.OfType<Xpace.Space.Outfit>(), null, yard, state, book, account);

    // The same for an order, with what the yard has put aside for it already at what it cost
    private static long PriceOf(ShipModel model, IEnumerable<Xpace.Space.Outfit> fitted, ShipOrderRecord order, StationBook.Station yard, UniverseState state, StationBook book, Func<string, IAccount> account)
    {
        StationRecord record = state.Station(yard.Id);
        double cost = order?.Cost ?? 0;
        foreach ((string good, double tonnes) in model.Materials)
            cost += Math.Max(0, tonnes - (order?.Laid.GetValueOrDefault(good) ?? 0)) *
                (yard.Goods.FirstOrDefault(g => g.Good.Id == good) is MarketGood line ? Market.Price(line, record.Stock.GetValueOrDefault(good)) : GoodsCatalog.Find(good)?.BasePrice ?? 0);
        foreach (IGrouping<string, Xpace.Space.Outfit> part in model.Parts.Concat(fitted).GroupBy(p => p.Id))
            cost += Math.Max(0, part.Count() - (order?.Got.GetValueOrDefault(part.Key) ?? 0)) *
                (Makers(part.Key, yard, state, book, account).Select(m => (long?)m.Price).FirstOrDefault() ?? part.First().Price);
        return (long)Math.Ceiling(cost * (1 + (account(OwnerOf(state, yard))?.Margin ?? 0))) + YardFee(model, yard, state);
    }

    // Who has one of that part to sell now, the cheapest first
    private static IEnumerable<(StationBook.Station Station, OutfitLine Line, long Price)> Makers(string part, StationBook.Station yard, UniverseState state, StationBook book, Func<string, IAccount> account) =>
        book.Stations.Where(s => book.Way(s.Sector, yard.Sector) != null)
            .SelectMany(s => (s.Outfits ?? Array.Empty<OutfitLine>()).Where(o => o?.Id == part).Select(o => (Station: s, Line: o, Price: Market.OutfitPrice(Bring(state, s, account), o))))
            .Where(m => m.Price >= 0).OrderBy(m => m.Price).ThenBy(m => m.Station.Id, StringComparer.Ordinal);

    /// <summary>
    /// The yard gets together what an order takes, as it comes: materials out of its own stock, and every part from
    /// whoever sells it cheapest, brought over in the time a ship takes from there. It buys nothing for a buyer who
    /// couldn't pay for the ship. With all of it in, the buyer pays (<see cref="YardFee"/> and the yard's margin on top
    /// of what it cost) and the work starts.
    /// </summary>
    private static void Start(ShipOrderRecord order, StationBook.Station yard, ShipModel model, UniverseState state, StationBook book, Func<string, IAccount> account)
    {
        IAccount buyer = account(order.Owner), builder = account(OwnerOf(state, yard));
        bool own = ReferenceEquals(buyer, builder);
        List<Xpace.Space.Outfit> fitted = order.Fittings.Values.Select(p => ResourceLoader.Exists(p) ? Xpace.World.ResourceCache.Load<Xpace.Space.Outfit>(p) : null).Where(p => p != null).ToList();
        long price = PriceOf(model, fitted, order, yard, state, book, account);
        if (buyer == null || !own && buyer.Credits < price)
        {
            order.Lacks = "";
            return;
        }
        StationRecord record = state.Station(yard.Id);
        order.Lacks = "";
        foreach ((string good, double tonnes) in model.Materials)
        {
            double missing = tonnes - order.Laid.GetValueOrDefault(good);
            if (missing <= 1e-6 || yard.Goods.FirstOrDefault(g => g.Good.Id == good) is not MarketGood line)
                continue;
            double take = Math.Min(missing, record.Stock.GetValueOrDefault(good));
            if (take > 0)
            {
                order.Cost += take * Market.Price(line, record.Stock[good]);
                record.Stock[good] -= take;
                order.Laid[good] = order.Laid.GetValueOrDefault(good) + take;
            }
            if (missing - take > 1e-6)
                order.Lacks = line.Good.Name.ToLowerInvariant();
        }
        foreach (IGrouping<string, Xpace.Space.Outfit> part in model.Parts.Concat(fitted).GroupBy(p => p.Id))
            while (order.Got.GetValueOrDefault(part.Key) < part.Count())
            {
                // One it has over from an order called off, or the cheapest there is
                if (record.Stock.GetValueOrDefault(part.Key) >= 1 && !(yard.Outfits?.Any(o => o?.Id == part.Key) ?? false))
                {
                    record.Stock[part.Key] -= 1;
                    order.Cost += part.First().Price;
                }
                else
                {
                    var found = Makers(part.Key, yard, state, book, account).FirstOrDefault();
                    if (found.Station == null || builder != null && builder.Credits < found.Price)
                    {
                        order.Lacks = $"a {part.First().Model}";
                        break;
                    }
                    if (builder != null)
                        builder.Credits -= found.Price;
                    if (account(OwnerOf(state, found.Station)) is IAccount maker)
                        maker.Credits += found.Price;
                    state.Station(found.Station.Id).Stock[found.Line.Id] -= 1;
                    order.Cost += found.Price;
                    if (found.Station != yard)
                        order.PartsDue = Math.Max(order.PartsDue, state.Clock + book.Seconds(found.Station, yard, model, 0));
                }
                order.Got[part.Key] = order.Got.GetValueOrDefault(part.Key) + 1;
            }
        if (order.Lacks != "")
            return;
        if (state.Clock < order.PartsDue)
        {
            order.Lacks = "parts on their way";
            return;
        }
        price = PriceOf(model, fitted, order, yard, state, book, account);
        if (!own && buyer.Credits < price)
            return;
        if (!own)
        {
            buyer.Credits -= price;
            if (builder != null)
                builder.Credits += price;
        }
        state.Station(yard.Id).LastSold = state.Clock;
        order.Ready = state.Clock + model.BuildHours * 3600;
        Notices.Changed(order.Owner);
    }

    /// <summary>An order is called off before the work starts: what the yard put aside for it stays with the yard, for the next.</summary>
    public static void CallOff(UniverseState state, ShipOrderRecord order)
    {
        state.ShipOrders.Remove(order.Id);
        if (order.Ready > 0)
            return;
        StationRecord yard = state.Station(order.Yard);
        foreach ((string good, double tonnes) in order.Laid)
            yard.Stock[good] = yard.Stock.GetValueOrDefault(good) + tonnes;
        foreach ((string part, int pieces) in order.Got)
            yard.Stock[part] = yard.Stock.GetValueOrDefault(part) + pieces;
    }

    // How it calls itself on the radio
    private static string Sign(CargoShipRecord ship) => ship.Pilot != "" ? ship.Pilot : $"{ModelOf(ship)?.Name} {CallsignOf(ship.Id)}";

    /// <summary>A ship's callsign: short, its own, and the same on every machine.</summary>
    public static string CallsignOf(string id)
    {
        uint hash = 2166136261;                 // FNV-1a: string.GetHashCode differs between runs
        foreach (char c in id)
            hash = (hash ^ c) * 16777619;
        return $"FR-{hash % 65536:X4}";
    }

    /// <summary>The owner of a station now.</summary>
    public static string OwnerOf(UniverseState state, StationBook.Station station)
    {
        StationRecord record = state.Station(station.Id);
        if (string.IsNullOrEmpty(record.Owner))
            record.Owner = station.Owner;
        return record.Owner;
    }

    /// <summary>Brings everything up to the universe's clock.</summary>
    public static void Tick(UniverseState state, StationBook book, Func<string, IAccount> account)
    {
        foreach (bool _ in Work(state, book, account))
        {
        }
    }

    /// <summary>The same a piece at a time, as it is asked for: the game does a little of it each step, so nobody sees it happen.</summary>
    public static IEnumerable<bool> Work(UniverseState state, StationBook book, Func<string, IAccount> account)
    {
        foreach (StationBook.Station station in book.Stations.ToList())
        {
            Bring(state, station, account);
            yield return true;
        }
        Construction.Work(state, book, account);
        Growth.Work(state, book, account);
        yield return true;
        Staff.Muster(state, Population, book);
        Staff.Pay(state, Population?.Crew, account);
        yield return true;
        foreach (string id in state.CargoShips.Keys.OrderBy(s => s, StringComparer.Ordinal).ToList())
            if (state.CargoShips.TryGetValue(id, out CargoShipRecord ship))
            {
                Work(ship, state, book, account);
                yield return true;
            }
        Order(state, book, account);
        yield return true;
        Build(state, book, account);
        yield return true;
        Solvency.Work(state, book, account);
        yield return true;
        FleetNet.Work(state, book, account);
    }

    // What its owner, a pilot, told its crew to do (CargoShipRecord.Orders); false: nothing for now
    private static bool Ordered(CargoShipRecord ship, ShipModel model, UniverseState state, StationBook book, Func<string, IAccount> account)
    {
        StationBook.Station to = book.Find(ship.OrderStation);
        switch (ship.Orders)
        {
            case CargoShipRecord.GoTo when to != null && ship.At != to.Id:
                return book.Find(ship.At) is StationBook.Station from && account(ship.Owner)?.Credits >= Tolls(book, from, to) && Hop(ship, model, to, state, book, account);
            case CargoShipRecord.Supply when to != null && OwnerOf(state, to) == ship.Owner:
                ship.Home = to.Id;                      // the owner's own station: as its fleet does
                return Plan(ship, model, state, book, account);
            case CargoShipRecord.Supply when to != null:
                return People.Wander(ship, model, account(ship.Owner), state, book, account, to.Id);
            case CargoShipRecord.Trade:
                return People.Wander(ship, model, account(ship.Owner), state, book, account);
            default:
                return false;
        }
    }

    public static StationRecord Bring(UniverseState state, StationBook.Station station, Func<string, IAccount> account)
    {
        StationRecord record = state.Station(station.Id);
        Market.Advance(record, station.Goods, state.Clock, station.Outfits, station.Factories, account(OwnerOf(state, station)), station.Upkeep);
        return record;
    }

    private static void Work(CargoShipRecord ship, UniverseState state, StationBook book, Func<string, IAccount> account)
    {
        if (!ResourceLoader.Exists(ship.Model) || Xpace.World.ResourceCache.Load<ShipModel>(ship.Model) is not ShipModel model || model.Hull == null || model.Generator == null)
            return;
        Crews.Man(ship, state, Population, account);
        account = ShipPurse.For(ship, account);
        if (model.Builder && ship.Phase is CargoShipRecord.Parked or CargoShipRecord.Moored)
        {
            if (state.Clock >= ship.NextLook && !Crews.Idle(ship, Population))
                Build(ship, model, state, book, account);
            return;
        }
        switch (ship.Phase)
        {
            case CargoShipRecord.Parked:
                if (state.Clock < ship.NextLook || Crews.Idle(ship, Population))
                    return;
                // On a pad it slipped onto, it goes only while the door is open for someone else
                if (ship.Stowed && book.Find(ship.At) is StationBook.Station hidden && !DoorOpen(state, hidden, ship.Dock))
                {
                    ship.NextLook = state.Clock + DoorLookSeconds;
                    return;
                }
                if (model.Scout)
                {
                    if (!Scout(ship, model, state, book, account))
                        NothingToDo(ship, model, state, book, account);
                    return;
                }
                if (model.Escort)
                {
                    // Left with nobody to guard, it goes home
                    if (ship.Ward == "" && ship.At != ship.Home)
                        Depart(ship, model, book.Find(ship.Home), state, book, account);
                    return;
                }
                if (ship.State == CargoShipRecord.Returning)
                    Depart(ship, model, book.Find(ship.Home), state, book, account);
                else if (ship.Orders != "")
                {
                    if (!Ordered(ship, model, state, book, account))
                        ship.NextLook = state.Clock + model.WaitSeconds * ship.Hands("wait_seconds");
                }
                else if (state.People.TryGetValue(ship.Owner, out PersonRecord person) && People.Lives(person, ship, state))
                {
                    if (!People.Plan(ship, model, person, Population, state, book, account))
                        NothingToDo(ship, model, state, book, account);
                }
                else if (book.Find(ship.Home) is StationBook.Station home && OwnerOf(state, home) != ship.Owner)
                {
                    if (!People.Wander(ship, model, account(ship.Owner), state, book, account))
                        NothingToDo(ship, model, state, book, account);
                }
                else if (!Plan(ship, model, state, book, account))
                    NothingToDo(ship, model, state, book, account);
                return;
            case CargoShipRecord.Moored:
                if (state.Clock >= ship.NextLook)
                    LieOutside(ship, model, state, book, account);
                return;
            case CargoShipRecord.Boarding:
                Escapes.Launch(ship, state, book, account);
                return;
            case CargoShipRecord.Flying:
                Interdiction.Work(ship, model, state, book);
                if (state.Clock >= ship.Arrives && ship.Berth > 0 && !model.Builder)
                {
                    ship.At = ship.Going;               // out of the way, beside the station it was on
                    ship.Phase = CargoShipRecord.Moored;
                    ship.NextLook = state.Clock + model.WaitSeconds;
                }
                else if (state.Clock >= ship.Arrives)
                {
                    ship.Phase = CargoShipRecord.Holding;
                    ship.NextLook = state.Clock;
                }
                return;
            case CargoShipRecord.Holding:
                if (state.Clock < ship.NextLook)
                    return;
                if (model.Builder)
                    Arrive(ship, model, state, book, account);      // no pad takes it: it stays where it is
                else if (ship.SlipDock > 0)
                    SlipIn(ship, model, state, book, account);
                else
                    Ask(ship, model, state, book, account);
                return;
            case CargoShipRecord.Landing:
                if (state.Clock >= ship.Arrives)
                    Arrive(ship, model, state, book, account);
                return;
        }
    }

    // It looks again in a while, and lies outside meanwhile if its pad is the last one
    private static void NothingToDo(CargoShipRecord ship, ShipModel model, UniverseState state, StationBook book, Func<string, IAccount> account)
    {
        ship.NextLook = state.Clock + model.WaitSeconds * ship.Hands("wait_seconds");
        if (ship.Phase != CargoShipRecord.Parked || !state.CargoShips.ContainsKey(ship.Id))
            return;                                     // it is outside already, or its owner gave up and sold it
        ship.Unoccupied = true;
        if (book.Find(ship.At) is StationBook.Station here)
            MakeRoom(here, p => book.Fits(p, model), state, book, account);
    }

    /// <summary>
    /// A station keeps a pad free if it can: with none left of those that would do, and none being left, the ship
    /// that has been on such a pad longest with nothing to do goes out and lies beside the station until it has, or until
    /// there are pads to spare. A pilot's own ships stay where their owner left them, and those hidden on a pad stay hidden.
    /// </summary>
    public static void MakeRoom(StationBook.Station station, Func<StationBook.Pad, bool> does, UniverseState state, StationBook book, Func<string, IAccount> account)
    {
        Xpace.Space.StationRadio radio = Xpace.Space.StationRadio.Called(station.Id);
        Dictionary<string, string> taken = state.Station(station.Id).CargoPads;
        List<StationBook.Pad> pads = station.Pads.Where(does).ToList();
        if (pads.Any(p => !taken.ContainsKey(Key(p.Dock, p.Number)) && radio?.PilotOn(p.Dock, p.Number) != true && radio?.Occupied(p.Dock, p.Number) != true))
            return;
        CargoShipRecord idle = pads.Select(p => state.CargoShips.GetValueOrDefault(taken.GetValueOrDefault(Key(p.Dock, p.Number), "")))
            .Where(s => s is { Phase: CargoShipRecord.Parked, Unoccupied: true, Stowed: false } && !s.Owner.StartsWith(PilotRecord.OwnerPrefix, StringComparison.Ordinal))
            .OrderBy(s => s.Arrives).ThenBy(s => s.Id, StringComparer.Ordinal).FirstOrDefault();
        if (idle != null && ModelOf(idle) is ShipModel leaving && StationBook.PadOf(station, idle.Dock, idle.Pad) is StationBook.Pad pad)
            Depart(idle, leaving, station, state, book, account, berth: FreeBerth(idle, station, state, pad.Door));
    }

    // Beside its station, off its pad: a station's own ship is told by radio when there is something to fetch and goes from
    // there; whoever deals at the market has to be inside, and goes back in while that leaves a pad free
    private static void LieOutside(CargoShipRecord ship, ShipModel model, UniverseState state, StationBook book, Func<string, IAccount> account)
    {
        if (book.Find(ship.At) is not StationBook.Station here)
            return;
        bool fleet = !state.People.ContainsKey(ship.Owner) && ship.Orders == "" && book.Find(ship.Home) is StationBook.Station home && OwnerOf(state, home) == ship.Owner;
        if (fleet && (model.Scout ? Scout(ship, model, state, book, account) : Plan(ship, model, state, book, account)))
            return;
        if (FreeFor(ship.Id, here, model, state, book).Count < 2)
        {
            ship.NextLook = state.Clock + model.WaitSeconds;
            return;
        }
        ship.Going = here.Id;
        ship.Berth = 0;
        ship.Phase = CargoShipRecord.Holding;
        ship.NextLook = state.Clock;
    }

    // A construction ship: to the station it is hired for, and home once it is done there
    private static void Build(CargoShipRecord ship, ShipModel model, UniverseState state, StationBook book, Func<string, IAccount> account)
    {
        string site = state.Sites.GetValueOrDefault(ship.Site)?.Station;
        if (site == null)
            ship.Site = "";
        if (book.Find(site ?? ship.Home) is StationBook.Station to && to.Id != ship.At)
        {
            ship.State = site != null ? CargoShipRecord.Building : CargoShipRecord.Returning;
            ship.Berth = FreeBerth(ship, to, state);
            Depart(ship, model, to, state, book, account);
        }
        else
        {
            ship.State = site != null ? CargoShipRecord.Building : CargoShipRecord.Waiting;
            ship.NextLook = state.Clock + (site != null ? QueueLookSeconds : model.WaitSeconds);
        }
    }

    // Beside a station, where no other ship too big for its pads lies or is going to
    private static void Moor(CargoShipRecord ship, StationBook.Station station, UniverseState state)
    {
        ship.Berth = FreeBerth(ship, station, state);
        ship.ContactPoint = StationBook.BerthOf(station, ship.Berth);
        ship.Phase = CargoShipRecord.Moored;
    }

    // The first free one; for a ship coming out of a hangar, the one nearest its door of the first ring with any
    private static int FreeBerth(CargoShipRecord ship, StationBook.Station station, UniverseState state, Vector3? door = null)
    {
        HashSet<int> taken = state.CargoShips.Values.Where(s => s != ship && s.Berth > 0 && (s.Phase == CargoShipRecord.Moored ? s.At : s.Going) == station.Id).Select(s => s.Berth).ToHashSet();
        IEnumerable<int> free = Enumerable.Range(1, taken.Count + StationBook.BerthsInRing).Where(n => !taken.Contains(n));
        return door is Vector3 from ? free.OrderBy(n => (n - 1) / StationBook.BerthsInRing).ThenBy(n => StationBook.BerthOf(station, n).DistanceTo(from)).First() : free.First();
    }

    /// <summary>Whether a pad is free: no cargo ship has it, no pilot was cleared to it, and nobody sits on it (a ship that slipped in).</summary>
    private static bool Free(StationBook.Station station, StationBook.Pad pad, UniverseState state)
    {
        Xpace.Space.StationRadio radio = Xpace.Space.StationRadio.Called(station.Id);
        return !Taken(state, station.Id, pad.Dock, pad.Number) && radio?.PilotOn(pad.Dock, pad.Number) != true && radio?.Occupied(pad.Dock, pad.Number) != true;
    }

    // The free pads it may have: those that fit it, less those for the ships ahead of it in line
    private static List<StationBook.Pad> FreeFor(string who, StationBook.Station station, ShipModel model, UniverseState state, StationBook book)
    {
        List<(int Dock, int Pad)> spared = state.Station(station.Id).Queue.Spared(station.Pads.Where(p => Free(station, p, state)).Select(p => (p.Dock, p.Number)), who);
        return station.Pads.Where(p => book.Fits(p, model) && spared.Contains((p.Dock, p.Number))).ToList();
    }

    /// <summary>A cargo ship has that pad, or has only just left it.</summary>
    public static bool Taken(UniverseState state, string station, int dock, int pad)
    {
        StationRecord record = state.Station(station);
        string key = Key(dock, pad);
        return record.CargoPads.ContainsKey(key) || record.PadsResting.GetValueOrDefault(key) > state.Clock;
    }

    public static string Key(int dock, int pad) => $"{dock}:{pad}";

    /// <summary>How often a ship in line for a pad looks whether its turn has come, seconds.</summary>
    public const double QueueLookSeconds = 5;

    // The station gives it the free pad nearest to it that fits; none for it, it holds there, in line. Turned away by
    // an owner with a price on its head, it goes on to the nearest station that will have it
    private static void Ask(CargoShipRecord ship, ShipModel model, UniverseState state, StationBook book, Func<string, IAccount> account)
    {
        if (book.Find(ship.Going) is not StationBook.Station station)
            return;
        Vector3 at = ship.ContactPoint;
        ship.SlipOut = false;                           // here it asks, its radio on
        ship.Sending = Disguise(ship, station, state, account);
        PadQueue queue = state.Station(station.Id).Queue;
        if (ship.Sending == "" && !Welcomes(station, ship.Owner, state, account))
        {
            queue.Leave(ship.Id);
            StationBook.Station other = book.Stations.Where(s => s != station && s.Pads.Any(p => book.Fits(p, model)) && book.Way(station.Sector, s.Sector) != null && Welcomes(s, ship.Owner, state, account))
                .OrderBy(s => book.Way(station.Sector, s.Sector).Count).ThenBy(s => s.At.DistanceTo(at)).ThenBy(s => s.Id, StringComparer.Ordinal).FirstOrDefault();
            if (other == null)
            {
                ship.NextLook = state.Clock + model.AskEverySeconds;
                return;
            }
            ship.Home = other.Id;
            ship.State = CargoShipRecord.Returning;
            SetOff(ship, model, station.Sector, at, other, true, state, book, account);
            return;
        }
        StationBook.Pad pad = FreeFor(ship.Id, station, model, state, book).OrderBy(p => p.Door.DistanceTo(at)).ThenBy(p => p.Pose.Origin.DistanceTo(at)).FirstOrDefault();
        Xpace.Space.StationRadio radio = Xpace.Space.StationRadio.Called(station.Id);
        if (pad == null)
        {
            if (!ship.AskedHold)
                radio?.Traffic(Sign(ship), radio.TrafficAskText, radio.TrafficAskSpeech, radio.TrafficHoldText, radio.TrafficHoldSpeech);
            ship.AskedHold = true;
            queue.Join(ship.Id, spot => StationBook.PadOf(station, spot.Dock, spot.Pad) is StationBook.Pad p && book.Fits(p, model),
                () => state.CargoShips.GetValueOrDefault(ship.Id) == ship && ship.Phase == CargoShipRecord.Holding && ship.Going == station.Id && ship.SlipDock == 0);
            ship.NextLook = state.Clock + QueueLookSeconds;
            MakeRoom(station, p => book.Fits(p, model), state, book, account);
            return;
        }
        queue.Leave(ship.Id);
        radio?.Traffic(Sign(ship), ship.AskedHold ? null : radio.TrafficAskText, radio.TrafficAskSpeech, radio.TrafficClearedText, radio.TrafficClearedSpeech, pad.Dock, pad.Number);
        ship.AskedHold = false;
        Take(ship, station, pad, state);
        if (Registries.Usable(state, ship.Sending) is ForgedRecord sent)
            sent.Uses--;                                // cleared as that ship
        MakeRoom(station, p => book.Fits(p, model), state, book, account);
        ship.Phase = CargoShipRecord.Landing;
        ship.Left = state.Clock;
        ship.Arrives = state.Clock + book.Landing(station, pad, at, model, ship.Tonnes).Sum(l => l.Seconds);
    }

    /// <summary>How often a ship waiting for a door it doesn't ask for looks again, seconds.</summary>
    public const double DoorLookSeconds = 2;

    /// <summary>
    /// The door of that dock is open now: as the station shows it where its sector is loaded (for whoever it opened,
    /// a pilot or a ship of the records); elsewhere, while a ship of the records is cleared through it, going in or out.
    /// </summary>
    public static bool DoorOpen(UniverseState state, StationBook.Station station, int dock)
    {
        if (Xpace.Space.StationRadio.Called(station.Id) is Xpace.Space.StationRadio radio)
            return radio.Docks.FirstOrDefault(d => d.Number == dock) is Xpace.Space.HangarDock door && door.IsOpen;
        return state.CargoShips.Values.Any(s => !s.Unseen &&
            (s.Phase == CargoShipRecord.Landing && s.Going == station.Id && s.Dock == dock ||
             s.Phase == CargoShipRecord.Flying && s.From == station.Id && s.LeftDock == dock && state.Clock - s.Left < (ModelOf(s)?.DoorSeconds ?? 0) + DoorPassSeconds));
    }

    // How long the door stays open after a ship cleared out of it is through the wait for it
    private const double DoorPassSeconds = 30;

    /// <summary>
    /// It sets off for a station to slip into one of its hangars unseen, its radio off, if there is a way in that its
    /// watches don't see (<see cref="StationBook.Slip"/>) to a dock with a pad that would take it: false, none.
    /// </summary>
    public static bool Slip(CargoShipRecord ship, ShipModel model, StationBook.Station to, UniverseState state, StationBook book, Func<string, IAccount> account)
    {
        if (book.Find(ship.At) is not StationBook.Station from || book.Way(from.Sector, to.Sector) is not List<StationBook.Gate> gates)
            return false;
        Vector3 outside = gates.Count > 0 ? book.Gates.FirstOrDefault(g => g.Sector == to.Sector && g.Name == gates[^1].Exit)?.At ?? to.At : from.At;
        // A hangar with a pad free now, if any is
        int dock = to.Pads.Where(p => book.Fits(p, model)).OrderBy(p => Free(to, p, state) ? 0 : 1).Select(p => p.Dock).Distinct()
            .FirstOrDefault(d => StationBook.Slip(to, to.Pads.First(p => p.Dock == d), outside) != null);
        if (dock == 0)
            return false;
        ship.SlipDock = dock;
        return Hop(ship, model, to, state, book, account);
    }

    // Beside the mouth of its dock, its radio off: in while the door is open for someone else, onto a pad nobody has
    private static void SlipIn(CargoShipRecord ship, ShipModel model, UniverseState state, StationBook book, Func<string, IAccount> account)
    {
        if (book.Find(ship.Going) is not StationBook.Station station)
            return;
        // The way it came near, as the watches would have seen it: seen, it turns away (where the station is loaded, its
        // watches looked for themselves on the way)
        if (!ship.AskedHold)
        {
            ship.AskedHold = true;
            if (book.Way(ship, model, out _) is List<StationBook.Leg> way &&
                !StationBook.Unseen(station, way.Where(l => l.Sector == station.Sector).TakeLast(2).Select(l => (l.From, l.To)).ToArray()))
            {
                Spotted(ship, model, station.Sector, ship.ContactPoint, state, book, account);
                return;
            }
        }
        StationBook.Pad pad = station.Pads.Where(p => p.Dock == ship.SlipDock && book.Fits(p, model) && Free(station, p, state))
            .OrderBy(p => p.Pose.Origin.DistanceTo(p.Mouth)).FirstOrDefault();
        if (pad == null || !DoorOpen(state, station, ship.SlipDock))
        {
            Personality crew = (account(ship.Owner) as PersonRecord)?.Personality;
            if (state.Clock - ship.Arrives > (crew?.LurkHours ?? 1) * 3600)
                GoElsewhere(ship, model, station, ship.ContactPoint, state, book, account);
            else
                ship.NextLook = state.Clock + DoorLookSeconds;
            return;
        }
        Take(ship, station, pad, state);
        ship.AskedHold = false;
        ship.Phase = CargoShipRecord.Landing;
        ship.Left = state.Clock;
        ship.Arrives = state.Clock + book.SlipLanding(station, pad, ship.ContactPoint, model, ship.Tonnes).Sum(l => l.Seconds);
    }

    /// <summary>A hangar's watch saw it slipping in: it turns away, and its crew keeps away from there a while.</summary>
    public static void Spotted(CargoShipRecord ship, ShipModel model, string sector, Vector3 at, UniverseState state, StationBook book, Func<string, IAccount> account)
    {
        if (book.Find(ship.Going) is not StationBook.Station station || ship.SlipDock == 0)
            return;
        if (account(ship.Owner) is PersonRecord person)
            person.Spotted[station.Id] = state.Clock;
        GoElsewhere(ship, model, station, at, state, book, account, sector);
    }

    // It gives the slip up: to the nearest station that would let it in, as anyone, from where it is
    private static void GoElsewhere(CargoShipRecord ship, ShipModel model, StationBook.Station station, Vector3 at, UniverseState state, StationBook book, Func<string, IAccount> account, string sector = null)
    {
        GiveUpPad(state, ship);
        ship.SlipDock = 0;
        ship.AskedHold = false;
        StationBook.Station other = book.Stations.Where(s => s != station && s.Pads.Any(p => book.Fits(p, model)) && book.Way(station.Sector, s.Sector) != null && Admits(s, ship.Owner, state, account))
            .OrderBy(s => book.Way(station.Sector, s.Sector).Count).ThenBy(s => s.At.DistanceTo(at)).ThenBy(s => s.Id, StringComparer.Ordinal).FirstOrDefault();
        if (other == null)
        {
            ship.NextLook = state.Clock + model.AskEverySeconds;
            return;
        }
        ship.Home = other.Id;
        ship.State = CargoShipRecord.Returning;
        SetOff(ship, model, sector ?? station.Sector, at, other, true, state, book, account);
    }

    // A pad it was taking as it went in, given up
    private static void GiveUpPad(UniverseState state, CargoShipRecord ship)
    {
        if (ship.Phase == CargoShipRecord.Landing && ship.Dock != 0)
            state.Station(ship.Going).CargoPads.Remove(Key(ship.Dock, ship.Pad));
        ship.Dock = ship.Pad = 0;
    }

    /// <summary>
    /// A crew worked the registry's terminal of the station it is on, and the intrusion watch traced them: the station
    /// acts as on a pilot's ship (<see cref="Xpace.Space.StationRegistry.Caught"/>) where it is shown; out of sight, the
    /// same on the records: a false callsign is found out (no good any more, the bounty for it on the person), one that
    /// says who it is gets the bounty for theft, and one that doesn't is nobody anyone can name.
    /// </summary>
    public static void Traced(CargoShipRecord ship, StationBook.Station here, UniverseState state, Func<string, IAccount> account)
    {
        if (Xpace.Space.StationRadio.Called(here.Id)?.Registry is Xpace.Space.StationRegistry registry && Xpace.Space.CargoView.Current?.Shown.GetValueOrDefault(ship.Id) is Xpace.Ship.ShipBody shown && GodotObject.IsInstanceValid(shown))
        {
            registry.Caught(shown, null);
            return;
        }
        IAccount owner = account(OwnerOf(state, here));
        if (state.Forged.GetValueOrDefault(ship.Sending ?? "") is ForgedRecord forged)
        {
            if (!forged.Burned)
                Reactions.Unpaid(owner, ship.Owner, here.ForgeryBounty);
            forged.Burned = true;
        }
        else if (!ship.Unseen)
            Reactions.Unpaid(owner, ship.Owner, here.RegistryBounty);
    }

    private static void Take(CargoShipRecord ship, StationBook.Station station, StationBook.Pad pad, UniverseState state)
    {
        state.Station(station.Id).CargoPads[Key(pad.Dock, pad.Number)] = ship.Id;
        ship.Dock = pad.Dock;
        ship.Pad = pad.Number;
    }

    // Down on its pad: what it came for is done there, then it stays for as long as its crew takes
    private static void Arrive(CargoShipRecord ship, ShipModel model, UniverseState state, StationBook book, Func<string, IAccount> account)
    {
        Passed(ship, model, state, book, account);
        ship.At = ship.Going;
        ship.Unoccupied = false;
        Notices.Changed(ship.Owner);
        if (model.Pod && book.Find(ship.At) is StationBook.Station safe)
        {
            Registries.Log(state.Station(ship.At), CallsignOf(ship.Id), state.Clock, ship.Dock, ship.Pad);
            Escapes.Land(ship, model, safe, state, book, account);
            return;
        }
        ship.PaceModel = "";
        ship.Phase = model.Builder ? CargoShipRecord.Moored : CargoShipRecord.Parked;
        ship.SlipOut = false;
        if (ship.SlipDock > 0)
        {
            ship.SlipDock = 0;
            ship.Stowed = true;                         // nobody cleared it: nobody logs it
        }
        else
            Registries.Log(state.Station(ship.At), string.IsNullOrEmpty(ship.Sending) ? CallsignOf(ship.Id) : ship.Sending, state.Clock, ship.Dock, ship.Pad);
        if (book.Find(ship.At) is StationBook.Station stores)
        {
            Restock(ship, model, stores, state, account);
            if (ship.Hull < 1 && account(ship.Owner) is IAccount money &&
                Market.Repair(Bring(state, stores, account), stores.Goods, model.Hull, 1 - ship.Hull, money, account(OwnerOf(state, stores)), (long)(money.Credits * model.FuelMoneyShare)) >= 0)
                ship.Hull = 1;
        }
        ship.NextLook = state.Clock + model.HandlingSeconds * ship.Hands("handling_seconds");
        Crews.Learn(ship, state, Crews.Flown, Math.Max(0, state.Clock - ship.Left) / 3600);
        Crews.Learn(ship, state, Crews.Tuned, ship.TunedSeconds / 60);
        ship.TunedSeconds = 0;
        Crews.Learn(ship, state, Crews.Landed);
        if (model.Builder)
        {
            ship.NextLook = state.Clock;
            return;
        }
        if (ship.State == CargoShipRecord.Fetching)
        {
            Load(ship, model, state, book, account);
            ship.State = CargoShipRecord.Returning;
        }
        else
        {
            Unload(ship, state, book, account);
            ship.State = CargoShipRecord.Waiting;
            Release(state, ship.Id);
        }
        if (book.Find(ship.At) is StationBook.Station here)
        {
            Tell(ship, here.Id, MarketNews.Report(here, Bring(state, here, account), state.Clock), state, account);
            Deliver(ship, here, state, account);
            if (state.People.ContainsKey(ship.Owner))
                People.Seen(state, ship.Owner, here.Sector, here.At);
        }
    }

    // What it used up it buys again where it can, by the same rules as a pilot, with what its owner can spare
    private static void Restock(CargoShipRecord ship, ShipModel model, StationBook.Station station, UniverseState state, Func<string, IAccount> account)
    {
        if (ship.Spent.Count == 0 || account(ship.Owner) is not IAccount money)
            return;
        StationRecord record = Bring(state, station, account);
        long budget = (long)(money.Credits * model.FuelMoneyShare);
        foreach (string id in ship.Spent.Keys.ToList())
            if (station.Outfits?.FirstOrDefault(o => o?.Id == id) is OutfitLine line)
                while (ship.Spent.GetValueOrDefault(id) > 0 && Market.OutfitPrice(record, line) is long price && price >= 0 && price <= budget)
                {
                    budget -= price;
                    money.Credits -= price;
                    if (account(OwnerOf(state, station)) is IAccount seller)
                        seller.Credits += price;
                    record.Stock[id] -= 1;
                    if (--ship.Spent[id] == 0)
                        ship.Spent.Remove(id);
                }
    }

    // The crew tells its owner what the beacons it flew past had to say
    private static void Passed(CargoShipRecord ship, ShipModel model, UniverseState state, StationBook book, Func<string, IAccount> account)
    {
        if (book.Way(ship, model, out _) is not List<StationBook.Leg> way)
            return;
        foreach (StationBook.Beacon beacon in book.BeaconsOn(way))
            foreach ((string station, StationNews news) in MarketNews.Heard(beacon, state, book, account))
                Tell(ship, station, news, state, account);
    }

    // The crew keeps what it saw for its owner; a person flying their own ship knows it at once
    private static void Tell(CargoShipRecord ship, string station, StationNews news, UniverseState state, Func<string, IAccount> account)
    {
        if (state.People.ContainsKey(ship.Owner))
            MarketNews.Learn(account(ship.Owner), station, news);
        else if (!ship.News.TryGetValue(station, out StationNews old) || old.AsOf <= news.AsOf)
            ship.News[station] = news;
    }

    // Landed at one of its owner's stations, the crew tells the owner all it saw on the way
    private static void Deliver(CargoShipRecord ship, StationBook.Station here, UniverseState state, Func<string, IAccount> account)
    {
        if (ship.News.Count == 0 || OwnerOf(state, here) != ship.Owner || account(ship.Owner) is not IAccount owner || owner is ShipPurse)
            return;                                     // the crew of a pilot's own ship goes by what it knows itself
        foreach ((string station, StationNews news) in ship.News)
            MarketNews.Learn(owner, station, news);
        ship.News.Clear();
    }

    // How much of a good the home wants to keep: what it uses up, and what the ships ordered from it are waiting for
    private static double Wanted(MarketGood line, StationBook.Station home, ShipModel model, UniverseState state)
    {
        string good = line.Good.Id;
        double wanted = Market.Net(good, home.Goods, home.Factories) < 0 ? line.Stock * model.RestockBelow : 0;
        foreach (ShipOrderRecord order in state.ShipOrders.Values.Where(o => o.Yard == home.Id && o.Ready == 0))
            if (ResourceLoader.Exists(order.Model) && Xpace.World.ResourceCache.Load<ShipModel>(order.Model) is ShipModel building)
                wanted += Math.Max(0, building.Materials.GetValueOrDefault(good) - order.Laid.GetValueOrDefault(good));
        wanted += Construction.At(state, home.Id)?.Missing(good) ?? 0;
        return wanted;
    }

    // What the home is shortest of, and who sells it cheapest
    private static bool Plan(CargoShipRecord ship, ShipModel model, UniverseState state, StationBook book, Func<string, IAccount> account)
    {
        if (book.Find(ship.Home) is not StationBook.Station home)
            return false;
        StationRecord record = state.Station(home.Id);
        IAccount money = account(ship.Owner);
        bool escorted = EscortFor(ship, state) != null;
        foreach ((MarketGood line, double wanted) in home.Goods.Select(g => (Line: g, Wanted: Wanted(g, home, model, state))).Where(g => g.Wanted > 0)
                     .OrderBy(g => record.Stock.GetValueOrDefault(g.Line.Good.Id) / g.Wanted))
        {
            string good = line.Good.Id;
            double stock = record.Stock.GetValueOrDefault(good);
            if (stock >= wanted)
                break;
            double need = 1 - stock / wanted;
            var makers = book.Stations.Where(s => s != home && book.Way(home.Sector, s.Sector) != null && s.Goods.Any(g => g.Good.Id == good)
                                                  && Market.Net(good, s.Goods, s.Factories) > 0 && !Feared(book, model, home, s, state.Clock, money, escorted ? 1 : need))
                .Select(s => (Station: s, News: Heard(ship, model, s, good, state, account))).ToList();
            foreach (var seller in makers.Where(s => s.News != null && s.News.Stock * model.TakeShare >= 1).OrderBy(s => s.News.Buy))
            {
                long price = seller.News.Buy;
                long tolls = Tolls(book, home, seller.Station) * 2;
                // Dearer than it is worth at home isn't worth fetching: what's made of it wouldn't sell
                if (price < 0 || price > Market.Price(line, stock) || money == null || money.Credits < price + tolls)
                    continue;
                Fetch(ship, model, good, seller.Station, state, book, account);
                return true;
            }
            // Nothing known that serves: the nearest maker nobody has news of is worth a look
            foreach (var maker in makers.Where(s => s.News == null).OrderBy(s => book.Seconds(home, s.Station, model, 0)))
                if (money != null && money.Credits >= Tolls(book, home, maker.Station) * 2)
                {
                    Fetch(ship, model, good, maker.Station, state, book, account);
                    return true;
                }
        }
        return false;
    }

    // The owner lost a ship on the way there and won't send another yet
    private static bool Feared(StationBook book, ShipModel model, StationBook.Station home, StationBook.Station to, double clock, IAccount owner, double need) =>
        owner is OrganisationRecord { Incidents.Count: > 0 } record &&
        Route(book, model, home, to, clock, record, need) == null;

    /// <summary>
    /// The way its owner sends a ship (<see cref="CargoShipRecord.Via"/>): the quickest, unless they lost a ship on it lately
    /// and there is another (null: they fear them all).
    /// </summary>
    private static string Route(StationBook book, ShipModel model, StationBook.Station from, StationBook.Station to, double clock, IAccount owner, double need)
    {
        IReadOnlyList<string> ways = book.Choices(from, to, model);
        if (owner is not OrganisationRecord { Incidents.Count: > 0 } record)
            return ways[0];
        Personality nature = OrganisationCatalog.Find(record.Id)?.Personality;
        foreach (string via in ways)
            if (!Reactions.Avoids(record, nature, book.Departure(from, from.Pads.FirstOrDefault(), to, model, 0, out _, via: via), model.DangerMeters, clock, need))
                return via;
        return null;
    }

    private static void Fetch(CargoShipRecord ship, ShipModel model, string good, StationBook.Station from, UniverseState state, StationBook book, Func<string, IAccount> account)
    {
        ship.Good = good;
        ship.Tonnes = 0;
        ship.State = CargoShipRecord.Fetching;
        Depart(ship, model, from, state, book, account);
    }

    // What the ship's owner knows of that good there: its own station as it is, another's as last heard, null if that's no use
    private static GoodNews Heard(CargoShipRecord ship, ShipModel model, StationBook.Station station, string good, UniverseState state, Func<string, IAccount> account)
    {
        if (OwnerOf(state, station) == ship.Owner)
            return MarketNews.Report(station, Bring(state, station, account), state.Clock).Goods.GetValueOrDefault(good);
        return account(ship.Owner)?.Known.GetValueOrDefault(station.Id) is StationNews news && state.Clock - news.AsOf <= model.NewsHours * 3600
            ? news.Goods.GetValueOrDefault(good) : null;
    }

    private static long Tolls(StationBook book, StationBook.Station from, StationBook.Station to) =>
        book.Way(from.Sector, to.Sector)?.Sum(g => g.Toll) ?? 0;

    // Off from its pad, cleared to leave: the tolls are paid to the gates' owners as it sets out, and the pad is free for others
    private static void Depart(CargoShipRecord ship, ShipModel model, StationBook.Station to, UniverseState state, StationBook book, Func<string, IAccount> account, string via = null, int berth = 0)
    {
        if (to == null || book.Find(ship.At) is not StationBook.Station from)
            return;
        IAccount money = account(ship.Owner);
        ship.Via = via ?? (Route(book, model, from, to, state.Clock, money, 0) ?? book.Choices(from, to, model)[0]);
        if (to != from)                                 // out to lie beside the station it goes on what is in the pipes
            Fuel(ship, model, from, to, state, book, account);
        PayTolls(from, to, ship.Via, ship.Owner, book, account);
        ship.SlipOut = ship.Stowed;
        ship.Stowed = false;
        if (!ship.SlipOut && Xpace.Space.StationRadio.Called(from.Id) is Xpace.Space.StationRadio radio)
            radio.Traffic(Sign(ship), radio.TrafficLaunchAskText, radio.TrafficLaunchAskSpeech, radio.TrafficLaunchText, radio.TrafficLaunchSpeech);
        bool moored = ship.Phase == CargoShipRecord.Moored;
        StationRecord leaving = state.Station(from.Id);
        string left = leaving.CargoPads.Remove(Key(ship.Dock, ship.Pad)) ? Key(ship.Dock, ship.Pad) : null;
        ship.Sending = "";
        ship.Unoccupied = false;
        if (!model.Builder)
            ship.Berth = berth;
        // From where it lies: there is no pad to leave
        ship.From = moored ? "" : from.Id;
        ship.FromSector = moored ? from.Sector : "";
        if (moored)
            (ship.FromX, ship.FromY, ship.FromZ) = (ship.ContactPoint.X, ship.ContactPoint.Y, ship.ContactPoint.Z);
        ship.LeftDock = ship.Dock;
        ship.LeftPad = ship.Pad;
        ship.Dock = ship.Pad = 0;
        ship.Going = to.Id;
        ship.Phase = CargoShipRecord.Flying;
        ship.Left = ship.WorkedTo = state.Clock;
        ship.Legs = null;
        ship.Pace = -1;
        ship.Generator = new Xpace.Ship.GeneratorState { On = !ship.Dry };
        List<StationBook.Leg> way = book.Way(ship, model, out Vector3 contact);
        ship.Arrives = state.Clock + way.Sum(l => l.Seconds + l.Transit);
        ship.ContactPoint = contact;
        if (left != null)                               // for no one else until it is out of the way
            leaving.PadsResting[left] = state.Clock + StationBook.OutSeconds(way) + model.PadRestSeconds;
        if (to != from && !model.Escort && !model.Scout && !model.Builder && EscortFor(ship, state, from.Id) is CargoShipRecord escort && ModelOf(escort) is ShipModel guard)
        {
            escort.Ward = ship.Id;
            escort.PaceModel = ship.Model;
            escort.PaceTonnes = ship.Tonnes;
            escort.State = CargoShipRecord.Escorting;
            Depart(escort, guard, to, state, book, account, ship.Via);
        }
    }

    // It takes on what its way needs and a little over, by the same rules as a pilot, with what its owner can spare. Without
    // enough it goes all the same, on its engine: slowly, but what it carries gets there
    private static void Fuel(CargoShipRecord ship, ShipModel model, StationBook.Station from, StationBook.Station to, UniverseState state, StationBook book, Func<string, IAccount> account)
    {
        ship.Dry = false;
        double tank = model.Hull.FuelTank;
        if (tank <= 0 || model.Generator == null || model.Generator.FuelPerHour <= 0)
            return;
        double fuel = ship.Fuel < 0 ? tank : ship.Fuel;
        double need = (book.Seconds(from, to, model, ship.Tonnes, ship.Via) - model.HandlingSeconds) * model.Generator.FuelPerHour / 3600;
        double wanted = Math.Min(tank, need * (1 + model.FuelMargin * ship.Hands("fuel_margin")));
        if (fuel < wanted && account(ship.Owner) is IAccount money)
            Market.Refill(Bring(state, from, account), from.Goods, money, ref fuel, wanted, account(OwnerOf(state, from)), (long)(money.Credits * model.FuelMoneyShare), out _);
        ship.Dry = fuel < need;
        ship.Fuel = ship.Dry ? fuel : fuel - need;
    }

    // An escort of the ship's owner standing by where it is, its own first
    private static CargoShipRecord EscortFor(CargoShipRecord ship, UniverseState state, string at = null) =>
        state.CargoShips.Values.Where(s => s.Owner == ship.Owner && s.At == (at ?? ship.At) && s.Phase == CargoShipRecord.Parked && (s.Ward == ship.Id || s.Ward == "") && ModelOf(s)?.Escort == true && !Crews.Idle(s, Population))
            .OrderBy(s => s.Ward == ship.Id ? 0 : 1).ThenBy(s => s.Id, StringComparer.Ordinal).FirstOrDefault();

    // The tolls are paid to the gates' owners as it sets out
    // A gate whose owner has a price on the payer's head gives no clearance: it goes through all the same, and the price goes up
    private static void PayTolls(StationBook.Station from, StationBook.Station to, string via, string payer, StationBook book, Func<string, IAccount> account)
    {
        IAccount money = account(payer);
        foreach (StationBook.Gate gate in book.Way(from.Sector, to.Sector, via) ?? new List<StationBook.Gate>())
            if (Reactions.Shuts(account(gate.Owner), Staff.ActorOf(payer)))
                Reactions.Unpaid(account(gate.Owner), Staff.ActorOf(payer), gate.Unpaid);
            else if (money != null && money.Credits >= gate.Toll)
            {
                money.Credits -= gate.Toll;
                if (account(gate.Owner) is IAccount keeper)
                    keeper.Credits += gate.Toll;
            }
    }

    /// <summary>
    /// A ship flown by hand goes back on its record from where it is: an escort to its ward's destination, or home; a
    /// cargo ship on to where it was going, its tolls paid already.
    /// </summary>
    public static void Resume(CargoShipRecord ship, ShipModel model, string sector, Vector3 at, UniverseState state, StationBook book, Func<string, IAccount> account)
    {
        CargoShipRecord ward = state.CargoShips.GetValueOrDefault(ship.Ward);
        StationBook.Station to = book.Find(!model.Escort ? ship.Going : ward == null ? ship.Home : ward.Phase == CargoShipRecord.Parked ? ward.At : ward.Going);
        if (to != null)
            SetOff(ship, model, sector, at, to, model.Escort, state, book, account);
    }

    /// <summary>A ship flown by hand sets off from where it is for another station, after a ship it saw go that way: the tolls on the way it pays now.</summary>
    public static void Follow(CargoShipRecord ship, ShipModel model, string sector, Vector3 at, StationBook.Station to, UniverseState state, StationBook book, Func<string, IAccount> account) =>
        SetOff(ship, model, sector, at, to, true, state, book, account);

    private static void SetOff(CargoShipRecord ship, ShipModel model, string sector, Vector3 at, StationBook.Station to, bool pays, UniverseState state, StationBook book, Func<string, IAccount> account)
    {
        ship.From = "";
        ship.FromSector = sector;
        (ship.FromX, ship.FromY, ship.FromZ) = (at.X, at.Y, at.Z);
        ship.LeftDock = ship.LeftPad = 0;
        ship.SlipOut = ship.Stowed = false;
        ship.PaceModel = "";
        ship.Going = to.Id;
        ship.Via = "";
        ship.Phase = CargoShipRecord.Flying;
        ship.Left = ship.WorkedTo = state.Clock;
        ship.Legs = null;
        ship.Pace = -1;
        ship.Generator = new Xpace.Ship.GeneratorState { On = !ship.Dry };
        if (pays)
            PayTolls(book.Origin(ship), to, "", ship.Owner, book, account);
        ship.Arrives = state.Clock + book.Way(ship, model, out Vector3 contact).Sum(l => l.Seconds + l.Transit);
        ship.ContactPoint = contact;
    }

    private static void Load(CargoShipRecord ship, ShipModel model, UniverseState state, StationBook book, Func<string, IAccount> account)
    {
        StationBook.Station seller = book.Find(ship.At), home = book.Find(ship.Home);
        if (seller == null || home == null)
            return;
        StationRecord record = Bring(state, seller, account);
        StationRecord homeRecord = Bring(state, home, account);
        MarketGood line = seller.Goods.FirstOrDefault(g => g.Good.Id == ship.Good);
        MarketGood wanted = home.Goods.FirstOrDefault(g => g.Good.Id == ship.Good);
        // The news was old, or it went to look: what it finds may not be worth buying
        long price = line != null ? Market.BuyPrice(record, line) : -1;
        bool contracted = ship.Contract != "";        // worked out before setting off: the contract pays, not the market at home
        if (wanted != null && price >= 0 && (contracted || price <= Market.Price(wanted, homeRecord.Stock.GetValueOrDefault(ship.Good))))
        {
            double room = contracted ? ship.Planned : Market.Full * wanted.Stock - homeRecord.Stock.GetValueOrDefault(ship.Good);
            int tonnes = (int)Math.Min(Math.Min(model.Hull.CargoCapacity, room), record.Stock.GetValueOrDefault(ship.Good) * model.TakeShare);
            if (ship.Planned > 0)
                tonnes = Math.Min(tonnes, ship.Planned);
            ship.Planned = 0;
            ship.Tonnes = Market.Take(record, line, account(ship.Owner), tonnes, account(OwnerOf(state, seller)));
        }
    }

    private static void Unload(CargoShipRecord ship, UniverseState state, StationBook book, Func<string, IAccount> account)
    {
        if (ship.Contract != "" && ship.Tonnes > 0)
            ship.Tonnes -= Contracts.Supply(state, book, ship.Contract, ship.Owner, ship.Good, ship.Tonnes, ship.Home, account);
        ship.Contract = "";
        if (book.Find(ship.Home) is StationBook.Station home && home.Goods.FirstOrDefault(g => g.Good.Id == ship.Good) is MarketGood line)
        {
            StationRecord record = Bring(state, home, account);
            Market.Hand(record, line, ship.Tonnes, account(ship.Owner), account(OwnerOf(state, home)));
            ship.Delivered += ship.Tonnes;
        }
        if (ship.Tonnes > 0)
            Crews.Learn(ship, state, Crews.Traded);
        ship.Tonnes = 0;
        ship.Good = "";
    }
}
