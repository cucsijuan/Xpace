using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Xpace.Space;

namespace Xpace.World;

/// <summary>
/// The free people: pilots on their own account, each with a name, money, a ship (a <see cref="CargoShipRecord"/>
/// owned by them) and memories. The same rules as anyone: they pay for what they get, they only know what they saw or
/// heard, they die. Hunters look for what is offered for heads at the stations they stand at, and go where the quarry
/// was last seen; with nothing worth it they trade a little. Pirates roam the ways after what others carry. Traders buy
/// where they heard it is cheap and sell where they heard it is dear, and go and look when they know nothing.
/// </summary>
public static class People
{
    /// <summary>Brings the population up to what it should be: at the start with ships of their own, later newcomers order one from a yard.</summary>
    public static void Muster(UniverseState state, PopulationSpec spec, StationBook book, Func<string, IAccount> account)
    {
        if (spec == null || book.Stations.Count == 0)
            return;
        for (int l = 0; l < spec.Lines.Length; l++)
        {
            PeopleLine line = spec.Lines[l];
            if (line?.Model == null)
                continue;
            int have = state.People.Values.Count(p => p.Line == l && p.Employer == "");
            for (; have < line.Count; have++)
            {
                if (state.PeopleMustered && state.Clock < state.NextArrival.GetValueOrDefault(l))
                    break;
                Arrive(state, spec, line, l, book, account);
                if (state.PeopleMustered)
                    state.NextArrival[l] = state.Clock + line.ReplaceHours * 3600;
            }
        }
        state.PeopleMustered = true;
    }

    private static void Arrive(UniverseState state, PopulationSpec spec, PeopleLine line, int index, StationBook book, Func<string, IAccount> account)
    {
        var stations = book.Stations.Where(s => s.Pads.Any(p => book.Fits(p, line.Model)) && (string.IsNullOrEmpty(line.Home) || s.Id == line.Home)).ToList();
        if (stations.Count == 0)
            return;
        Make(state, spec, line, index, stations[(state.PeopleEver + 1) % stations.Count], book, account);
    }

    /// <summary>
    /// Someone new, living as <paramref name="line"/> says, starting at <paramref name="home"/>: with a ship of their own
    /// at the start, later as a newcomer who orders one from a yard. <paramref name="index"/> is their line in the
    /// population (-1: none, someone a story brought in: never replaced when they die).
    /// </summary>
    public static PersonRecord Make(UniverseState state, PopulationSpec spec, PeopleLine line, int index, StationBook.Station home, StationBook book, Func<string, IAccount> account)
    {
        int serial = ++state.PeopleEver;
        var person = new PersonRecord
        {
            Id = PersonRecord.OwnerPrefix + serial, Line = index, Livelihood = line.Livelihood.ToString(),
            First = Pick(spec?.FirstNames ?? Array.Empty<string>(), serial, 7), Last = Pick(spec?.Surnames ?? Array.Empty<string>(), serial, 13),
            Character = line.Personalities.Length > 0 ? line.Personalities[serial % line.Personalities.Length].ResourcePath : "",
            MemoryRoom = line.MemoryRoom, Credits = state.PeopleMustered && index >= 0 ? line.NewcomerSavings : line.Savings,
        };
        state.People[person.Id] = person;
        if (line.WantedBy != null && line.Reward > 0 && account(line.WantedBy.Id) is OrganisationRecord payer)
            payer.Bounties[person.Id] = line.Reward;
        if (state.PeopleMustered && index >= 0)
            CargoShips.OrderFor(person.Id, line.Model, home, state, book);
        else
            CargoShips.Enlist(person.Id, OwnShip(person), line.Model, home, state, book);
        return person;
    }

    internal static string Pick(string[] names, int serial, int stride) =>
        names.Length == 0 ? $"Pilot{serial}" : names[(int)((uint)(serial * stride + serial / Math.Max(names.Length, 1)) % names.Length)];

    /// <summary>The person's own ship, the one they fly.</summary>
    public static string OwnShip(PersonRecord person) => $"{person.Id}-ship";

    /// <summary>
    /// The ship goes as the person lives (trading, hunting, roaming): their own ship always, and every ship of theirs
    /// while they own no station. A station's ships work for it as any owner's do.
    /// </summary>
    public static bool Lives(PersonRecord person, CargoShipRecord ship, UniverseState state) =>
        ship.Id == OwnShip(person) || !state.Stations.Values.Any(s => s.Owner == person.Id);

    /// <summary>A person's last ship is gone: for now, so are they. What was on their head goes to whoever gets it; their stations stand abandoned.</summary>
    public static void Died(UniverseState state, string actor)
    {
        if (state.People.ContainsKey(actor))
            Solvency.Orphan(state, actor);
        if (state.People.Remove(actor, out PersonRecord person))
            Replace(state, person);
        state.Sightings.Remove(actor);
    }

    /// <summary>Someone who lost the ship they lived by and can't buy another looks for work from now on; somebody new comes to live as they did.</summary>
    public static void WorkForOthers(PersonRecord person, UniverseState state)
    {
        Replace(state, person);
        person.Line = -1;
        person.Livelihood = nameof(Livelihood.Crew);
        person.BrokeSince = -1;
        person.Quarry = "";
    }

    private static void Replace(UniverseState state, PersonRecord person)
    {
        if (CargoShips.Population is PopulationSpec spec && person.Line >= 0 && person.Line < spec.Lines.Length)
            state.NextArrival[person.Line] = Math.Max(state.NextArrival.GetValueOrDefault(person.Line), state.Clock + spec.Lines[person.Line].ReplaceHours * 3600);
    }

    /// <summary>Someone saw an actor there.</summary>
    public static void Seen(UniverseState state, string actor, string sector, Vector3 at)
    {
        if (!string.IsNullOrEmpty(actor))
            state.Sightings[actor] = new Sighting { Sector = sector, X = at.X, Y = at.Y, Z = at.Z, Clock = state.Clock };
    }

    /// <summary>What the person does next from a pad; false: nothing for now.</summary>
    public static bool Plan(CargoShipRecord ship, ShipModel model, PersonRecord person, PopulationSpec spec, UniverseState state, StationBook book, Func<string, IAccount> account)
    {
        if (book.Find(ship.At) is not StationBook.Station here)
            return false;
        MarketNews.See(person, here, state, account);
        Fence(ship, here, person, spec, state, account);
        BuyCallsign(here, person, spec, state, account);
        Heist(ship, model, here, person, state, account);
        if (GivesUp(ship, person, spec, state))
            return false;
        if (Haunts(ship, model, here, person, state, book, account))
            return true;
        foreach (StationBook.Beacon beacon in book.Beacons.Where(b => b.Sector == here.Sector))
            MarketNews.Hear(person, beacon, state, book, account);
        Personality character = person.Personality;
        double fade = character?.MemoryHours ?? 48;
        string owner = CargoShips.OwnerOf(state, here);
        bool hunts = person.Livelihood == nameof(Livelihood.Hunter);
        person.Quarry = "";
        if (hunts && Worthwhile(person, spec, owner, state, account) is string quarry)
        {
            person.Quarry = quarry;
            // The board here has the price as a hunt: they take it, as a pilot would, to keep it
            if (Contracts.Offers(state, here.Id, person.Id, account).FirstOrDefault(c => c.Kind == ContractRecord.Hunt && c.Target == quarry) is ContractRecord notice)
                Contracts.Take(state, notice.Id, person.Id, here.Id, account);
        }
        else
        {
            // Anyone goes after who wronged them, if their nature says so and the grudge is big enough
            (string actor, double feeling) = Memories.WorstGrudge(person, state.Clock, fade);
            if (actor != "" && -feeling * (character?.Aggression ?? 0.5) >= (spec?.GrudgeToHunt ?? 1))
                person.Quarry = actor;
        }
        // Hunts they took for someone they are no longer after they drop
        foreach (ContractRecord hunt in Contracts.Taken(state, person.Id).Where(c => c.Kind == ContractRecord.Hunt && c.Target != person.Quarry).ToList())
            Contracts.Abandon(state, hunt.Id, person.Id, null, account);
        // With stolen goods aboard and no buyer for them here, to the nearest station that takes them and can be paid the way to
        if (ship.Loot.Count > 0 && NearestFence(here, model, person, spec, state, book, account) is StationBook.Station fence)
            return CargoShips.Hop(ship, model, fence, state, book, account);
        if (Slip(ship, model, here, person, state, book, account))
            return true;
        if (person.Quarry != "" && state.Sightings.GetValueOrDefault(person.Quarry) is Sighting seen)
        {
            StationBook.Station nearest = book.Stations.Where(s => s.Sector == seen.Sector && s.Pads.Any(p => book.Fits(p, model)) && CargoShips.Admits(s, person.Id, state, account)).OrderBy(s => s.At.DistanceTo(seen.At)).FirstOrDefault();
            if (nearest != null && nearest != here)
                return CargoShips.Hop(ship, model, nearest, state, book, account);
        }
        if (person.Livelihood == nameof(Livelihood.Pirate))
            return Roam(ship, model, here, person, state, book, account);
        if (Deliveries(ship, model, here, person, state, book, account))
            return true;
        return Trade(ship, model, here, person, state, book, account) || Roam(ship, model, here, person, state, book, account);
    }

    /// <summary>When the actor last docked at the station under that callsign, by its logbook (below 0: not in it).</summary>
    public static double LastLogged(UniverseState state, string station, string callsign) =>
        state.Station(station).Logbook.Where(e => e.Callsign == callsign).Select(e => e.At).DefaultIfEmpty(-1).Max();

    // Someone who keeps coming back to a station goes there when it is time again (its logbook shows them under the
    // callsign they send there), if they can reach it and pay the way
    private static bool Haunts(CargoShipRecord ship, ShipModel model, StationBook.Station here, PersonRecord person, UniverseState state, StationBook book, Func<string, IAccount> account)
    {
        if (person.Haunt == "" || here.Id == person.Haunt || book.Find(person.Haunt) is not StationBook.Station haunt)
            return false;
        double last = LastLogged(state, haunt.Id, person.HauntAs != "" ? person.HauntAs : CargoShips.CallsignOf(ship.Id));
        if (last >= 0 && state.Clock - last < person.HauntHours * 3600)
            return false;
        if (!haunt.Pads.Any(p => book.Fits(p, model)) || book.Way(here.Sector, haunt.Sector) == null || person.Credits < CargoShips.TollsBetween(book, here, haunt))
            return false;
        return CargoShips.Hop(ship, model, haunt, state, book, account);
    }

    /// <summary>A ship of an owner with no station left to work for lives as a free trader does, for its owner; with <paramref name="only"/>, selling at that station alone.</summary>
    public static bool Wander(CargoShipRecord ship, ShipModel model, IAccount owner, UniverseState state, StationBook book, Func<string, IAccount> account, string only = "")
    {
        if (book.Find(ship.At) is not StationBook.Station here || owner == null)
            return false;
        MarketNews.See(owner, here, state, account);
        foreach (StationBook.Beacon beacon in book.Beacons.Where(b => b.Sector == here.Sector))
            MarketNews.Hear(owner, beacon, state, book, account);
        if (Trade(ship, model, here, owner, state, book, account, only))
            return true;
        // Nothing pays now: it looks around only while there is a market it could reach and knows too little of. Going to and
        // fro between ones it has just heard from would only cost the owner tolls
        double fresh = state.Clock - model.NewsHours * 3600 / 2;
        return book.Stations.Any(s => s != here && s.Pads.Any(p => book.Fits(p, model)) && book.Way(here.Sector, s.Sector) != null && CargoShips.Admits(s, ship.Owner, state, account) && (owner.Known.GetValueOrDefault(s.Id)?.AsOf ?? 0) < fresh)
            && Roam(ship, model, here, owner, state, book, account);
    }

    // Nobody goes on for ever with nothing: broke for long enough they sell their ship and leave, and someone new comes in time
    private static bool GivesUp(CargoShipRecord ship, PersonRecord person, PopulationSpec spec, UniverseState state)
    {
        if (state.Stations.Values.Any(s => s.Owner == person.Id))
            return false;                               // an owner goes under as every owner does (Solvency), selling up
        if (spec == null || person.Credits >= spec.BrokeBelow)
        {
            person.BrokeSince = -1;
            return false;
        }
        if (person.BrokeSince < 0)
            person.BrokeSince = state.Clock;
        if (state.Clock - person.BrokeSince < spec.GiveUpHours * 3600)
            return false;
        CargoShips.Lose(state, ship.Id);
        return true;
    }

    /// <summary>A station whose owner buys stolen goods: one whose nature goes far enough outside the law (<see cref="PopulationSpec.FenceShadiness"/>).</summary>
    public static bool Fences(StationBook.Station station, PopulationSpec spec, UniverseState state, Func<string, IAccount> account) =>
        account(CargoShips.OwnerOf(state, station))?.Nature is Personality nature && nature.Shadiness >= (spec?.FenceShadiness ?? 0.5);

    // What it stole goes for less than a market pays (Market.FenceShare: the owner's nature, and how much it has to pass on already), and only where the owner asks no questions
    private static void Fence(CargoShipRecord ship, StationBook.Station here, PersonRecord person, PopulationSpec spec, UniverseState state, Func<string, IAccount> account)
    {
        if (ship.Loot.Count == 0 || !Fences(here, spec, state, account))
            return;
        IAccount cash = account(CargoShips.OwnerOf(state, here));
        StationRecord record = CargoShips.Bring(state, here, account);
        foreach ((string good, int tonnes) in ship.Loot.ToList())
            if (here.Goods.FirstOrDefault(g => g.Good.Id == good) is MarketGood line)
            {
                int sold = Market.Hand(record, line, tonnes, person, cash, cash?.Nature);
                if (sold >= tonnes)
                    ship.Loot.Remove(good);
                else
                    ship.Loot[good] = tonnes - sold;
            }
    }

    // At a fence, a shady person with no false callsign that will pass buys one, money allowing (and a little over)
    private static void BuyCallsign(StationBook.Station here, PersonRecord person, PopulationSpec spec, UniverseState state, Func<string, IAccount> account)
    {
        if (!CargoShips.Shady(person) || !Fences(here, spec, state, account) || Registries.Usable(state, person) != null ||
            here.Outfits?.FirstOrDefault(o => o?.Item is Xpace.Space.CallsignSpec) is not OutfitLine line)
            return;
        StationRecord record = CargoShips.Bring(state, here, account);
        long price = Market.OutfitPrice(record, line);
        if (price < 0 || person.Credits < price + (spec?.BrokeBelow ?? 0))
            return;
        person.Credits -= price;
        if (account(CargoShips.OwnerOf(state, here)) is IAccount cash)
            cash.Credits += price;
        record.Stock[line.Id] = record.Stock.GetValueOrDefault(line.Id) - 1;
        person.Callsigns.Add(line.Item.MakeItem(state).Name);
    }

    // In the hangar of a lawful station that keeps a registry, docked as someone else or slipped in unseen: its terminal,
    // worked by the crew. They don't play its keys: whether its intrusion watch traces them is a throw of the dice
    // (StationRegistry.CrewTraceChance), and traced they get what a pilot would (CargoShips.Traced); else a copy, as loot
    // for a fence
    private static void Heist(CargoShipRecord ship, ShipModel model, StationBook.Station here, PersonRecord person, UniverseState state, Func<string, IAccount> account)
    {
        bool posing = !string.IsNullOrEmpty(ship.Sending) && state.Forged.ContainsKey(ship.Sending);
        int room = (int)model.Hull.CargoCapacity - ship.Tonnes - ship.Loot.Values.Sum();
        if (!(posing || ship.Stowed) || room <= 0 || !CargoShips.Heist(here, person, state, account))
            return;
        if (Registries.CrewTraced(here))
        {
            state.Station(here.Id).RegistryCopied[person.Id] = state.Clock;     // the service locked for them, as long as for a pilot
            CargoShips.Traced(ship, here, state, account);
            return;
        }
        int tonnes = Registries.Copy(state.Station(here.Id), person.Id, here.RegistryMin, here.RegistryMax, here.RegistryFreshHours, room, state.Clock);
        if (tonnes > 0)
            ship.Loot["registry_data"] = ship.Loot.GetValueOrDefault("registry_data") + tonnes;
    }

    // A shady person with room aboard and no false callsign that will pass slips into the nearest lawful station that keeps a
    // registry they haven't copied lately, unseen, if there is a way in its watches don't see
    private static bool Slip(CargoShipRecord ship, ShipModel model, StationBook.Station here, PersonRecord person, UniverseState state, StationBook book, Func<string, IAccount> account)
    {
        int room = (int)model.Hull.CargoCapacity - ship.Tonnes - ship.Loot.Values.Sum();
        if (!CargoShips.Shady(person) || room <= 0 || Registries.Usable(state, person) != null)
            return false;
        foreach (StationBook.Station target in book.Stations.Where(s => s != here && s.Pads.Any(p => book.Fits(p, model)) && book.Way(here.Sector, s.Sector) != null &&
                                                                        person.Credits >= CargoShips.TollsBetween(book, here, s) && CargoShips.Heist(s, person, state, account))
                     .OrderBy(s => book.Seconds(here, s, model, 0)).ThenBy(s => s.Id, StringComparer.Ordinal))
            if (CargoShips.Slip(ship, model, target, state, book, account))
                return true;
        return false;
    }

    // The nearest station that buys stolen goods (by the way's time), unless this one does; null: none it can reach
    private static StationBook.Station NearestFence(StationBook.Station here, ShipModel model, PersonRecord person, PopulationSpec spec, UniverseState state, StationBook book, Func<string, IAccount> account) =>
        Fences(here, spec, state, account) ? null
            : book.Stations.Where(s => s != here && s.Pads.Any(p => book.Fits(p, model)) && book.Way(here.Sector, s.Sector) != null && person.Credits >= CargoShips.TollsBetween(book, here, s) && Fences(s, spec, state, account) && CargoShips.Admits(s, person.Id, state, account))
                .OrderBy(s => book.Seconds(here, s, model, 0)).ThenBy(s => s.Id, StringComparer.Ordinal).FirstOrDefault();

    // The best offer on this station's owner's board that is worth a trip for someone they could hope to find
    private static string Worthwhile(PersonRecord person, PopulationSpec spec, string owner, UniverseState state, Func<string, IAccount> account)
    {
        long least = spec != null && person.Line >= 0 && person.Line < spec.Lines.Length ? spec.Lines[person.Line].LeastReward : 0;
        return account(owner) is OrganisationRecord board
            ? board.Bounties.Where(b => b.Value >= least && b.Key != person.Id && state.Sightings.ContainsKey(b.Key)).OrderByDescending(b => b.Value).ThenBy(b => b.Key, StringComparer.Ordinal).Select(b => b.Key).FirstOrDefault()
            : null;
    }

    // Where it has been least lately, of those it can reach, pay the way to and will be let in
    private static bool Roam(CargoShipRecord ship, ShipModel model, StationBook.Station here, IAccount person, UniverseState state, StationBook book, Func<string, IAccount> account)
    {
        StationBook.Station next = book.Stations.Where(s => s != here && s.Pads.Any(p => book.Fits(p, model)) && book.Way(here.Sector, s.Sector) != null && person.Credits >= CargoShips.TollsBetween(book, here, s) && CargoShips.Admits(s, ship.Owner, state, account))
            .OrderBy(s => person.Known.GetValueOrDefault(s.Id)?.AsOf ?? 0).ThenBy(s => s.Id, StringComparer.Ordinal).FirstOrDefault();
        return next != null && CargoShips.Hop(ship, model, next, state, book, account);
    }

    // The best difference it knows of between two markets, for what its hold and its money can carry
    private static bool Trade(CargoShipRecord ship, ShipModel model, StationBook.Station here, IAccount person, UniverseState state, StationBook book, Func<string, IAccount> account, string only = "")
    {
        int hold = (int)model.Hull.CargoCapacity;
        if (hold <= 0)
            return false;
        double since = state.Clock - model.NewsHours * 3600;
        (StationBook.Station From, StationBook.Station To, string Good, long Gain, int Tonnes) best = default;
        foreach ((string fromId, StationNews fromNews) in person.Known.Where(k => k.Value.AsOf >= since).OrderBy(k => k.Key, StringComparer.Ordinal))
            foreach ((string toId, StationNews toNews) in person.Known.Where(k => k.Key != fromId && (only == "" || k.Key == only) && k.Value.AsOf >= since).OrderBy(k => k.Key, StringComparer.Ordinal))
            {
                if (book.Find(fromId) is not StationBook.Station from || book.Find(toId) is not StationBook.Station to || !from.Pads.Any(p => book.Fits(p, model)) || !to.Pads.Any(p => book.Fits(p, model))
                    || !CargoShips.Welcomes(from, ship.Owner, state, account) || !CargoShips.Welcomes(to, ship.Owner, state, account))
                    continue;
                long tolls = CargoShips.TollsBetween(book, here, from) + CargoShips.TollsBetween(book, from, to);
                tolls += FuelCost(model, book, here, from, to, person);
                foreach ((string good, GoodNews buy) in fromNews.Goods)
                {
                    if (buy.Buy <= 0 || buy.Stock < 1 || !toNews.Goods.TryGetValue(good, out GoodNews sell) || sell.Sell <= buy.Buy)
                        continue;
                    int tonnes = Worth(from, to, good, buy, sell, fromNews.Share, toNews.Share, hold, person.Credits - tolls, out long gain);
                    if (gain - tolls > best.Gain)
                        best = (from, to, good, gain - tolls, tonnes);
                }
            }
        if (best.From == null)
            return false;
        ship.Home = best.To.Id;
        ship.Planned = best.Tonnes;
        return CargoShips.FetchFor(ship, model, best.Good, best.From, state, book, account);
    }

    // A delivery on this station's board that pays more than its goods cost where they last heard they are sold, with the
    // tolls and the fuel both ways, and can be done in time: taken here, the goods fetched, and handed over on coming back
    // (CargoShips.Unload, Contracts.Supply). The same board a pilot reads at the terminal
    private static bool Deliveries(CargoShipRecord ship, ShipModel model, StationBook.Station here, PersonRecord person, UniverseState state, StationBook book, Func<string, IAccount> account)
    {
        int hold = (int)model.Hull.CargoCapacity;
        // A delivery it came back from short (the goods weren't there after all) it gives up, as a pilot would, and the giver remembers
        foreach (ContractRecord stale in Contracts.Taken(state, person.Id).Where(c => c.Kind == ContractRecord.Deliver && ship.Contract != c.Id).ToList())
            Contracts.Abandon(state, stale.Id, person.Id, null, account);
        if (hold <= 0 || Contracts.Taken(state, person.Id).Any())
            return false;
        double since = state.Clock - model.NewsHours * 3600;
        (ContractRecord Contract, StationBook.Station From, long Gain) best = default;
        foreach (ContractRecord c in Contracts.Offers(state, here.Id, person.Id, account).Where(c => c.Kind == ContractRecord.Deliver && c.To == here.Id && c.Tonnes - c.Delivered <= hold))
        {
            int tonnes = c.Tonnes - c.Delivered;
            foreach ((string fromId, StationNews news) in person.Known.Where(k => k.Key != here.Id && k.Value.AsOf >= since).OrderBy(k => k.Key, StringComparer.Ordinal))
            {
                if (book.Find(fromId) is not StationBook.Station from || !from.Pads.Any(p => book.Fits(p, model)) || !CargoShips.Welcomes(from, ship.Owner, state, account)
                    || !news.Goods.TryGetValue(c.Good, out GoodNews sold) || sold.Buy <= 0 || sold.Stock < tonnes
                    || from.Goods.FirstOrDefault(g => g.Good.Id == c.Good) is not MarketGood line)
                    continue;
                double seconds = book.Seconds(here, from, model, 0) + book.Seconds(from, here, model, tonnes);
                if (c.Allowed > 0 && seconds > c.Allowed * DeliveryTimeShare)
                    continue;
                long cost = CargoShips.TollsBetween(book, here, from) * 2 + FuelCost(model, book, here, from, here, person);
                double stock = sold.Stock;
                for (int t = 0; t < tonnes; t++, stock--)
                    cost += Math.Max((long)Math.Floor(Market.BuyPrice(line, stock) * news.Share), sold.Buy);
                if (cost > person.Credits)
                    continue;
                long gain = c.Reward - cost;
                if (gain > best.Gain)
                    best = (c, from, gain);
            }
        }
        if (best.Contract == null || Contracts.Take(state, best.Contract.Id, person.Id, here.Id, account) != null)
            return false;
        ship.Home = here.Id;
        ship.Planned = best.Contract.Tonnes - best.Contract.Delivered;
        return CargoShips.FetchFor(ship, model, best.Contract.Good, best.From, state, book, account, best.Contract.Id);
    }

    /// <summary>A delivery is only taken if the trip takes no more than this share of the time it allows.</summary>
    public const double DeliveryTimeShare = 0.7;

    // How much of a good is worth carrying and what that would leave: every tonne bought makes the next dearer and every
    // tonne sold makes the next cheaper, so it stops where a tonne would no longer pay for itself; each station deals as
    // its owner does (its share of a market price)
    private static int Worth(StationBook.Station from, StationBook.Station to, string good, GoodNews buy, GoodNews sell, double fromShare, double toShare, int hold, long money, out long gain)
    {
        gain = 0;
        MarketGood bought = from.Goods.FirstOrDefault(g => g.Good.Id == good), sold = to.Goods.FirstOrDefault(g => g.Good.Id == good);
        if (bought == null || sold == null)
            return 0;
        double there = buy.Stock, here = sell.Stock;
        long spent = 0;
        int tonnes = 0;
        for (; tonnes < hold; tonnes++, there--, here++)
        {
            long price = Math.Max((long)Math.Floor(Market.BuyPrice(bought, there) * fromShare), buy.Buy), paid = (long)Math.Floor(Market.SellPrice(sold, here) * toShare);
            if (Market.BuyPrice(bought, there) < 0 || paid <= price || spent + price > money)
                break;
            spent += price;
            gain += paid - price;
        }
        return tonnes;
    }

    // What the trip would burn, at what it last paid or heard, so a trade that wouldn't pay for its fuel isn't made
    private static long FuelCost(ShipModel model, StationBook book, StationBook.Station here, StationBook.Station from, StationBook.Station to, IAccount person)
    {
        if (model.Generator == null)
            return 0;
        double tonnes = (book.Seconds(here, from, model, 0) + book.Seconds(from, to, model, 0)) * model.Generator.FuelPerHour / 3600;
        long price = person.Known.Values.Select(n => n.Goods.GetValueOrDefault(Market.Fuel)?.Buy ?? 0).DefaultIfEmpty(0).Max();
        return (long)(tonnes * price);
    }

    /// <summary>
    /// Who is going for whom on the ways now, by where the records say they are: a grid for each sector, so it costs what
    /// the ships near each other cost. Nobody starts anything in a protected zone.
    /// </summary>
    public static List<(CargoShipRecord Attacker, CargoShipRecord Victim)> Meetings(UniverseState state, StationBook book, float meters)
    {
        var meetings = new List<(CargoShipRecord, CargoShipRecord)>();
        var grids = new Dictionary<string, SpatialGrid<CargoShipRecord>>();
        var fixes = new Dictionary<CargoShipRecord, StationBook.Fix>();
        foreach (CargoShipRecord ship in state.CargoShips.Values)
            if (ship.Phase == CargoShipRecord.Flying && ResourceLoader.Exists(ship.Model) && Xpace.World.ResourceCache.Load<ShipModel>(ship.Model) is ShipModel model && book.FixOf(ship, model, state.Clock) is StationBook.Fix fix
                && !(book.Space.TryGetValue(fix.Sector, out Voyage.Space space) && space.Protected(fix.At)))
            {
                fixes[ship] = fix;
                if (!grids.TryGetValue(fix.Sector, out SpatialGrid<CargoShipRecord> grid))
                    grids[fix.Sector] = grid = new SpatialGrid<CargoShipRecord>(meters);
                grid.Add(ship, fix.At);
            }
        var near = new List<CargoShipRecord>();
        foreach ((CargoShipRecord ship, StationBook.Fix fix) in fixes)
        {
            if (!state.People.TryGetValue(ship.Owner, out PersonRecord person))
                continue;
            near.Clear();
            grids[fix.Sector].Within(fix.At, meters, near);
            CargoShipRecord prey = near.Where(o => o != ship && o.Owner != ship.Owner && Goes(person, o, state)).OrderBy(o => o.Id, StringComparer.Ordinal).FirstOrDefault();
            if (prey != null)
                meetings.Add((ship, prey));
        }
        return meetings;
    }

    /// <summary>
    /// Whether a person follows a ship it saw go into a gate (by the ship's owner: a person, an owner, a pilot): its quarry
    /// if it can pay the tolls; else if what it hopes
    /// for is <see cref="Personality.GateMargin"/> times the tolls: the price on the crew's heads for a hunter, what its
    /// scanner read aboard for a pirate (<paramref name="read"/>, credits at the goods' base prices), or before it looked,
    /// the least it goes for, at the goods' average price.
    /// </summary>
    public static bool Follows(PersonRecord person, string owner, long tolls, long? read, UniverseState state)
    {
        if (person.Credits < tolls)
            return false;
        if (person.Quarry != "" && owner == person.Quarry)
            return true;
        double hoped = 0;
        if (person.Livelihood == nameof(Livelihood.Hunter))
            hoped = Reactions.Hunted(state, owner);
        else if (person.Livelihood == nameof(Livelihood.Pirate))
            hoped = read ?? (person.Personality?.PrizeTonnes ?? 1) * GoodsCatalog.All.Goods.Where(g => g != null && g.Traded).Select(g => (double)g.BasePrice).DefaultIfEmpty(0).Average();
        return hoped > 0 && hoped >= tolls * (person.Personality?.GateMargin ?? 3);
    }

    // Its quarry, or for a pirate any ship it hasn't looked at lately: what a ship carries it can only learn with its
    // scanner, up close; hunters and pirates also go for pirates with a price on them
    private static bool Goes(PersonRecord person, CargoShipRecord other, UniverseState state)
    {
        if (person.Quarry != "" && other.Owner == person.Quarry)
            return true;
        if (person.Livelihood == nameof(Livelihood.Pirate))
            return !Memories.Knows(person, other.Id, Memories.NothingAboard, state.Clock, (person.Personality?.LookAgainHours ?? 3) * 3600);
        return person.Livelihood == nameof(Livelihood.Hunter) && state.People.GetValueOrDefault(other.Owner)?.Livelihood == nameof(Livelihood.Pirate);
    }
}
