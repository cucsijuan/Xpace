using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;
using Xpace.Net;
using Xpace.Ship;
using Xpace.Space;

namespace Xpace.World;

/// <summary>
/// Getting away from a ship whose hull gave way. It is a wreck at once, but a big hull takes a while to break up
/// (<see cref="ShipSpec.BreakUpSeconds"/>, less the harder the last blow went past what was left of it), and whoever
/// gets to a pod's bay (<see cref="ShipSpec.Pods"/>) with a free seat in that time leaves in it. The rest go down
/// with the ship. Small hulls have neither the time nor the pods.
///
/// A pod is a ship like any other, on a record of its own, of the same owner: it makes for the nearest station that lets
/// them in, asks for a pad, can be met, shot at and destroyed on the way, and then who is in it is dead. Down on a pad, the
/// people go ashore and the pod is done with: a pilot's employees wait there, still employed; a company settles with
/// its people and they look for work; a person who lost the ship they lived by orders another if they have what it costs,
/// else looks for work too. The rules are the same for a ship on a record and for one on none (a player's big ship,
/// <see cref="Interiors.ShipCrew"/>).
///
/// A player gets into a pod by its hatch (<see cref="Interiors.PodHatch"/>) and flies it: until they dock, their ship is the
/// pod (<see cref="ShipRecord.Escaped"/>), and there the insurer's new ship waits for them.
/// </summary>
public static class Escapes
{
    /// <summary>What a player asks the universe's owner: a seat in a pod.</summary>
    public const string Topic = "pod";

    /// <summary>A wreck: where it is and how it goes, in its sector, how long ago the hull gave way and how long it takes to break up from then
    /// (and the ship itself, if it is in the scene: its pods leave from wherever it is by then).</summary>
    public readonly record struct Wreck(string Sector, Vector3 At, Basis Turn, Vector3 Velocity, double Since, double Seconds, ShipBody Ship = null);

    // ---------- who gets away ----------

    /// <summary>
    /// Who gets away in which bay, with <paramref name="seconds"/> until the ship breaks up: those nearest to a bay first,
    /// each to the bay they reach soonest with a seat left. <paramref name="gone"/>: bays with no pod any more.
    /// </summary>
    public static List<(PodBay Bay, List<string> People)> Reach(ICrewed ship, double seconds, ICollection<string> gone = null)
    {
        var away = new List<(PodBay Bay, List<string> People)>();
        PodBay[] bays = (ship?.Spec?.Pods ?? Array.Empty<PodBay>()).Where(b => b?.Pod?.Hull != null && gone?.Contains(b.Id) != true).ToArray();
        if (bays.Length == 0)
            return away;
        foreach (CrewMember member in ship.Aboard.Where(m => m.Actor.StartsWith(PersonRecord.OwnerPrefix))
                     .OrderBy(m => bays.Min(b => b.SecondsFrom(m.Compartment))).ThenBy(m => m.Actor, StringComparer.Ordinal))
        {
            PodBay bay = bays.Where(b => b.SecondsFrom(member.Compartment) <= seconds && (away.FirstOrDefault(a => a.Bay == b).People?.Count ?? 0) < b.Seats)
                .OrderBy(b => b.SecondsFrom(member.Compartment)).FirstOrDefault();
            if (bay == null)
                continue;
            if (away.FirstOrDefault(a => a.Bay == bay).People is List<string> with)
                with.Add(member.Actor);
            else
                away.Add((bay, new List<string> { member.Actor }));
        }
        return away;
    }

    /// <summary>Whether someone aboard gets away from the ship if it breaks up in that time.</summary>
    public static bool GetsAway(ICrewed ship, string actor, double seconds) => Reach(ship, seconds).Any(a => a.People.Contains(actor));

    /// <summary>
    /// Those of the ship's people who can get away do (<see cref="Reach"/>): they are off its list and aboard their pods,
    /// each on a record that leaves the wreck when they have had the time to get to it.
    /// </summary>
    public static List<CargoShipRecord> Abandon(UniverseState state, ICrewed ship, string owner, string model, Wreck wreck, StationBook book, Func<string, IAccount> account, ICollection<string> gone = null)
    {
        var pods = new List<CargoShipRecord>();
        if (book == null)
            return pods;
        foreach ((PodBay bay, List<string> people) in Reach(ship, wreck.Seconds, gone))
        {
            Vector3 at = wreck.At + wreck.Turn * bay.Launch;
            string id = $"pod-{++state.PodsEver}";
            var pod = new CargoShipRecord
            {
                Id = id, Model = bay.Pod.ResourcePath, Owner = owner, Lost = model ?? "", At = "", Home = "", Manned = true,
                Phase = CargoShipRecord.Boarding, State = CargoShipRecord.Returning, FromSector = wreck.Sector,
                FromX = at.X, FromY = at.Y, FromZ = at.Z, Left = state.Clock,
                Arrives = state.Clock + Math.Max(0, people.Max(p => bay.SecondsFrom(Crews.Member(ship, p)?.Compartment)) - wreck.Since),
                Pilot = state.People.GetValueOrDefault(people[0])?.Name ?? "",
            };
            Vector3 going = wreck.Velocity + (wreck.Turn * bay.Launch).Normalized() * bay.LaunchSpeed;
            pod.Drift = new double[] { going.X, going.Y, going.Z };
            if (Destination(pod, bay.Pod, state, book, account) is not StationBook.Station to)
                continue;                               // nowhere to go: no way out
            pod.Going = pod.Home = to.Id;
            string seat = Crews.PlacesOf(bay.Pod.Hull).FirstOrDefault(p => p.Post?.Id == CrewPost.Pilot)?.Id;
            foreach (string person in people)
            {
                Crews.GoAshore(ship, person);
                Crews.Board(pod, person, person == people[0] ? seat ?? "" : "");
            }
            if (seat != null)
                Crews.Take(pod, seat, people[0]);
            state.CargoShips[id] = pod;
            if (wreck.Ship != null)
                s_bays[id] = (wreck.Ship, bay);
            gone?.Add(bay.Id);
            pods.Add(pod);
        }
        return pods;
    }

    /// <summary>The nearest station that lets the pod's owner in and has a pad for it: the fewest gates, then the shortest way.</summary>
    private static StationBook.Station Destination(CargoShipRecord pod, ShipModel model, UniverseState state, StationBook book, Func<string, IAccount> account)
    {
        StationBook.Station from = book.Origin(pod);
        if (from == null)
            return null;
        var near = book.Stations.Where(s => s.Pads.Any(p => book.Fits(p, model)) && book.Way(from.Sector, s.Sector) != null)
            .OrderBy(s => book.Way(from.Sector, s.Sector).Count).ThenBy(s => s.At.DistanceTo(from.At)).ThenBy(s => s.Id, StringComparer.Ordinal).ToList();
        return near.FirstOrDefault(s => CargoShips.Welcomes(s, pod.Owner, state, account)) ?? near.FirstOrDefault();
    }

    // The wrecks of the scene that pods are still in
    private static readonly Dictionary<string, (ShipBody Ship, PodBay Bay)> s_bays = new();

    /// <summary>A pod still in the bay of a wreck of the scene is where the wreck is, which slows down as nothing pushes it.</summary>
    public static void Drift(CargoShipRecord pod, UniverseState state)
    {
        if (pod.Phase != CargoShipRecord.Boarding || !s_bays.TryGetValue(pod.Id, out var from))
            return;
        if (!GodotObject.IsInstanceValid(from.Ship) || !from.Ship.IsInsideTree())
        {
            s_bays.Remove(pod.Id);
            return;
        }
        Wreck now = WreckOf(from.Ship);
        Vector3 at = now.At + now.Turn * from.Bay.Launch;
        (pod.FromSector, pod.FromX, pod.FromY, pod.FromZ, pod.Left) = (now.Sector, at.X, at.Y, at.Z, state.Clock);
        pod.Drift = new double[] { now.Velocity.X, now.Velocity.Y, now.Velocity.Z };
        if (state.Clock >= pod.Arrives)
            s_bays.Remove(pod.Id);              // it leaves now
    }

    /// <summary>A pod still in its bay leaves once everyone is in: from then on it flies as any ship. Whether it left.</summary>
    public static bool Launch(CargoShipRecord pod, UniverseState state, StationBook book, Func<string, IAccount> account)
    {
        if (pod.Phase != CargoShipRecord.Boarding || state.Clock < pod.Arrives || CargoShips.ModelOf(pod) is not ShipModel model || book.Find(pod.Going) is not StationBook.Station to)
            return false;
        double drifted = state.Clock - pod.Left;
        var at = new Vector3((float)(pod.FromX + pod.Drift[0] * drifted), (float)(pod.FromY + pod.Drift[1] * drifted), (float)(pod.FromZ + pod.Drift[2] * drifted));
        CargoShips.Follow(pod, model, pod.FromSector, at, to, state, book, account);
        return true;
    }

    // ---------- down on a pad ----------

    /// <summary>A pod is down at a station: its people go ashore, and it is done with.</summary>
    public static void Land(CargoShipRecord pod, ShipModel model, StationBook.Station at, UniverseState state, StationBook book, Func<string, IAccount> account)
    {
        string[] people = pod.Aboard.Select(m => m.Actor).ToArray();
        pod.Aboard.Clear();
        foreach (string id in people)
            if (state.People.TryGetValue(id, out PersonRecord person))
                Ashore(person, pod, at, state, book, account);
        if (people.Length > 0)
            Notices.Tell(state, pod.Owner, $"{Names(people, state)} got to {{0}} in an escape pod.", at.Id);
        StationRecord record = state.Station(at.Id);
        string key = CargoShips.Key(pod.Dock, pod.Pad);
        if (record.CargoPads.GetValueOrDefault(key) == pod.Id && record.CargoPads.Remove(key))
            record.PadsResting[key] = state.Clock + model.HandlingSeconds;      // until it is taken away
        state.CargoShips.Remove(pod.Id);
    }

    private static void Ashore(PersonRecord person, CargoShipRecord pod, StationBook.Station at, UniverseState state, StationBook book, Func<string, IAccount> account)
    {
        Staff.GoAshore(person, at.Id, state);
        People.Seen(state, person.Id, at.Sector, at.At);
        if (person.Employer != "")
        {
            if (!Staff.IsPilot(person.Employer))
                Staff.Dismiss(person, state, account);  // the ship they were hired for is gone: a company settles with them
            return;
        }
        if (person.Livelihood == nameof(Livelihood.Crew))
            return;
        // On their own account, and the ship they lived by is gone: another like it if they can pay for one
        if (state.CargoShips.ContainsKey(People.OwnShip(person)) || state.ShipOrders.ContainsKey(People.OwnShip(person)))
            return;
        bool owner = state.Stations.Values.Any(s => s.Owner == person.Id);
        if (ResourceLoader.Exists(pod.Lost) && ResourceCache.Load<ShipModel>(pod.Lost) is ShipModel lost &&
            (owner || CargoShips.YardFor(lost, at, book) is StationBook.Station yard && person.Credits >= CargoShips.PriceOf(lost, yard, state, book, account)))
            CargoShips.OrderFor(person.Id, lost, at, state, book);
        else if (!owner)
            People.WorkForOthers(person, state);
    }

    /// <summary>People's names, for a sentence.</summary>
    public static string Names(IEnumerable<string> people, UniverseState state)
    {
        string[] names = people.Select(p => state.People.GetValueOrDefault(p)?.Name).Where(n => !string.IsNullOrEmpty(n)).ToArray();
        return names.Length == 0 ? "Somebody" : names.Length == 1 ? names[0] : $"{string.Join(", ", names[..^1])} and {names[^1]}";
    }

    // ---------- a player's ----------

    /// <summary>
    /// A player's ship is the pod of that bay from now on, and the one they had is the insurer's matter: it waits for them
    /// wherever they dock (<see cref="Docked"/>). What was in its hold went down with it.
    /// </summary>
    public static void Take(PilotRecord pilot, PodBay bay)
    {
        ShipRecord ship = pilot.Ship;
        if (ship.Escaped == "")
            ship.Escaped = ship.Hull;
        ship.Hull = bay.Pod.Hull.ResourcePath;
        ship.Empty();
        ship.Magazine.Clear();
        ship.Fuel = -1;
    }

    /// <summary>The hull gave way and hasn't broken up yet: there is time to get to a pod.</summary>
    public static bool Open(ShipBody ship) => ship != null && ship.Down && !ship.BrokenUp;

    public static PodBay BayOf(ShipBody ship, string id) => ship?.Spec?.Pods?.FirstOrDefault(b => b?.Id == id && b.Pod?.Hull != null);

    /// <summary>A wreck of the scene, for its people on record.</summary>
    public static Wreck WreckOf(ShipBody ship)
    {
        FloatingOrigin origin = FloatingOrigin.Of(ship);
        SectorPoint at = (origin?.Origin ?? default) + ship.Position;
        return new Wreck(origin?.Name.ToString() ?? "", new Vector3((float)at.X, (float)at.Y, (float)at.Z), ship.GlobalBasis.Orthonormalized(),
            ship.LinearVelocity, ship.DownFor, ship.BreakUpSeconds, ship);
    }

    private sealed class Seat
    {
        public ushort Ship { get; set; }
        public string Bay { get; set; } = "";
    }

    /// <summary>This machine's player wants a seat in a pod of the ship they are in.</summary>
    public static void Ask(ShipBody ship, string bay)
    {
        if (Universe.Current is not Universe universe)
            return;
        if (!universe.IsGuest)
        {
            if (Claim(ship, bay, universe.LocalPilotId, universe))
                Leave(ship, bay);
        }
        else if (SessionNode.Instance?.IdOf(ship) is ushort id)
            universe.Ask(Topic, JsonSerializer.Serialize(new Seat { Ship = id, Bay = bay }));
    }

    /// <summary>The universe's owner answers another machine's player: the seat they have, or nothing (the pod is gone).</summary>
    public static string Desk(string pilot, string text) =>
        Read(text) is Seat seat && Universe.Current is Universe universe && SessionNode.Instance?.NodeOf(seat.Ship) is ShipBody ship &&
        universe.OnFootAt(pilot) is string on && StationRadio.Called(on)?.Carrier == ship && Claim(ship, seat.Bay, pilot, universe) ? text : null;

    /// <summary>The answer is here, on the machine that asked.</summary>
    public static void Answered(string text)
    {
        if (Universe.Current is { IsGuest: true } universe && Read(text) is Seat seat && SessionNode.Instance?.NodeOf(seat.Ship) is ShipBody ship && BayOf(ship, seat.Bay) is PodBay bay)
        {
            if (universe.Me is PilotRecord me && me.Ship.Escaped == "")
                Take(me, bay);                  // (as the record that is on its way says)
            Leave(ship, seat.Bay);
        }
    }

    private static Seat Read(string text)
    {
        try
        {
            return JsonSerializer.Deserialize<Seat>(text);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // The pod is theirs, if it is still there
    private static bool Claim(ShipBody ship, string id, string pilot, Universe universe)
    {
        if (!Open(ship) || BayOf(ship, id) is not PodBay bay || universe.State.Pilot(pilot) is not PilotRecord record || !ship.PodsGone.Add(id))
            return false;
        Take(record, bay);
        universe.Touch(record);
        return true;
    }

    /// <summary>
    /// This machine's player leaves the wreck in the pod of that bay: off their feet and at its controls, clear of the hull,
    /// going as it went. Their ship is the pod now; the one they came in goes with the wreck.
    /// </summary>
    public static void Leave(ShipBody ship, string id)
    {
        if (BayOf(ship, id) is not PodBay bay || SectorHost.Current?.Ship is not ShipBody own || own == ship || own.Wrecked)
            return;
        Vector3 at = ship.ToGlobal(bay.Launch);
        Basis turn = ship.GlobalBasis.Orthonormalized();
        Vector3 velocity = ship.VelocityAt(at) + (turn * bay.Launch).Normalized() * bay.LaunchSpeed;
        own.Holder = null;
        SectorHost.Current.Bring(new Transform3D(turn, at));        // (if it wasn't aboard)
        ship.Find<Interiors.ShipInterior>()?.PutOff();
        own.Find<PilotShip>()?.Fit();
        own.State = new ShipState { Position = at, Orientation = turn.GetRotationQuaternion(), Velocity = velocity, AngularVelocity = Vector3.Zero };
    }

    /// <summary>A player who got away has a ship of their own again, like the one they lost. Whether they were in a pod.</summary>
    public static bool Insure(PilotRecord pilot)
    {
        if (pilot?.Ship.Escaped is not { Length: > 0 } hull)
            return false;
        pilot.Ship.Hull = hull;
        pilot.Ship.Escaped = "";
        pilot.Ship.Magazine.Clear();
        pilot.Ship.Fuel = -1;
        return true;
    }
}
