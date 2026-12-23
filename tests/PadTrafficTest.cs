using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Xpace.Space;
using Xpace.World;

namespace Xpace.Tests;

/// <summary>
/// How busy the stations' pads are, on the game's own stations, fleets and free people, with no scene loaded: a day of
/// it, and for each station how much of the time no pad would take a small ship, how much of that time a pad stood
/// empty all the same (kept for a ship on its way in, or just left), and how long ships held outside.
///
///   - a pilot who comes at any time finds a pad free at every station most of the time;
///   - no ship holds outside for long.
///
/// Run: Godot --headless --path . res://tests/pad_traffic_test.tscn
/// Exits with 0 if every check passed.
/// </summary>
public partial class PadTrafficTest : Node
{
    private const double Hours = 24, StepSeconds = 5;
    /// <summary>The most of the time a station may be full, and the longest a ship may hold outside it (s).</summary>
    private const double MostFull = 0.15, LongestHold = 900;

    private int _failures;

    public override void _Ready()
    {
        var population = GD.Load<PopulationSpec>("res://assets/people/population.tres");
        StationBook book = StationBook.Read(GD.Load<SectorMap>("res://assets/sectors/map.tres"));
        var state = new UniverseState();
        IAccount Account(string id) => string.IsNullOrEmpty(id) ? null
            : id.StartsWith(PersonRecord.OwnerPrefix) ? state.People.GetValueOrDefault(id)
            : state.Organisation(id, () =>
            {
                Organisation spec = OrganisationCatalog.Find(id);
                return new OrganisationRecord { Id = id, Name = spec.Name, Credits = spec.StartingCredits, Margin = spec.Personality?.Margin ?? 0.15 };
            });
        CargoShips.Population = population;
        CargoShips.Muster(state, book, Account);
        People.Muster(state, population, book, Account);

        var full = book.Stations.ToDictionary(s => s.Id, _ => 0);
        var idle = book.Stations.ToDictionary(s => s.Id, _ => 0);
        var holds = book.Stations.ToDictionary(s => s.Id, _ => new List<double>());
        var since = new Dictionary<string, (string Station, double At)>();
        int steps = 0;
        for (double t = 0; t < Hours * 3600; t += StepSeconds, steps++)
        {
            state.Clock = t;
            CargoShips.Tick(state, book, Account);
            foreach (StationBook.Station s in book.Stations)
            {
                if (s.Pads.Any(p => !CargoShips.Taken(state, s.Id, p.Dock, p.Number)))
                    continue;
                full[s.Id]++;
                if (s.Pads.Any(p => !state.CargoShips.Values.Any(c => c.Phase == CargoShipRecord.Parked && c.At == s.Id && c.Dock == p.Dock && c.Pad == p.Number)))
                    idle[s.Id]++;
            }
            foreach (CargoShipRecord c in state.CargoShips.Values)
                if (c.Phase == CargoShipRecord.Holding && c.SlipDock == 0)
                    since.TryAdd(c.Id, (c.Going, t));
                else if (since.Remove(c.Id, out var held))
                    holds[held.Station].Add(t - held.At);
            foreach (string gone in since.Keys.Where(id => !state.CargoShips.ContainsKey(id)).ToList())
                since.Remove(gone);
        }
        foreach (StationBook.Station s in book.Stations)
        {
            double share = full[s.Id] / (double)steps, longest = holds[s.Id].DefaultIfEmpty().Max();
            GD.Print($"  {s.Id}: {s.Pads.Count} pads, full {share:P1} of the time ({(full[s.Id] == 0 ? 0 : idle[s.Id] / (double)full[s.Id]):P0} of that with an empty pad), " +
                     $"{holds[s.Id].Count} arrivals, held {holds[s.Id].DefaultIfEmpty().Average():0} s on average, {longest:0} s at most");
            Check($"{s.Id} has a pad free most of the time ({share:P1} full)", share <= MostFull);
            Check($"nobody holds long outside {s.Id} ({longest:0} s)", longest <= LongestHold);
        }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private void Check(string what, bool ok)
    {
        GD.Print((ok ? "ok   " : "FAIL ") + what);
        if (!ok)
            _failures++;
    }
}
