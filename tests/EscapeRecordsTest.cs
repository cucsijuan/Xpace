using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Xpace.Ship;
using Xpace.Space;
using Xpace.World;

namespace Xpace.Tests;

/// <summary>
/// Escape pods, on the records alone:
///
///   - who gets away: those near a pod with a free seat, in the time the hull leaves them; from another room it takes longer;
///   - a freighter lost with time to spare leaves a pod, which flies to a station, lands on a pad and is done with; its pilot
///     goes ashore there. A company settles with them, a pilot's employee is still employed, a free person orders another ship
///     or looks for work;
///   - no time, or a hull with no pods: they go down with the ship; a pod destroyed takes who is in it;
///   - a player in a pod has their ship back, as good as the one they lost, where they dock, and with the pod lost too;
///   - all of it is kept on disk.
///
/// Run: Godot --headless --path . res://tests/escape_records_test.tscn
/// Exits with 0 if every check passed.
/// </summary>
public partial class EscapeRecordsTest : Node
{
    private int _failures;
    private StationBook _book;
    private UniverseState _state;
    private PopulationSpec _population;
    private ShipModel _freighter;

    public override void _Ready()
    {
        try
        {
            _freighter = GD.Load<ShipModel>("res://assets/ship/models/freighter.tres");
            _population = GD.Load<PopulationSpec>("res://assets/people/population.tres");
            _book = StationBook.Read(GD.Load<SectorMap>("res://assets/sectors/map.tres"));
            WhoGetsAway();
            Company();
            Pilots();
            Free();
            Lost();
            Player();
            Disk();
        }
        catch (Exception e)
        {
            GD.PrintErr(e);
            _failures++;
        }
        CargoShips.Population = null;
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private IAccount Account(string owner) => string.IsNullOrEmpty(owner) ? null
        : owner.StartsWith(PersonRecord.OwnerPrefix) ? _state.People.GetValueOrDefault(owner)
        : owner.StartsWith(PilotRecord.OwnerPrefix) ? _state.Pilots.GetValueOrDefault(owner[PilotRecord.OwnerPrefix.Length..])
        : _state.Organisation(owner, () => new OrganisationRecord { Id = owner, Name = owner, Credits = OrganisationCatalog.Find(owner)?.StartingCredits ?? 0 });

    private void Fresh()
    {
        _state = new UniverseState();
        CargoShips.Population = _population;
        CargoShips.Muster(_state, _book, Account);
        People.Muster(_state, _population, _book, Account);
        CargoShips.Tick(_state, _book, Account);
    }

    private bool Run(Func<bool> until, double hours = 3)
    {
        for (double end = _state.Clock + hours * 3600; _state.Clock < end && !until();)
        {
            _state.Clock += 5;
            CargoShips.Tick(_state, _book, Account);
        }
        return until();
    }

    private sealed class Crewed : ICrewed
    {
        public List<CrewMember> Aboard { get; } = new();
        public ShipSpec Spec { get; init; }
    }

    private void WhoGetsAway()
    {
        ShipSpec hull = GD.Load<ShipSpec>("res://assets/ship/hulls/hull_transport.tres");
        var ship = new Crewed { Spec = hull };
        Crews.Board(ship, "person-far").Compartment = "bridge";
        Crews.Board(ship, "person-near").Compartment = "pods";
        Crews.Board(ship, "a-player").Compartment = "pods";
        Check($"a transport: {hull.Pods.Length} pods, {hull.Pods.Sum(p => p.Seats)} seats, {hull.BreakUpSeconds} s", hull.Pods.Length == 9 && hull.Pods.Select(p => p.Id).Distinct().Count() == 9);
        Check("in no time nobody gets away", Escapes.Reach(ship, 1).Count == 0);
        Check("in a little, whoever is in the room", Escapes.Reach(ship, 5).SelectMany(r => r.People).SequenceEqual(new[] { "person-near" }));
        Check("in more, those from other rooms too; players see to themselves", Escapes.Reach(ship, 20).SelectMany(r => r.People).Count() == 2);
        Check("not in a pod that has left", Escapes.Reach(ship, 20, hull.Pods.Select(p => p.Id).ToHashSet()).Count == 0);
        for (int i = 0; i < 30; i++)
            Crews.Board(ship, $"person-{i}").Compartment = "pods";
        var full = Escapes.Reach(ship, 60);
        Check("no more than there are seats", full.Sum(r => r.People.Count) == hull.Pods.Sum(p => p.Seats) && full.All(r => r.People.Count <= r.Bay.Seats));
    }

    // Sets a ship on its way somewhere and takes its hull off it there
    private CargoShipRecord[] Down(CargoShipRecord ship, double seconds, out string pilot)
    {
        Run(() => ship.Phase == CargoShipRecord.Flying && _state.Clock > ship.Left + 40, 8);
        pilot = Crews.At(ship, CrewPost.Pilot);
        StationBook.Fix? fix = _book.FixOf(ship, CargoShips.ModelOf(ship), _state.Clock);
        var before = _state.CargoShips.Keys.ToHashSet();
        if (ship.Phase != CargoShipRecord.Flying || fix is not StationBook.Fix at)
        {
            GD.PrintErr($"{ship.Id} never left ({ship.Phase} {ship.State})");
            return Array.Empty<CargoShipRecord>();
        }
        CargoShips.Destroyed(_state, ship, new Escapes.Wreck(at.Sector, at.At, Basis.Identity, new Vector3(0, 0, -100), 0, seconds), _book, Account);
        return _state.CargoShips.Values.Where(s => !before.Contains(s.Id)).ToArray();
    }

    private CargoShipRecord Freighter(Func<CargoShipRecord, bool> which) =>
        _state.CargoShips.Values.First(s => CargoShips.ModelOf(s) == _freighter && which(s));

    private static bool IsPerson(string owner) => owner.StartsWith(PersonRecord.OwnerPrefix);

    private void Company()
    {
        Fresh();
        CargoShipRecord ship = Freighter(s => !IsPerson(s.Owner));
        CargoShipRecord[] pods = Down(ship, 12, out string pilot);
        Check($"a company's freighter lost: a pod for {pods.FirstOrDefault()?.Going}, its pilot in it", pods.Length == 1 && Crews.At(pods[0], CrewPost.Pilot) == pilot && !_state.CargoShips.ContainsKey(ship.Id));
        if (pods.Length == 0)
            return;
        CargoShipRecord pod = pods[0];
        Check("in its bay until they are in", pod.Phase == CargoShipRecord.Boarding && _book.FixOf(pod, CargoShips.ModelOf(pod), _state.Clock) == null && pod.Arrives - _state.Clock is > 3 and < 5);
        _state.Clock += 5;
        CargoShips.Tick(_state, _book, Account);
        StationBook.Fix? left = _book.FixOf(pod, CargoShips.ModelOf(pod), _state.Clock);
        Check($"then on its way ({pod.Phase}, {(pod.Arrives - _state.Clock) / 60:0.0} min)", pod.Phase == CargoShipRecord.Flying && left != null);
        string there = pod.Going;
        double set = _state.Clock;
        Check("down at the station, and done with", Run(() => !_state.CargoShips.ContainsKey(pod.Id)) && !_state.Station(there).CargoPads.ContainsValue(pod.Id));
        PersonRecord person = _state.People.GetValueOrDefault(pilot);
        Check($"after {(_state.Clock - set) / 60:0} min; its pilot is ashore at {person?.Ashore}, the company settled with them: looking for work", person?.Ashore == there && person.Employer == "" && person.Livelihood == nameof(Livelihood.Crew));
        Check("the company never sells a pod", !_state.Sales.Values.Any(s => s.Item == pod.Id));
    }

    private void Pilots()
    {
        Fresh();
        PilotRecord me = _state.Pilot("me", "Me");
        CargoShipRecord ship = Freighter(s => !IsPerson(s.Owner));
        ship.Owner = PilotRecord.OwnerPrefix + "me";
        _state.People[Crews.At(ship, CrewPost.Pilot)].Employer = ship.Owner;
        CargoShipRecord[] pods = Down(ship, 12, out string pilot);
        Check($"a pilot's freighter: told their employee got away ({me.Notices.LastOrDefault()?.Text})", pods.Length == 1 && me.Notices.Any(n => n.Text.Contains("escape pod")));
        if (pods.Length == 0)
            return;
        int told = me.Notices.Count;
        Run(() => !_state.CargoShips.ContainsKey(pods[0].Id));
        PersonRecord person = _state.People.GetValueOrDefault(pilot);
        Check($"and that they landed ({me.Notices.LastOrDefault()?.Text}); still employed", me.Notices.Count > told && person?.Employer == ship.Owner && person.Ashore != "");
    }

    private void Free()
    {
        foreach (bool rich in new[] { true, false })
        {
            Fresh();
            CargoShipRecord ship = Freighter(s => IsPerson(s.Owner));
            PersonRecord person = _state.People[ship.Owner];
            int line = person.Line;
            Run(() => ship.Phase == CargoShipRecord.Flying && _state.Clock > ship.Left + 40, 8);
            CargoShipRecord[] pods = Down(ship, 12, out _);
            Check($"a free person gets away from their only ship ({(rich ? "with" : "without")} money for another)", pods.Length == 1 && _state.People.ContainsKey(person.Id));
            if (pods.Length == 0)
                continue;
            person.Credits = rich ? 100_000_000 : 5;
            Run(() => !_state.CargoShips.ContainsKey(pods[0].Id));
            bool ordered = _state.ShipOrders.ContainsKey(person.Id + "-ship") || _state.CargoShips.ContainsKey(person.Id + "-ship");
            if (rich)
                Check("ashore they order another", _state.People.ContainsKey(person.Id) && ordered && person.Livelihood != nameof(Livelihood.Crew));
            else
                Check("ashore they look for work, and someone new is to come in their place", _state.People.ContainsKey(person.Id) && !ordered && person.Livelihood == nameof(Livelihood.Crew) &&
                      _state.NextArrival.GetValueOrDefault(line) > _state.Clock);
        }
    }

    private void Lost()
    {
        Fresh();
        CargoShipRecord ship = Freighter(s => !IsPerson(s.Owner));
        Check("the hull gone too soon: they are dead", Down(ship, 2, out string pilot).Length == 0 && !_state.People.ContainsKey(pilot));
        CargoShipRecord fighter = _state.CargoShips.Values.First(s => CargoShips.ModelOf(s)?.Hull.Pods.Length == 0 && s.Orders == "");
        Check($"a {CargoShips.ModelOf(fighter).Name} has no pods: dead", Down(fighter, 60, out pilot).Length == 0 && !_state.People.ContainsKey(pilot));
        CargoShipRecord[] pods = Down(Freighter(s => IsPerson(s.Owner)), 12, out pilot);
        if (pods.Length == 1)
        {
            _state.Clock += 30;
            CargoShips.Tick(_state, _book, Account);
            CargoShips.Destroyed(_state, pods[0], new Escapes.Wreck("sector_01", Vector3.Zero, Basis.Identity, Vector3.Zero, 0, 0), _book, Account);
        }
        Check("a pod destroyed on its way: dead", pods.Length == 1 && !_state.People.ContainsKey(pilot) && !_state.CargoShips.ContainsKey(pods[0].Id));
    }

    private void Player()
    {
        var pilot = new PilotRecord { Id = "p" };
        string had = pilot.Ship.Hull = "res://assets/ship/hulls/hull_fighter.tres";
        PodBay bay = GD.Load<ShipSpec>("res://assets/ship/hulls/hull_transport.tres").Pods[0];
        Check("nothing to insure in a ship of one's own", !Escapes.Insure(pilot) && pilot.Ship.Hull == had);
        Escapes.Take(pilot, bay);
        Check("in a pod, it is their ship", pilot.Ship.Hull == bay.Pod.Hull.ResourcePath && pilot.Ship.Escaped == had);
        Check("down, theirs is back", Escapes.Insure(pilot) && pilot.Ship.Hull == had && pilot.Ship.Escaped == "");
    }

    private void Disk()
    {
        Fresh();
        CargoShipRecord[] pods = Down(Freighter(s => !IsPerson(s.Owner)), 12, out string pilot);
        string folder = ProjectSettings.GlobalizePath("user://test_escapes");
        UniverseStore.Save(_state, folder);
        _state = UniverseStore.Load(folder);
        Directory.Delete(folder, true);
        string id = pods.FirstOrDefault()?.Id ?? "";
        Check("kept on disk in its bay, it goes on from there", _state.PodsEver == 1 && _state.CargoShips.TryGetValue(id, out CargoShipRecord pod) && pod.Phase == CargoShipRecord.Boarding &&
              Run(() => !_state.CargoShips.ContainsKey(id)) && _state.People.GetValueOrDefault(pilot)?.Ashore is { Length: > 0 });
    }

    private void Check(string what, bool ok)
    {
        GD.Print($"{(ok ? "ok  " : "FAIL")} {what}");
        if (!ok)
            _failures++;
    }
}
