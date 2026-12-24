using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Xpace.World;

/// <summary>
/// People who work for others: who looks for work at each station, what they ask, who pays them and what they do when
/// nobody does. The same for every employer, a company or a pilot, known as an owner is (<see cref="StationRecord.Owner"/>).
///
/// They are paid by the hour of universe time, for as long as they are employed. What they ask is what their skills are
/// worth (<see cref="CrewSpec.WagePerHour"/>), less from someone they like, more from someone they don't, and nobody
/// works for whoever wronged them badly enough. Unpaid for longer than their patience
/// (<see cref="Personality.PatienceHours"/>) they walk out at the next station, and remember.
/// </summary>
public static class Staff
{
    /// <summary>What someone remembers of an employer.</summary>
    public const string DidNotPay = "didn't pay me", PaidMe = "paid me";

    /// <summary>What an actor is known by to others (<see cref="Universe.ActorOf"/>), from what they are as an owner.</summary>
    public static string ActorOf(string owner) =>
        owner?.StartsWith(PilotRecord.OwnerPrefix) == true ? owner[PilotRecord.OwnerPrefix.Length..] : owner ?? "";

    public static bool IsPilot(string owner) => owner?.StartsWith(PilotRecord.OwnerPrefix) == true;

    // ---------- who looks for work ----------

    /// <summary>
    /// Each station has a few people looking for work: as many as set up from the start, then someone new now and then
    /// to take the place of those hired. Who finds none for long enough goes away.
    /// </summary>
    public static void Muster(UniverseState state, PopulationSpec spec, StationBook book)
    {
        if (spec?.Crew is not CrewSpec crew)
            return;
        foreach (PersonRecord person in state.People.Values.Where(p => Looking(p) && state.Clock - p.AshoreSince >= crew.StayHours * 3600).ToList())
            Gone(state, person);
        ILookup<string, PersonRecord> ashore = state.People.Values.Where(Looking).ToLookup(p => p.Ashore);
        foreach (StationBook.Station station in book.Stations.Where(s => s.Pads.Count > 0))
        {
            StationRecord record = state.Station(station.Id);
            bool first = record.NextCandidate < 0;
            for (int have = ashore[station.Id].Count(); have < crew.Candidates && (first || state.Clock >= record.NextCandidate); have++)
            {
                if (Crews.Hire(state, spec, "") is PersonRecord person)
                    GoAshore(person, station.Id, state);
                record.NextCandidate = state.Clock + crew.ReplaceHours * 3600;
            }
            if (first)
                record.NextCandidate = state.Clock + crew.ReplaceHours * 3600;
        }
    }

    /// <summary>Someone who works for others, with no employer now, at a station.</summary>
    public static bool Looking(PersonRecord person) => person.Livelihood == nameof(Livelihood.Crew) && person.Employer == "" && person.Ashore != "";

    /// <summary>Who looks for work at a station, the best first.</summary>
    public static IEnumerable<PersonRecord> Candidates(UniverseState state, string station) =>
        state.People.Values.Where(p => Looking(p) && p.Ashore == station).OrderByDescending(Crews.Skilled).ThenBy(p => p.Id, StringComparer.Ordinal);

    /// <summary>Everyone who works for an owner.</summary>
    public static IEnumerable<PersonRecord> Of(UniverseState state, string owner) =>
        state.People.Values.Where(p => p.Employer != "" && p.Employer == owner).OrderBy(p => p.Id, StringComparer.Ordinal);

    // ---------- what they ask ----------

    /// <summary>What someone's skills are worth an hour.</summary>
    public static long Worth(PersonRecord person, CrewSpec crew) =>
        crew == null ? 0 : (long)Math.Round(crew.WagePerHour * Math.Pow(crew.ExpertPay, 2 * Crews.Skilled(person) - 1));

    /// <summary>What they ask of that employer an hour; below 0: they won't work for them.</summary>
    public static long Asks(PersonRecord person, string employer, CrewSpec crew, double clock)
    {
        double feeling = Memories.Feeling(person, ActorOf(employer), clock, person.Personality?.MemoryHours ?? 48);
        return crew == null || feeling <= crew.RefuseBelow ? -1
            : (long)Math.Round(Worth(person, crew) * Math.Clamp(1 - feeling * crew.FeelingPay, crew.LeastPay, crew.MostPay));
    }

    /// <summary>Whether an employer has what it takes to pay someone for a while: nobody signs on with one who hasn't.</summary>
    public static bool Affords(IAccount employer, long wage, CrewSpec crew) => employer != null && employer.Credits >= wage * crew.SignOnHours;

    // ---------- coming and going ----------

    /// <summary>Someone looking for work at a station signs on. What stopped it, or null: done.</summary>
    public static string SignOn(PersonRecord person, string employer, UniverseState state, CrewSpec crew, Func<string, IAccount> account)
    {
        if (person == null || !Looking(person))
            return "Not looking for work any more.";
        long wage = Asks(person, employer, crew, state.Clock);
        if (wage < 0)
            return $"{person.Name} won't work for you.";
        if (!Affords(account(employer), wage, crew))
            return $"{person.Name} wants to see {crew.SignOnHours:0} hours' pay in hand: {wage * crew.SignOnHours:N0} cr.";
        person.Employer = employer;
        person.Wage = wage;
        person.PaidTo = state.Clock;
        person.Owed = 0;
        person.UnpaidSince = -1;
        return null;
    }

    /// <summary>
    /// A ship that lost its pilot, on a pad: the best of those looking for work there that will work for its owner and
    /// its owner can pay signs on (null: nobody).
    /// </summary>
    public static PersonRecord SignOnFor(CargoShipRecord ship, UniverseState state, CrewSpec crew, Func<string, IAccount> account)
    {
        foreach (PersonRecord person in Candidates(state, ship.At).ToList())
            if (SignOn(person, ship.Owner, state, crew, account) == null)
                return person;
        return null;
    }

    /// <summary>They leave their employer, where they are: with a ship on a pad, or waiting ashore. False: they are under way.</summary>
    public static bool Leave(PersonRecord person, UniverseState state)
    {
        CargoShipRecord ship = ShipOf(person, state);
        if (ship != null && ship.Phase != CargoShipRecord.Parked)
            return false;
        if (ship != null)
            Crews.GoAshore(ship, person.Id);
        person.Employer = "";
        person.Wage = 0;
        person.Owed = 0;
        person.UnpaidSince = -1;
        GoAshore(person, ship?.At ?? person.Ashore, state);
        return true;
    }

    /// <summary>The ship someone is aboard, of the universe's (null: ashore).</summary>
    public static CargoShipRecord ShipOf(PersonRecord person, UniverseState state) =>
        state.CargoShips.Values.FirstOrDefault(s => Crews.Member(s, person.Id) != null);

    internal static void GoAshore(PersonRecord person, string station, UniverseState state)
    {
        person.Ashore = station;
        person.AshoreSince = state.Clock;
    }

    private static void Gone(UniverseState state, PersonRecord person)
    {
        state.People.Remove(person.Id);
        state.Sightings.Remove(person.Id);
    }

    // ---------- pay ----------

    /// <summary>What an owner pays its people an hour, all together.</summary>
    public static double Payroll(string owner, UniverseState state)
    {
        double sum = 0;
        foreach (PersonRecord person in state.People.Values)
            if (person.Employer != "" && person.Employer == owner)
                sum += person.Wage;
        return sum;
    }

    /// <summary>
    /// Pay day for whoever it is due to: the whole of what they are owed or, with less than that in hand, nothing yet.
    /// Kept waiting longer than their patience they walk out as soon as they are at a station. Those who got better
    /// than their pay get a raise.
    /// </summary>
    public static void Pay(UniverseState state, CrewSpec crew, Func<string, IAccount> account)
    {
        if (crew == null)
            return;
        foreach (PersonRecord person in state.People.Values.Where(p => p.Employer != "").OrderBy(p => p.Id, StringComparer.Ordinal).ToList())
        {
            if (person.PaidTo < 0)                      // from before there were wages
            {
                person.PaidTo = state.Clock;
                person.Wage = Worth(person, crew);
            }
            IAccount employer = account(person.Employer);
            double hours = (state.Clock - person.PaidTo) / 3600;
            if (employer != null && hours >= crew.PayEveryHours)
            {
                person.Owed += person.Wage * hours;
                person.PaidTo = state.Clock;
                Settle(person, employer, state);
                if (person.Owed >= 1 && person.UnpaidSince < 0)
                    person.UnpaidSince = state.Clock;
                if (person.UnpaidSince < 0 && Worth(person, crew) >= person.Wage * crew.RaiseAbove)
                {
                    person.Wage = Worth(person, crew);
                    Notices.Tell(state, person.Employer, $"{person.Name} has got better at the job and now earns {person.Wage:N0} cr an hour.");
                }
            }
            // An employer who is no more, or doesn't pay
            if (employer == null || person.UnpaidSince >= 0 && state.Clock - person.UnpaidSince >= (person.Personality?.PatienceHours ?? 24) * 3600)
                WalkOut(person, employer, state);
        }
    }

    /// <summary>They are paid what they are owed, if their employer has all of it. Whether they are owed nothing now.</summary>
    public static bool Settle(PersonRecord person, IAccount employer, UniverseState state)
    {
        long due = (long)person.Owed;
        if (due <= 0)
            return true;
        if (employer == null || employer.Credits < due)
            return false;
        employer.Credits -= due;
        person.Credits += due;
        person.Owed -= due;
        person.UnpaidSince = -1;
        Notices.Changed(person.Employer);
        return true;
    }

    private static void WalkOut(PersonRecord person, IAccount employer, UniverseState state)
    {
        string who = person.Employer;
        double owed = person.Owed;
        CargoShipRecord ship = ShipOf(person, state);
        if (!Leave(person, state))
            return;
        if (employer == null)
            return;
        Memories.Note(person, ActorOf(who), DidNotPay, -2, state.Clock, "", person.Personality?.MemoryHours ?? 48);
        Notices.Tell(state, who, $"{person.Name} walked out at {{0}}, owed {owed:N0} cr." + (ship != null ? $" The {CargoShips.ModelOf(ship)?.Name ?? "ship"} there has no pilot." : ""), person.Ashore);
    }

    /// <summary>
    /// Their employer lets them go, where they are (<see cref="Leave"/>), paid up to now if it can: paid, they remember
    /// it well; not, they don't. What stopped it, or null: done.
    /// </summary>
    public static string Dismiss(PersonRecord person, UniverseState state, Func<string, IAccount> account)
    {
        if (ShipOf(person, state) is CargoShipRecord { Phase: not CargoShipRecord.Parked })
            return $"{person.Name} is under way.";
        string who = person.Employer;
        person.Owed += person.Wage * Math.Max(0, state.Clock - person.PaidTo) / 3600;
        person.PaidTo = state.Clock;
        bool paid = Settle(person, account(who), state);
        Memories.Note(person, ActorOf(who), paid ? PaidMe : DidNotPay, paid ? 0.5 : -2, state.Clock, "", person.Personality?.MemoryHours ?? 48);
        Leave(person, state);
        return null;
    }

    // ---------- a pilot's own ships ----------

    /// <summary>
    /// An employee waiting ashore takes the controls of a ship of their employer's that stands at the same station with
    /// nobody at them. What stopped it, or null: done.
    /// </summary>
    public static string Assign(PersonRecord person, CargoShipRecord ship, UniverseState state)
    {
        if (person == null || ship == null || person.Employer == "" || person.Employer != ship.Owner)
            return "Not yours to order.";
        if (ship.Phase != CargoShipRecord.Parked || person.Ashore != ship.At)
            return $"{person.Name} and the ship aren't at the same station.";
        if (Crews.At(ship, CrewPost.Pilot) != null)
            return "It has a pilot.";
        string place = Crews.PlacesOf(((ICrewed)ship).Spec).FirstOrDefault(p => p.Post?.Id == CrewPost.Pilot)?.Id;
        Crews.Board(ship, person.Id, place ?? "");
        if (place == null || !Crews.Take(ship, place, person.Id))
        {
            Crews.GoAshore(ship, person.Id);
            return "It has no place for a pilot.";
        }
        person.Ashore = "";
        ship.NextLook = state.Clock;
        return null;
    }

    /// <summary>Whoever flies a ship on a pad gets off and waits there, still employed.</summary>
    public static string Relieve(CargoShipRecord ship, UniverseState state)
    {
        if (ship.Phase != CargoShipRecord.Parked)
            return "It is under way.";
        if (!state.People.TryGetValue(Crews.At(ship, CrewPost.Pilot) ?? "", out PersonRecord person))
            return "It has no pilot.";
        Crews.GoAshore(ship, person.Id);
        GoAshore(person, ship.At, state);
        return null;
    }
}
