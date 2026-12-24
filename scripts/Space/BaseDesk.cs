using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Xpace.World;

namespace Xpace.Space;

/// <summary>What a pilot asks a station's works terminal (<see cref="Do"/>).</summary>
public sealed class BaseRequest
{
    public const string Look = "look", Build = "build", Cancel = "cancel";
    public string Station { get; set; } = "";
    public string Do { get; set; } = Look;
    /// <summary>The module or the base to build, by id.</summary>
    public string What { get; set; } = "";
    /// <summary>For a base: the shape (<see cref="StationShape"/>, by id) and the hull's paint (a path) picked; empty: as the station has.</summary>
    public string Shape { get; set; } = "";
    public string Paint { get; set; } = "";
}

/// <summary>A station's works as a pilot sees them.</summary>
public sealed class BaseView
{
    public string Station { get; set; } = "";
    public string Title { get; set; } = "";
    public string Message { get; set; } = "";
    public string Owner { get; set; } = "";
    /// <summary>The station is the pilot's, and the pilot is at it: they can build.</summary>
    public bool Mine { get; set; }
    public bool Present { get; set; }
    public long Credits { get; set; }
    public int Slots { get; set; }
    public long Upkeep { get; set; }
    /// <summary>Energy made, less what is used, an hour.</summary>
    public double Power { get; set; }
    public List<ModuleLine> Modules { get; set; } = new();
    public SiteView Site { get; set; }
    /// <summary>What the owner can have built: modules, and a bigger base.</summary>
    public List<BuildLine> Choices { get; set; } = new();
}

public sealed class ModuleLine
{
    public string Name { get; set; } = "";
    public string Makes { get; set; } = "";
}

/// <summary>What is being built, and how it goes.</summary>
public sealed class SiteView
{
    public string Name { get; set; } = "";
    public string Stage { get; set; } = "";
    /// <summary>How far along what it is at now is, 0 to 1: its materials coming in, then the work.</summary>
    public double Share { get; set; }
    public bool Building { get; set; }
    public List<MaterialLine> Missing { get; set; } = new();
}

public sealed class MaterialLine
{
    public string Name { get; set; } = "";
    public int Tonnes { get; set; }
    /// <summary>Of those, what is in the station's stores already; or for what is still missing, what the station pays for a tonne.</summary>
    public int Here { get; set; }
    public long Pays { get; set; }
}

public sealed class BuildLine
{
    public string Id { get; set; } = "";
    public bool Base { get; set; }
    public string Name { get; set; } = "";
    public string About { get; set; } = "";
    public string Makes { get; set; } = "";
    public double Hours { get; set; }
    public long Upkeep { get; set; }
    public double Energy { get; set; }
    /// <summary>What the materials still to be bought would cost, about, and the hire of the construction ship (below 0: there is none).</summary>
    public long Materials { get; set; }
    public long Hire { get; set; }
    public List<MaterialLine> Needs { get; set; } = new();
    /// <summary>A base's shape and paint if nothing else is picked.</summary>
    public string Shape { get; set; } = "";
    public string Paint { get; set; } = "";
    /// <summary>Why it can't be built now (empty: it can).</summary>
    public string Why { get; set; } = "";
}

/// <summary>
/// The universe's owner answering works terminals: what a station is made of and what is going up, for anyone; for its
/// owner, at the station, what can be built (<see cref="Construction"/>), what it costs, and one order that sees to it all.
/// </summary>
public static class BaseDesk
{
    public const string Topic = "base";

    public static string Desk(string pilotId, string text)
    {
        BaseRequest request;
        try
        {
            request = JsonSerializer.Deserialize<BaseRequest>(text);
        }
        catch (JsonException)
        {
            return null;
        }
        if (request == null || Universe.Current is not Universe { Book: not null } universe || universe.Book.Find(request.Station) == null)
            return null;
        PilotRecord pilot = universe.State.Pilot(pilotId);
        return JsonSerializer.Serialize(Serve(universe.State, universe.Book, universe.Account, pilot, request, StaffDesk.Present(universe, pilotId, request.Station), universe.OwnerName, () => universe.Touch(pilot)));
    }

    /// <summary>The same on the records alone.</summary>
    public static BaseView Serve(UniverseState state, StationBook book, Func<string, IAccount> account, PilotRecord pilot, BaseRequest request, bool present, Func<string, string> ownerName, Action touch)
    {
        string owner = PilotRecord.OwnerPrefix + pilot.Id;
        StationBook.Station here = book.Find(request.Station);
        CargoShips.Bring(state, here, account);
        string message = "";
        if (request.Do != BaseRequest.Look)
        {
            SiteRecord site = Construction.At(state, here.Id);
            if (!present)
                message = "You have to be at the station.";
            else if (request.Do == BaseRequest.Build)
            {
                StationModule module = BuildCatalog.Current.Modules.FirstOrDefault(m => m?.Id == request.What);
                StationPlan plan = BuildCatalog.Current.Plans.FirstOrDefault(p => p?.Id == request.What);
                message = module != null && !book.Suits(module, here.Sector) ? NoOre
                    : Construction.Order(state, book, here, owner, module, plan, request.Shape, request.Paint) ?? $"{module?.Name ?? plan.Name} ordered. A construction ship will be hired, and the station is buying the materials.";
            }
            else if (request.Do == BaseRequest.Cancel && site != null && site.Owner == owner)
            {
                Construction.CallOff(state, book, site, account);
                message = "Called off. What had come in is in the station's stores.";
            }
            touch();
        }
        return View(state, book, account, pilot, owner, here, present, message, ownerName);
    }

    private const string NoOre = "The rocks here hold none of it.";

    private static BaseView View(UniverseState state, StationBook book, Func<string, IAccount> account, PilotRecord pilot, string owner, StationBook.Station here, bool present, string message, Func<string, string> ownerName)
    {
        StationRecord record = state.Station(here.Id);
        string runs = CargoShips.OwnerOf(state, here);
        var view = new BaseView
        {
            Station = here.Id, Title = string.IsNullOrEmpty(record.Title) ? here.Title : record.Title, Message = message, Owner = ownerName(runs), Mine = runs == owner, Present = present, Credits = pilot.Credits,
            Slots = here.Slots, Upkeep = (long)here.Upkeep, Power = Math.Round(Growth.Power(here), 1),
            Modules = (record.Modules ?? here.Modules.Select(m => m.Id).ToList()).Select(StationModule.Find).Where(m => m != null).Select(m => new ModuleLine { Name = m.Name, Makes = Makes(m) }).ToList(),
        };
        if (Construction.At(state, here.Id) is SiteRecord site)
            view.Site = Site(site, here, record, state, book);
        if (!view.Mine)
            return view;
        string why = view.Site != null ? "One thing is built at a time." : !present ? "You have to be at the station." : "";
        string full = why != "" || Construction.Room(state, here) ? why : "There is no place free: build a bigger base.";
        foreach (StationModule module in BuildCatalog.Current.Modules.Where(m => m != null && book.Suits(m, here.Sector)))
            view.Choices.Add(new BuildLine
            {
                Id = module.Id, Name = module.Name, About = module.About, Makes = Makes(module), Hours = module.BuildHours, Upkeep = (long)module.UpkeepPerHour, Energy = module.Energy,
                Hire = Construction.About(state, book, here, owner, module.BuildHours, account), Why = full,
            }.With(module.Materials, here, record));
        if (BuildCatalog.Current.Bigger(here.Slots) is StationPlan plan)
            view.Choices.Add(new BuildLine
            {
                Id = plan.Id, Base = true, Shape = here.Shape, Paint = here.Paint, Name = plan.Name, Hours = plan.BuildHours, Upkeep = (long)plan.UpkeepPerHour,
                About = $"{plan.About} It goes up beside this one; the modules, the ships and the people move over, and this one is put on sale.",
                Hire = Construction.About(state, book, here, owner, plan.BuildHours, account), Why = why,
            }.With(plan.Materials, here, record));
        foreach (BuildLine line in view.Choices.Where(l => l.Hire < 0 && l.Why == ""))
            line.Why = "Nobody with a construction ship would come here.";
        return view;
    }

    private static BuildLine With(this BuildLine line, RecipePart[] materials, StationBook.Station here, StationRecord record)
    {
        foreach ((string good, double tonnes) in Construction.Tonnes(materials).OrderByDescending(m => m.Value))
        {
            if (GoodsCatalog.Find(good) is not Good what)
                continue;
            int have = (int)Math.Min(tonnes, record.Stock.GetValueOrDefault(good));
            line.Needs.Add(new MaterialLine { Name = what.Name, Tonnes = (int)Math.Ceiling(tonnes), Here = have });
            // Empty shelves make it pay over the odds at first, and less as they fill
            line.Materials += (long)((tonnes - have) * what.BasePrice * 1.3);
        }
        return line;
    }

    private static SiteView Site(SiteRecord site, StationBook.Station here, StationRecord record, UniverseState state, StationBook book)
    {
        CargoShipRecord ship = state.CargoShips.GetValueOrDefault(site.Ship);
        bool there = ship is { Phase: CargoShipRecord.Moored } && ship.At == here.Id;
        double left = Math.Max(0, site.Ready - state.Clock);
        var view = new SiteView
        {
            Name = site.Name, Building = site.Ready > 0, Share = site.Ready > 0 ? 1 - left / Math.Max(1, site.BuildHours * 3600) : site.Share,
            Stage = site.Ready > 0 ? $"Being built: {Time(left)} left"
                : ship == null ? "Waiting for a construction ship to be free"
                : !there ? $"The construction ship {CargoShips.CallsignOf(ship.Id)} is on its way"
                : $"{CargoShips.CallsignOf(ship.Id)} is here and waits for the materials",
        };
        if (site.Ready > 0)
            return view;
        foreach (string good in site.Materials().Keys)
            if (site.Missing(good) is double missing && missing > 0.01 && GoodsCatalog.Find(good) is Good what)
                view.Missing.Add(new MaterialLine
                {
                    Name = what.Name, Tonnes = (int)Math.Ceiling(missing), Pays = here.Goods.FirstOrDefault(g => g.Good.Id == good) is MarketGood line ? Market.SellPrice(record, line) : 0,
                });
        return view;
    }

    private static string Time(double seconds) => seconds >= 3600 ? $"{(int)(seconds / 3600)} h {(int)(seconds % 3600 / 60)} min" : $"{Math.Max(1, (int)(seconds / 60))} min";

    // What comes out of it an hour, and out of what
    private static string Makes(StationModule module)
    {
        if (module.Ships.Length > 0)
            return "Ships";
        if (module.Outfits.Length > 0)
            return string.Join(", ", module.Outfits.Where(o => o?.Item != null).Select(o => o.Item.Model));
        IEnumerable<string> lines = module.Lines.Where(l => l?.Recipe?.Output is Good).Select(l =>
        {
            string from = string.Join(" and ", l.Recipe.Inputs.Where(i => i?.Item is Good).Select(i => $"{i.Amount * l.PerHour:0.#} of {((Good)i.Item).Name.ToLowerInvariant()}"));
            return $"{l.PerHour:0.#}{(l.Recipe.Output is Good { Traded: true } ? " t" : "")} of {((Good)l.Recipe.Output).Name.ToLowerInvariant()} an hour" + (from != "" ? $", out of {from}" : "");
        });
        return string.Join("; ", lines);
    }
}
