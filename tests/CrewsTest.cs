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
/// Crews, on the records alone:
///
///   - an ordinary pilot leaves every number as it is; a novice and an expert move it to either side;
///   - the companies' ships have a pilot each with a name and an employer, and a free person flies their own ship;
///     people hired are no part of the population, and buy no stations;
///   - a hull's places are data: several of one post, one person at each, off duty or at it, players and people alike;
///   - on a ship with several posts the best at a post that uses a skill counts, and nobody at one is a novice;
///   - they learn from what the ship does, less the better they are;
///   - a ship lost takes its crew with it, players aside; the next ship comes with someone else;
///   - all of it is kept on disk, and a universe saved before there were crews gets them.
///
/// Run: Godot --headless --path . res://tests/crews_test.tscn
/// Exits with 0 if every check passed.
/// </summary>
public partial class CrewsTest : Node
{
    private int _failures;

    public override void _Ready()
    {
        Numbers();
        Places();
        Universe();
        CargoShips.Population = null;
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private static Dictionary<string, double> All(double level) => SkillCatalog.All.Skills.ToDictionary(s => s.Id, _ => level);

    private void Numbers()
    {
        string[] stats = SkillCatalog.All.Skills.SelectMany(s => s.Effects).Select(e => e.Stat).Distinct().ToArray();
        Check($"four skills on {stats.Length} numbers", SkillCatalog.All.Skills.Length == 4 && stats.Length > 8);
        Check("an ordinary pilot changes none", stats.All(s => Math.Abs(SkillCatalog.Factor(All(Skill.Ordinary), s) - 1) < 1e-9) && stats.All(s => SkillCatalog.Factor(null, s) == 1));
        Check("a novice and an expert move each to either side", stats.All(s => (SkillCatalog.Factor(All(0), s) - 1) * (SkillCatalog.Factor(All(1), s) - 1) < 0));
        var ai = new FighterAi();
        float cone = ai.LaserCone, gain = ai.TurnGain;
        ai.FlownBy(All(1));
        Check($"an expert at the controls: laser cone {cone} to {ai.LaserCone:0.0} degrees, stick {gain} to {ai.TurnGain:0.0}", ai.LaserCone < cone && ai.TurnGain > gain);
        ai.Free();
    }

    private sealed class Big : ICrewed
    {
        public List<CrewMember> Aboard { get; } = new();
        public ShipSpec Spec { get; init; }
    }

    private void Places()
    {
        Skill combat = SkillCatalog.Find("combat"), piloting = SkillCatalog.Find("piloting");
        var gunner = new CrewPost { Id = "gunner", Skills = new[] { combat } };
        var helm = new CrewPost { Id = CrewPost.Pilot, Skills = new[] { piloting } };
        var ship = new Big { Spec = new ShipSpec { Posts = new CrewPlace[] { new() { Id = "helm", Post = helm }, new() { Id = "gunner_1", Post = gunner }, new() { Id = "gunner_2", Post = gunner } } } };
        var state = new UniverseState();
        foreach ((string id, double level) in new[] { ("person-a", 0.2), ("person-b", 0.9) })
            state.People[id] = new PersonRecord { Id = id, Employer = "x", Skills = { ["combat"] = level } };

        Check("nobody sits down who isn't aboard", !Crews.Take(ship, "gunner_1", "person-a"));
        Crews.Board(ship, "person-a", "gunner_1");
        Check("assigned to a place is not being at it", Crews.At(ship, "gunner_1") == null);
        Check("they take it", Crews.Take(ship, "gunner_1", "person-a") && Crews.At(ship, "gunner_1") == "person-a" && Crews.At(ship, "gunner") == "person-a");
        Crews.Board(ship, "person-b");
        Check("one to a place", !Crews.Take(ship, "gunner_1", "person-b") && Crews.Take(ship, "gunner_2", "person-b"));
        Check("not a place the hull hasn't", !Crews.Take(ship, "gunner_9", "person-b") && Crews.At(ship, "gunner_2") == "person-b");
        Dictionary<string, double> levels = Crews.LevelsOf(ship, state);
        Check("the best gunner counts; with nobody at the helm it is a novice's", levels["combat"] == 0.9 && SkillCatalog.Factor(levels, "brake_share") < 0.8);
        Crews.Board(ship, "a-player");
        Check("a player sits down as anyone", Crews.Take(ship, "helm", "a-player") && Crews.At(ship, CrewPost.Pilot) == "a-player");
        Check("and gets up, still aboard", Crews.Leave(ship, "a-player") && Crews.At(ship, CrewPost.Pilot) == null && Crews.Member(ship, "a-player") != null);

        double low = 0.2, high = 0.9;
        Crews.Learn(ship, state, Crews.Killed);
        double lowGain = Crews.Level(state.People["person-a"], "combat") - low, highGain = Crews.Level(state.People["person-b"], "combat") - high;
        Check($"a kill teaches both, the novice more ({lowGain:0.000} and {highGain:0.000})", lowGain > highGain && highGain > 0);
        for (int i = 0; i < 10_000; i++)
            Crews.Learn(ship, state, Crews.Killed);
        Check("never past an expert", Crews.Level(state.People["person-b"], "combat") <= 1);

        Crews.Lost(state, ship);
        Check("the ship lost, its people are dead and nobody is aboard", state.People.Count == 0 && ship.Aboard.Count == 0);
    }

    private void Universe()
    {
        var population = GD.Load<PopulationSpec>("res://assets/people/population.tres");
        StationBook book = StationBook.Read(GD.Load<SectorMap>("res://assets/sectors/map.tres"));
        var state = new UniverseState();
        IAccount Account(string owner) => string.IsNullOrEmpty(owner) ? null
            : owner.StartsWith(PersonRecord.OwnerPrefix) ? state.People.GetValueOrDefault(owner)
            : state.Organisation(owner, () => new OrganisationRecord { Id = owner, Name = owner, Credits = OrganisationCatalog.Find(owner)?.StartingCredits ?? 0 });
        CargoShips.Population = population;
        CargoShips.Muster(state, book, Account);
        People.Muster(state, population, book, Account);
        CargoShips.Tick(state, book, Account);
        int wanted = population.Lines.Sum(l => l.Count);
        CargoShipRecord[] companies = state.CargoShips.Values.Where(s => !s.Owner.StartsWith(PersonRecord.OwnerPrefix)).ToArray();
        Check($"every ship has someone at the controls ({state.CargoShips.Count})", state.CargoShips.Values.All(s => state.People.ContainsKey(Crews.At(s, CrewPost.Pilot) ?? "")));
        Check($"the companies' {companies.Length} have people they employ", companies.Length > 0 && companies.All(s => state.People[Crews.At(s, CrewPost.Pilot)].Employer == s.Owner));
        Check("a free person flies their own", state.CargoShips.Values.Except(companies).All(s => Crews.At(s, CrewPost.Pilot) == s.Owner));
        Check("the free people are as many as set up", state.People.Values.Count(p => p.Livelihood != nameof(Livelihood.Crew)) == wanted);
        PersonRecord[] hired = companies.Select(s => state.People[Crews.At(s, CrewPost.Pilot)]).ToArray();
        double mean = hired.SelectMany(p => p.Skills.Values).Average();
        Check($"each their own name ({hired.Select(p => p.Name).Distinct().Count()} of {hired.Length}) and skills, ordinary on the whole ({mean:0.00})",
              hired.Select(p => p.Name).Distinct().Count() == hired.Length && hired.All(p => p.Skills.Count == 4) && Math.Abs(mean - 0.5) < 0.06);
        GD.Print("     " + string.Join("; ", hired.Take(4).Select(p => $"{p.Name}: {string.Join(" ", p.Skills.Select(s => $"{s.Key} {s.Value:0.00}"))}")));

        double flown = hired.Sum(p => p.Skills["piloting"]);
        for (int i = 0; i < 6 * 120; i++)
        {
            state.Clock += 30;
            CargoShips.Tick(state, book, Account);
        }
        Check($"six hours of work have taught them ({flown:0.000} to {hired.Sum(p => p.Skills["piloting"]):0.000} in all)", hired.Sum(p => p.Skills["piloting"]) > flown);

        CargoShipRecord lost = companies[0];
        string dead = Crews.At(lost, CrewPost.Pilot);
        Crews.Board(lost, "a-player");
        state.Pilot("a-player");
        CargoShips.Lose(state, lost.Id);
        Check("a ship lost, its pilot is dead; a player aboard is not", !state.People.ContainsKey(dead) && state.Pilots.ContainsKey("a-player"));
        int before = state.CrewEver;
        state.CargoShips[lost.Id] = new CargoShipRecord { Id = lost.Id, Model = lost.Model, Owner = lost.Owner, Home = lost.Home, At = lost.Home, NextLook = 1e12 };
        CargoShips.Tick(state, book, Account);
        Check("the ship that takes its place comes with someone new", state.CrewEver > before && Crews.At(state.CargoShips[lost.Id], CrewPost.Pilot) is string next && next != dead);

        CargoShipRecord sold = companies[1];
        state.Sales["ship:x"] = new SaleRecord { Id = "ship:x", Kind = SaleRecord.Ship, Item = sold.Id, Seller = sold.Owner, Asking = 1, Floor = 1, Since = state.Clock, Falls = 1 };
        string buyer = state.Organisations.Keys.First(o => o != sold.Owner);
        Check("a ship sold, its pilot works for the buyer", Solvency.Buy(state.Sales["ship:x"], buyer, state, book, Account) && state.People[Crews.At(sold, CrewPost.Pilot)].Employer == buyer);

        string folder = ProjectSettings.GlobalizePath("user://test_crews");
        UniverseStore.Save(state, folder);
        UniverseState again = UniverseStore.Load(folder);
        Check("kept on disk: who is aboard, at what, and how good they are",
              again.CrewEver == state.CrewEver && again.CargoShips.All(kv => Crews.At(kv.Value, CrewPost.Pilot) == Crews.At(state.CargoShips[kv.Key], CrewPost.Pilot)) &&
              again.People.All(kv => kv.Value.Employer == state.People[kv.Key].Employer && kv.Value.Skills.Count == state.People[kv.Key].Skills.Count));
        // A universe from before: nobody aboard anything
        foreach (CargoShipRecord ship in again.CargoShips.Values)
        {
            ship.Aboard.Clear();
            ship.Manned = false;
        }
        foreach (string id in again.People.Values.Where(p => p.Employer != "").Select(p => p.Id).ToList())
            again.People.Remove(id);
        state = again;
        CargoShips.Tick(state, book, Account);
        Check("a universe saved before there were crews gets them", state.CargoShips.Values.All(s => Crews.At(s, CrewPost.Pilot) != null));
        Directory.Delete(folder, true);
    }

    private void Check(string what, bool ok)
    {
        GD.Print($"{(ok ? "ok  " : "FAIL")} {what}");
        if (!ok)
            _failures++;
    }
}
