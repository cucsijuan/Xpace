using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Xpace.Space;
using Xpace.World;

namespace Xpace.Tests;

/// <summary>
/// Building in space, on records alone:
///
///   - every place of every plan and module of the catalogue can be built: its materials are goods someone makes;
///   - a pilot who owns a station orders a module: a construction ship is hired, sets out, moors beside the station, its
///     materials come in from the station's market, paid by the pilot, and when it is done the station makes more;
///   - the hire is paid at the end, and comes back if the ship is lost or the site is called off;
///   - a bigger base takes over the works, the ships and the people of the old one, and is still there once saved and read;
///   - a company with money builds what is short, and one in trouble is bought whole.
///
/// Run: Godot --headless --path . res://tests/construction_test.tscn
/// Exits with 0 if every check passed.
/// </summary>
public partial class ConstructionTest : Node
{
    private const double StepSeconds = 20;
    private int _failures;
    private SectorMap _map;

    public override void _Ready()
    {
        _map = GD.Load<SectorMap>("res://assets/sectors/map.tres");
        StationBook book = StationBook.Read(_map);
        Catalogue(book);
        Module();
        BiggerBase();
        Companies();
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private static Func<string, IAccount> Accounts(UniverseState state) => id =>
        string.IsNullOrEmpty(id) ? null : id.StartsWith(PilotRecord.OwnerPrefix) ? state.Pilot(id[PilotRecord.OwnerPrefix.Length..])
        : id.StartsWith(PersonRecord.OwnerPrefix) ? state.People.GetValueOrDefault(id)
        : state.Organisation(id, () => new OrganisationRecord { Id = id, Name = id, Credits = OrganisationCatalog.Find(id)?.StartingCredits ?? 0 });

    private void Catalogue(StationBook book)
    {
        HashSet<string> made = book.Stations.SelectMany(s => s.Factories).Select(f => Recipe.IdOf(f.Recipe.Output)).ToHashSet();
        BuildCatalog all = BuildCatalog.Current;
        Check($"what can be built is built of goods someone makes ({all.Modules.Length} modules, {all.Plans.Length} bases)",
              all.Modules.All(m => m.Materials.Length > 0 && Construction.Tonnes(m.Materials).Keys.All(made.Contains)) && all.Plans.All(p => Construction.Tonnes(p.Materials).Keys.All(made.Contains)));
        foreach (StationPlan plan in all.Plans)
        {
            Node station = plan.Scene.Instantiate();
            Check($"{plan.Name}: {plan.Slots} places and {plan.Hangars} hangars, as its scene has ({Construction.Tonnes(plan.Materials).Values.Sum():0} t, {plan.Worth:N0})",
                  station.GetNode<StationModules>("Modules").Slots.Count() == plan.Slots && station.FindChildren("*", "", true, false).OfType<HangarDock>().Count() == plan.Hangars);
            station.Free();
        }
        foreach (StationBook.Station station in book.Stations)
            Check($"{station.Id}'s modules fit where it is ({station.Modules.Length} of {station.Slots})", station.Modules.Length <= station.Slots && station.Modules.All(m => book.Suits(m, station.Sector)));
    }

    private (UniverseState, StationBook, Func<string, IAccount>, string) Mine(string station)
    {
        var state = new UniverseState { Clock = 1 };
        StationBook book = StationBook.Read(_map);
        Func<string, IAccount> account = Accounts(state);
        CargoShips.Muster(state, book, account);
        CargoShips.Tick(state, book, account);
        string me = PilotRecord.OwnerPrefix + "me";
        ((PilotRecord)account(me)).Credits = 5_000_000;
        state.Station(station).Owner = me;
        foreach (CargoShipRecord ship in state.CargoShips.Values.Where(s => s.Home == station))
            ship.Owner = me;
        foreach (OrganisationRecord company in state.Organisations.Values)
            company.BuiltLast = 1e9;                    // only the pilot builds here
        return (state, book, account, me);
    }

    private static void Run(UniverseState state, StationBook book, Func<string, IAccount> account, double hours, Func<bool> until)
    {
        for (double end = state.Clock + hours * 3600; state.Clock < end && !until(); state.Clock += StepSeconds)
        {
            CargoShips.Muster(state, book, account);
            CargoShips.Tick(state, book, account);
        }
    }

    private void Module()
    {
        (UniverseState state, StationBook book, var account, string me) = Mine("QUARTZ");
        StationBook.Station quartz = book.Find("QUARTZ");
        List<CargoShipRecord> builders = state.CargoShips.Values.Where(s => CargoShips.ModelOf(s).Builder).ToList();
        Check($"Dunmore's construction ships lie beside its base, out of its pads ({builders.Count})",
              builders.Count == 2 && builders.All(s => s.Phase == CargoShipRecord.Moored && s.At == "DUNMORE") && builders[0].ContactPoint.DistanceTo(builders[1].ContactPoint) > 400
              && builders.All(s => book.FixOf(s, CargoShips.ModelOf(s), state.Clock) is StationBook.Fix f && f.At.DistanceTo(book.Find("DUNMORE").At) > book.Find("DUNMORE").Radius + 200));
        StationModule module = StationModule.Find("machine_shop");
        int had = state.Station("QUARTZ").Modules.Count;
        Check("someone else can't build there", Construction.Order(state, book, quartz, "miltec", module) != null);
        long about = Construction.About(state, book, quartz, me, module.BuildHours, account);
        Check($"the hire is known beforehand ({about:N0})", about > 0);
        Check("the owner can", Construction.Order(state, book, quartz, me, module) == null && Construction.At(state, "QUARTZ") != null);
        Check("one thing at a time", Construction.Order(state, book, quartz, me, module) != null);
        SiteRecord site = Construction.At(state, "QUARTZ");
        Check("its market asks for what it is built of", module.Materials.All(p => quartz.Goods.Any(g => g.Good.Id == ((Good)p.Item).Id)) && state.Station("QUARTZ").Stock.GetValueOrDefault("sections") == 0);
        long before = account(me).Credits;
        CargoShips.Tick(state, book, account);
        CargoShipRecord ship = state.CargoShips.GetValueOrDefault(site.Ship);
        Check($"a ship is hired, its hire put aside ({site.Fee:N0})", ship != null && site.Fee == about && before - account(me).Credits >= about);
        double began = state.Clock;
        Run(state, book, account, 6, () => ship.Phase == CargoShipRecord.Moored && ship.At == "QUARTZ");
        Check($"it comes ({(state.Clock - began) / 60:0} min) and moors beside the station", ship.Phase == CargoShipRecord.Moored && ship.At == "QUARTZ" && ship.ContactPoint.DistanceTo(quartz.At) > quartz.Radius + 200);
        // Halfway through, as a pilot would, someone brings what is still missing of one good
        Run(state, book, account, 60, () => site.Ready > 0);
        Check($"its materials came in {(state.Clock - began) / 3600:0.0} h ({string.Join(", ", site.Laid.Select(l => $"{l.Key} {l.Value:0}"))}; missing {string.Join(", ", site.Materials().Keys.Where(g => site.Missing(g) > 0).Select(g => $"{g} {site.Missing(g):0}"))})", site.Ready > 0);
        long last = 0, paid = 0;
        Run(state, book, account, module.BuildHours + 1, () =>
        {
            paid = account("dunmore").Credits - last;
            last += paid;
            return Construction.At(state, "QUARTZ") == null;
        });
        Check($"it is built in {(state.Clock - began) / 3600:0.0} h in all, and the station makes machinery",
              state.Station("QUARTZ").Modules.Count == had + 1 && quartz.Factories.Any(f => Recipe.IdOf(f.Recipe.Output) == "machinery"));
        Check($"for {before - account(me).Credits:N0} (materials alone are worth {module.Worth:N0})", before - account(me).Credits < module.Worth * 2.5);
        Check("the builder is paid", paid > about * 0.8 && ship.Site == "");
        Run(state, book, account, 6, () => ship.Phase == CargoShipRecord.Moored && ship.At == "DUNMORE");
        Check("and the ship goes home", ship.Phase == CargoShipRecord.Moored && ship.At == "DUNMORE");

        // Called off, and lost
        Check("another is ordered", Construction.Order(state, book, quartz, me, StationModule.Find("solar_array")) == null);
        CargoShips.Tick(state, book, account);
        site = Construction.At(state, "QUARTZ");
        string first = site.Ship;
        long fee = site.Fee;
        CargoShips.Lose(state, first);
        CargoShips.Tick(state, book, account);
        Check("its ship lost, another is hired", first != "" && site.Ship != "" && site.Ship != first);
        fee = site.Fee;
        long mine = account(me).Credits;
        Construction.CallOff(state, book, site, account);
        Check("called off, the hire comes back", account(me).Credits == mine + fee && Construction.At(state, "QUARTZ") == null && state.CargoShips.Values.All(s => s.Site == ""));
    }

    private void BiggerBase()
    {
        (UniverseState state, StationBook book, var account, string me) = Mine("QUARTZ");
        StationBook.Station quartz = book.Find("QUARTZ");
        List<string> modules = state.Station("QUARTZ").Modules.ToList();
        StationPlan plan = BuildCatalog.Current.Bigger(quartz.Slots);
        Check($"the next size up from {quartz.Slots} places has {plan?.Slots}", plan?.Id == "keel_base");
        Check("it is ordered", Construction.Order(state, book, quartz, me, null, plan) == null);
        SiteRecord site = Construction.At(state, "QUARTZ");
        // Its materials all at once: how they come in is the module's part
        foreach ((string good, double tonnes) in site.Materials())
            state.Station("QUARTZ").Stock[good] = tonnes + 1000;
        double began = state.Clock;
        Run(state, book, account, 40, () => state.Bases.Count > 0);
        Check($"it is built ({(state.Clock - began) / 3600:0.0} h)", state.Bases.Count == 1);
        if (state.Bases.Count == 0)
            return;
        BaseRecord made = state.Bases.Values.First();
        StationBook.Station now = book.Find(made.Id);
        Check($"{made.Title} stands {made.At.DistanceTo(quartz.At):0} m from the old one, with its modules in it",
              now != null && now.Slots == 12 && state.Station(made.Id).Modules.SequenceEqual(modules) && now.Factories.Length > 0 && state.Station("QUARTZ").Modules.Count == 0 && quartz.Factories.Length == 0
              && made.At.DistanceTo(quartz.At) > now.Radius + quartz.Radius);
        Check("the ships work for it", now.Fleet.Length > 0 && !state.CargoShips.Values.Any(s => s.Owner == me && s.Home == "QUARTZ"));
        Check("the old one is on sale, or sold already", state.Sales.ContainsKey($"{SaleRecord.Station}:QUARTZ") || CargoShips.OwnerOf(state, quartz) != me);
        Check("and its owner's", CargoShips.OwnerOf(state, now) == me);
        string folder = Path.Combine(Path.GetTempPath(), $"xpace-construction-{System.Environment.ProcessId}");
        UniverseStore.Save(state, folder);
        UniverseState read = UniverseStore.Load(folder);
        Directory.Delete(folder, true);
        StationBook fresh = StationBook.Read(_map);
        fresh.Fit(read);
        Check("saved and read, it is still there", fresh.Find(made.Id) is StationBook.Station again && again.At.DistanceTo(now.At) < 1 && again.Fleet.Length == now.Fleet.Length && again.Factories.Length == now.Factories.Length && fresh.Find("QUARTZ").Fleet.Length == 0);
        Run(read, fresh, Accounts(read), 3, () => false);
        Check("and the universe goes on", read.CargoShips.Values.All(s => s.Phase != ""));
    }

    private void Companies()
    {
        (UniverseState state, StationBook book, var account, string _) = Mine("QUARTZ");
        // Everyone who uses machinery is out of it, and one company hears of it
        var hkp = (OrganisationRecord)account("hkp");
        hkp.BuiltLast = -1e9;
        hkp.Credits = 20_000_000;
        state.NextGrowth = 0;
        foreach (StationBook.Station station in book.Stations.Where(s => Market.Net("metals", s.Goods, s.Factories) < 0))
        {
            state.Station(station.Id).Stock["metals"] = 1;
            hkp.Known[station.Id] = MarketNews.Report(station, state.Station(station.Id), state.Clock);
        }
        StationBook.Station mine = book.Find("KESTREL");
        state.Station("KESTREL").Stock["iron_ore"] = 400;
        hkp.Known["KESTREL"] = MarketNews.Report(mine, state.Station("KESTREL"), state.Clock);
        double pays = Growth.Payback(hkp, book.Find("HKP"), StationModule.Find("metal_works"), state, book);
        Check($"with metals short, a metal works pays for itself in {pays:0} h", pays < 200);
        Growth.Work(state, book, account);
        Check("it doesn't jump at it", state.Sites.Count == 0 && hkp.Mulling == "metals");
        state.Clock += 25 * 3600;
        Growth.Work(state, book, account);
        SiteRecord site = state.Sites.Values.FirstOrDefault(s => s.Owner == "hkp");
        Check($"and it has something built ({site?.Name} at {site?.Station})", site != null);

        // One in trouble is taken over
        var stillwater = (OrganisationRecord)account("stillwater_mining");
        stillwater.Credits = 10;
        state.Clock += 40 * 3600;
        stillwater.BrokeSince = state.Clock - 30 * 3600;
        state.NextGrowth = 0;
        foreach (OrganisationRecord o in state.Organisations.Values)
            o.BuiltLast = 1e9;
        Growth.Work(state, book, account);
        string owner = CargoShips.OwnerOf(state, book.Find("LODE"));
        Check($"a company in trouble is bought whole ({owner} has Stillwater's)", stillwater.TakenOverBy != "" && owner == stillwater.TakenOverBy && !state.CargoShips.Values.Any(s => s.Owner == "stillwater_mining"));
    }

    private void Check(string what, bool ok)
    {
        GD.Print(ok ? $"ok    {what}" : $"FAIL  {what}");
        if (!ok)
            _failures++;
    }
}
