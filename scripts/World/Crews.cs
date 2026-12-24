using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;
using Xpace.Ship;

namespace Xpace.World;

/// <summary>
/// Someone aboard a ship: at a post, off duty or just along for the ride. An actor's id (<see cref="Universe.ActorOf"/>):
/// a player and a person of the universe are aboard in the same way.
/// </summary>
public sealed class CrewMember
{
    public string Actor { get; set; } = "";
    /// <summary>The place that is theirs to work (<see cref="CrewPlace.Id"/>; empty: none), and the one they are at now.</summary>
    public string Assigned { get; set; } = "";
    public string At { get; set; } = "";
    /// <summary>Which part of the ship they are in, for ships with an inside (empty: not told).</summary>
    public string Compartment { get; set; } = "";
}

/// <summary>A ship with people aboard: the universe's (<see cref="CargoShipRecord"/>) and a pilot's own (<see cref="ShipRecord"/>).</summary>
public interface ICrewed
{
    List<CrewMember> Aboard { get; }
    [JsonIgnore] ShipSpec Spec { get; }
}

/// <summary>
/// Who is aboard each ship, at which post, and how good they are at it. One set of rules for every ship and everyone
/// aboard; a hull's places are data (<see cref="ShipSpec.Posts"/>). Only the universe's owner changes who is where: the
/// player on this machine asks (<see cref="AskTake"/>, <see cref="AskLeave"/>), and every machine is told
/// (<see cref="Universe.CrewChanged"/>). A crew goes down with its ship.
/// </summary>
public static class Crews
{
    public const string Topic = "crew";

    /// <summary>What teaches (<see cref="SkillLesson.Activity"/>).</summary>
    public const string Flown = "flown", Landed = "landed", Traded = "traded", Killed = "killed", Tuned = "tuned";

    private static readonly CrewPlace[] JustPilot = { new() { Id = CrewPost.Pilot, Post = ResourceCache.Load<CrewPost>("res://assets/crew/posts/pilot.tres") } };

    /// <summary>The places of a hull; one that lists none has the pilot's.</summary>
    public static CrewPlace[] PlacesOf(ShipSpec hull) => hull?.Posts is { Length: > 0 } posts ? posts : JustPilot;

    public static CrewPlace PlaceOf(ShipSpec hull, string place) => PlacesOf(hull).FirstOrDefault(p => p.Id == place);

    // ---------- who is where ----------

    /// <summary>Who is at a place now, by its id, or at any place of that post (null: nobody).</summary>
    public static string At(ICrewed ship, string placeOrPost) =>
        ship?.Aboard.FirstOrDefault(m => m.At != "" && (m.At == placeOrPost || PlaceOf(ship.Spec, m.At)?.Post?.Id == placeOrPost))?.Actor;

    public static CrewMember Member(ICrewed ship, string actor) => ship?.Aboard.FirstOrDefault(m => m.Actor == actor);

    /// <summary>Someone comes aboard (nothing changes if they are already).</summary>
    public static CrewMember Board(ICrewed ship, string actor, string assigned = "")
    {
        if (string.IsNullOrEmpty(actor))
            return null;
        if (Member(ship, actor) is not CrewMember member)
            ship.Aboard.Add(member = new CrewMember { Actor = actor });
        if (assigned != "")
            member.Assigned = assigned;
        return member;
    }

    public static bool GoAshore(ICrewed ship, string actor) => ship.Aboard.RemoveAll(m => m.Actor == actor) > 0;

    /// <summary>Someone aboard sits down at a place; whether they are at it. Not if it isn't the hull's, or someone else is there.</summary>
    public static bool Take(ICrewed ship, string place, string actor)
    {
        if (Member(ship, actor) is not CrewMember member || PlaceOf(ship.Spec, place) == null || ship.Aboard.Any(m => m != member && m.At == place))
            return false;
        member.At = place;
        return true;
    }

    /// <summary>They get up from where they are, and stay aboard.</summary>
    public static bool Leave(ICrewed ship, string actor)
    {
        if (Member(ship, actor) is not CrewMember { At: not "" } member)
            return false;
        member.At = "";
        return true;
    }

    /// <summary>
    /// The ship was destroyed: the people of the universe who were aboard are dead for good. Players are the insurer's
    /// matter, and the ship's own owner lives on while they have another (<see cref="CargoShips.Lose"/>).
    /// </summary>
    public static void Lost(UniverseState state, ICrewed ship, string owner = "")
    {
        foreach (CrewMember member in ship.Aboard)
            if (member.Actor != owner && state.People.Remove(member.Actor))
                state.Sightings.Remove(member.Actor);
        ship.Aboard.Clear();
    }

    // ---------- the ships of the universe ----------

    /// <summary>
    /// Sees that a ship on a record has its pilot: its owner in their own ship, else someone hired for it (where the
    /// universe has people for that: <see cref="PopulationSpec.Crew"/>): the first comes with the ship, the next is one of
    /// those looking for work where it stands (<see cref="Staff"/>). A pilot mans their own ships. And how good its crew is now
    /// (<see cref="CargoShipRecord.Levels"/>).
    /// </summary>
    public static void Man(CargoShipRecord ship, UniverseState state, PopulationSpec spec, Func<string, IAccount> account)
    {
        ship.Aboard.RemoveAll(m => m.Actor.StartsWith(PersonRecord.OwnerPrefix) && !state.People.ContainsKey(m.Actor));
        string at = PlacesOf(((ICrewed)ship).Spec).FirstOrDefault(p => p.Post?.Id == CrewPost.Pilot)?.Id;
        if (at != null && At(ship, CrewPost.Pilot) == null)
        {
            string pilot = state.People.TryGetValue(ship.Owner ?? "", out PersonRecord owner) && ship.Id == People.OwnShip(owner) ? owner.Id
                : ship.Orders != "" ? null
                : !ship.Manned ? Hire(state, spec, ship.Owner)?.Id
                : ship.Phase == CargoShipRecord.Parked ? Staff.SignOnFor(ship, state, spec?.Crew, account)?.Id : null;
            if (pilot != null)
            {
                Board(ship, pilot, at);
                Take(ship, at, pilot);
                if (state.People.TryGetValue(pilot, out PersonRecord person))
                    person.Ashore = "";
            }
        }
        ship.Manned |= At(ship, CrewPost.Pilot) != null;
        ship.Levels = LevelsOf(ship, state);
    }

    /// <summary>Someone new who works for others, on nobody's population line (null: the universe has none).</summary>
    public static PersonRecord Hire(UniverseState state, PopulationSpec spec, string employer)
    {
        if (spec?.Crew is not CrewSpec crew)
            return null;
        int serial = ++state.CrewEver;
        var person = new PersonRecord
        {
            Id = $"{PersonRecord.OwnerPrefix}c{serial}", Line = -1, Livelihood = nameof(Livelihood.Crew), Employer = employer ?? "", MemoryRoom = crew.MemoryRoom,
            First = People.Pick(spec.FirstNames, serial, 11), Last = People.Pick(spec.Surnames, serial, 9),
            Character = crew.Personalities.Length > 0 ? crew.Personalities[serial % crew.Personalities.Length].ResourcePath : "",
        };
        // Spread evenly between the worst and the best, the same way each time: everyone good at something else
        int n = 0;
        foreach (Skill skill in SkillCatalog.All.Skills)
            person.Skills[skill.Id] = Mathf.Lerp(crew.LeastSkill, crew.MostSkill, (serial * 0.6180339887 + ++n * 0.7548776662) % 1);
        if (person.Employer != "")
        {
            person.Wage = Staff.Worth(person, crew);
            person.PaidTo = state.Clock;
        }
        state.People[person.Id] = person;
        return person;
    }

    /// <summary>A ship on a record has nobody to fly it, in a universe that has people for that: it stays where it is.</summary>
    public static bool Idle(CargoShipRecord ship, PopulationSpec spec) => (spec?.Crew != null || ship.Orders != "") && At(ship, CrewPost.Pilot) == null;

    /// <summary>Whoever a ship's people work for from now on (it was sold): paid by the buyer from now, what the seller owed them gone.</summary>
    public static void Serve(CargoShipRecord ship, string owner, UniverseState state)
    {
        foreach (CrewMember member in ship.Aboard)
            if (state.People.TryGetValue(member.Actor, out PersonRecord person) && person.Employer != "")
            {
                person.Employer = owner;
                person.PaidTo = state.Clock;
                person.Owed = 0;
                person.UnpaidSince = -1;
            }
    }

    // ---------- how good they are ----------

    /// <summary>How good someone is all round, 0 to 1.</summary>
    public static double Skilled(PersonRecord person) => SkillCatalog.All.Skills.Select(s => Level(person, s.Id)).DefaultIfEmpty(Skill.Ordinary).Average();

    /// <summary>How good someone is at a skill, 0 to 1.</summary>
    public static double Level(PersonRecord person, string skill) => person.Skills.TryGetValue(skill, out double level) ? level : Skill.Ordinary;

    /// <summary>
    /// How good a ship's crew is, by skill: the best of those at a post that uses it. Null with none of the universe's
    /// people at any (nobody in particular, or players).
    /// </summary>
    public static Dictionary<string, double> LevelsOf(ICrewed ship, UniverseState state)
    {
        Dictionary<string, double> levels = null;
        foreach ((PersonRecord person, CrewPost post) in Working(ship, state))
        {
            levels ??= new();
            foreach (Skill skill in post.Skills)
                levels[skill.Id] = Math.Max(levels.GetValueOrDefault(skill.Id), Level(person, skill.Id));
        }
        return levels;
    }

    /// <summary>How good a person is at each of a post's skills.</summary>
    public static Dictionary<string, double> LevelsAt(PersonRecord person, CrewPost post) =>
        post?.Skills.ToDictionary(s => s.Id, s => Level(person, s.Id)) ?? new();

    private static IEnumerable<(PersonRecord Person, CrewPost Post)> Working(ICrewed ship, UniverseState state)
    {
        foreach (CrewMember member in ship.Aboard)
            if (member.At != "" && state.People.TryGetValue(member.Actor, out PersonRecord person) && PlaceOf(ship.Spec, member.At)?.Post is CrewPost post)
                yield return (person, post);
    }

    /// <summary>Those at a post learn from what the ship did, each what their post uses.</summary>
    public static void Learn(ICrewed ship, UniverseState state, string activity, double amount = 1)
    {
        foreach ((PersonRecord person, CrewPost post) in Working(ship, state))
            foreach (Skill skill in post.Skills)
                foreach (SkillLesson lesson in skill.Lessons)
                    if (lesson.Activity == activity)
                        person.Skills[skill.Id] = 1 - (1 - Level(person, skill.Id)) * Math.Pow(1 - lesson.Gain, amount);
    }

    // ---------- between machines ----------

    /// <summary>What a machine is told of a ship's people: which ship (its session id, 0: this machine's own, with no session), and who.</summary>
    public sealed class View
    {
        public ushort Ship { get; set; }
        public List<CrewMember> Aboard { get; set; } = new();
    }

    private sealed class Wish
    {
        public ushort Ship { get; set; }
        /// <summary>The place to sit down at; empty: get up; null: only to be told who is there.</summary>
        public string Place { get; set; }
    }

    /// <summary>The player on this machine asks who is aboard a ship; to sit down at a place of it; or to get up.</summary>
    public static void AskAboard(ushort ship) => Send(ship, null);
    public static void AskTake(ushort ship, string place) => Send(ship, place);
    public static void AskLeave(ushort ship) => Send(ship, "");

    private static void Send(ushort ship, string place) => Universe.Current?.Ask(Topic, JsonSerializer.Serialize(new Wish { Ship = ship, Place = place }));

    /// <summary>The universe's owner answers a player: the ship's people as they are after it; only those aboard may sit down.</summary>
    public static string Desk(string pilot, string text)
    {
        Wish wish;
        try
        {
            wish = JsonSerializer.Deserialize<Wish>(text);
        }
        catch (JsonException)
        {
            return null;
        }
        Universe universe = Universe.Current;
        if (wish == null || universe.CrewOf(wish.Ship) is not ICrewed ship)
            return null;
        if (wish.Place != null && (wish.Place == "" ? Leave(ship, pilot) : Take(ship, wish.Place, pilot)))
            universe.TellCrew(wish.Ship);
        return Write(wish.Ship, ship);
    }

    public static string Write(ushort id, ICrewed ship) => JsonSerializer.Serialize(new View { Ship = id, Aboard = ship.Aboard });

    public static View Read(string text)
    {
        try
        {
            return JsonSerializer.Deserialize<View>(text);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
