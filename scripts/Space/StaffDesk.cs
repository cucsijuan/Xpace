using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;
using Xpace.World;

namespace Xpace.Space;

/// <summary>What a pilot asks a station's personnel terminal (<see cref="Do"/>).</summary>
public sealed class StaffRequest
{
    public const string Look = "look", Hire = "hire", Build = "build", Cancel = "cancel", Buy = "buy";
    public string Station { get; set; } = "";
    public string Do { get; set; } = Look;
    /// <summary>Who to hire, and the order on a yard, sale or model.</summary>
    public string Person { get; set; } = "";
    public string Ship { get; set; } = "";
}

/// <summary>A station's personnel terminal as a pilot sees it.</summary>
public sealed class StaffView
{
    public string Station { get; set; } = "";
    public string Title { get; set; } = "";
    public string Message { get; set; } = "";
    public long Credits { get; set; }
    public bool Present { get; set; }
    /// <summary>What all the pilot's people are paid an hour.</summary>
    public long Payroll { get; set; }
    public List<PersonLine> Candidates { get; set; } = new();
    public List<YardLine> Yard { get; set; } = new();
    /// <summary>The stations that build ships, by name.</summary>
    public List<string> Yards { get; set; } = new();
}

public sealed class PersonLine
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>Their character, by name.</summary>
    public string Nature { get; set; } = "";
    /// <summary>How good they are at each skill, 0 to 100, by the skill's name.</summary>
    public Dictionary<string, int> Skills { get; set; } = new();
    /// <summary>What they ask an hour (below 0: they won't).</summary>
    public long Wage { get; set; }
}

/// <summary>A ship to be had: a model built here, one on sale, or one of the pilot's on the slip.</summary>
public sealed class YardLine
{
    public const string New = "new", Used = "used", OnOrder = "on order";
    public string Id { get; set; } = "";
    public string Kind { get; set; } = New;
    public string Name { get; set; } = "";
    public string About { get; set; } = "";
    public long Price { get; set; }
    public bool Can { get; set; }
}

public sealed class PlaceLine
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
}

/// <summary>
/// The universe's owner answering personnel terminals: a pilot present at the station hires whoever looks for work there
/// (<see cref="Staff"/>) and gets ships there: ordered from its yard, or used ones. What people and ships are told, and who
/// goes aboard which, goes through a fleet card (<see cref="FleetDesk"/>).
/// </summary>
public static class StaffDesk
{
    public const string Topic = "staff";

    public static string Desk(string pilotId, string text)
    {
        StaffRequest request;
        try
        {
            request = JsonSerializer.Deserialize<StaffRequest>(text);
        }
        catch (JsonException)
        {
            return null;
        }
        if (request == null || Universe.Current is not Universe { Book: not null } universe || universe.Book.Find(request.Station) == null)
            return null;
        return JsonSerializer.Serialize(Serve(universe, universe.State.Pilot(pilotId), request));
    }

    public static StaffView Serve(Universe universe, PilotRecord pilot, StaffRequest request)
    {
        return Serve(universe.State, universe.Book, universe.Population?.Crew, universe.Account, pilot, request, Present(universe, pilot.Id, request.Station), universe.NameOf, () => universe.Touch(pilot));
    }

    /// <summary>The pilot is at the station: docked, in one of its hangars, or on foot there.</summary>
    public static bool Present(Universe universe, string pilotId, string station)
    {
        if (string.IsNullOrEmpty(station))
            return false;
        StationRadio radio = StationRadio.Called(station);
        Node3D ship = universe.ShipOf(pilotId);
        return radio?.DockedHere(ship) == true || radio?.Inside(ship) == true || universe.OnFootAt(pilotId) == station;
    }

    /// <summary>The same on the records alone.</summary>
    public static StaffView Serve(UniverseState state, StationBook book, CrewSpec crew, Func<string, IAccount> account, PilotRecord pilot, StaffRequest request, bool present, Func<string, string> nameOf, Action touch)
    {
        string owner = PilotRecord.OwnerPrefix + pilot.Id;
        PersonRecord person = state.People.GetValueOrDefault(request.Person ?? "");
        StationBook.Station here = book.Find(request.Station);
        string message = "";
        if (request.Do != StaffRequest.Look)
        {
            message = request.Do switch
            {
                StaffRequest.Hire when !present => AtStation,
                StaffRequest.Hire when crew == null || person?.Ashore != request.Station => "Not looking for work here any more.",
                StaffRequest.Hire => Staff.SignOn(person, owner, state, crew, account) ?? $"{person.Name} works for you now, and waits here for a ship (see the fleet terminal).",
                StaffRequest.Build when !present => AtStation,
                StaffRequest.Build => OrderShip(pilot, owner, here, request.Ship, state),
                StaffRequest.Cancel => Cancel(owner, request.Ship, state),
                StaffRequest.Buy when !present => AtStation,
                StaffRequest.Buy => BuyUsed(owner, request.Ship, state, book, account),
                _ => "",
            };
            touch();
        }
        return View(state, book, crew, account, pilot, owner, here, present, message, nameOf);
    }

    private const string AtStation = "You have to be at the station.", NotYours = "Not one of yours.";

    private static string OrderShip(PilotRecord pilot, string owner, StationBook.Station yard, string path, UniverseState state)
    {
        if (ForSale(yard).FirstOrDefault(m => m.ResourcePath == path) is not ShipModel model)
            return "Not built here.";
        string id = $"{pilot.Id}-S{++pilot.ShipsOrdered}";
        state.ShipOrders[id] = new ShipOrderRecord
        {
            Id = id, Model = path, Owner = owner, Home = yard.Id, Yard = yard.Id, Private = true,
            Fittings = model.Hull.Fitting.Where(f => f.Value != null).ToDictionary(f => f.Key, f => f.Value.ResourcePath),
        };
        return "Ordered. You pay when the yard has the materials and the parts, and starts on it.";
    }

    private static string Cancel(string owner, string id, UniverseState state)
    {
        if (!state.ShipOrders.TryGetValue(id ?? "", out ShipOrderRecord order) || order.Owner != owner || !order.Private)
            return NotYours;
        if (order.Ready > 0)
            return "It is paid and on the slip.";
        CargoShips.CallOff(state, order);
        return "Order cancelled.";
    }

    private static string BuyUsed(string owner, string id, UniverseState state, StationBook book, Func<string, IAccount> account)
    {
        if (!state.Sales.TryGetValue(id ?? "", out SaleRecord sale) || sale.Kind != SaleRecord.Ship || sale.Seller == owner)
            return "Not on sale any more.";
        return Solvency.Buy(sale, owner, state, book, account) ? "Yours, with whoever flies it." : "You haven't the money.";
    }

    // What a pilot can have built for themselves: what carries cargo, which they can give orders to
    private static IEnumerable<ShipModel> ForSale(StationBook.Station yard) =>
        (yard?.Shipyard ?? Array.Empty<ShipModel>()).Where(m => m is { Escort: false, Scout: false, Builder: false, Hull: not null, Recipe: not null } && m.Hull.CargoCapacity > 0);

    private static StaffView View(UniverseState state, StationBook book, CrewSpec crew, Func<string, IAccount> account, PilotRecord pilot, string owner, StationBook.Station here, bool present, string message, Func<string, string> nameOf)
    {
        var view = new StaffView
        {
            Station = here.Id, Title = nameOf(here.Id), Message = message, Credits = pilot.Credits, Present = present,
            Payroll = (long)Staff.Payroll(owner, state),
            Yards = book.Stations.Where(s => ForSale(s).Any()).Select(s => nameOf(s.Id)).ToList(),
        };
        if (crew != null)
            foreach (PersonRecord p in Staff.Candidates(state, here.Id))
                view.Candidates.Add(Line(p, Staff.Asks(p, owner, crew, state.Clock)));
        foreach (ShipModel m in ForSale(here))
        {
            long price = CargoShips.PriceOf(m, here, state, book, account);
            view.Yard.Add(new YardLine
            {
                Id = m.ResourcePath, Kind = YardLine.New, Name = m.Name, Price = price, Can = present,
                About = $"holds {m.Hull.CargoCapacity} t, {m.BuildHours:0} h to build once the parts are in",
            });
        }
        foreach (SaleRecord sale in state.Sales.Values.Where(x => x.Kind == SaleRecord.Ship && x.Seller != owner).OrderBy(x => x.Id, StringComparer.Ordinal))
            if (state.CargoShips.GetValueOrDefault(sale.Item) is CargoShipRecord used && CargoShips.ModelOf(used) is { Escort: false, Scout: false, Builder: false } model)
                view.Yard.Add(new YardLine
                {
                    Id = sale.Id, Kind = YardLine.Used, Name = $"{model.Name} {CargoShips.CallsignOf(used.Id)}, used", Price = sale.PriceAt(state.Clock),
                    About = Doing(used, nameOf), Can = present && pilot.Credits >= sale.PriceAt(state.Clock),
                });
        foreach (ShipOrderRecord order in state.ShipOrders.Values.Where(o => o.Owner == owner && o.Private).OrderBy(o => o.Id, StringComparer.Ordinal))
            view.Yard.Add(new YardLine
            {
                Id = order.Id, Kind = YardLine.OnOrder, Name = $"{(ResourceLoader.Exists(order.Model) ? Xpace.World.ResourceCache.Load<ShipModel>(order.Model)?.Name : "Ship")}, on order",
                About = order.Ready == 0 ? $"{nameOf(order.Yard)}: waiting for {(order.Lacks == "" ? "your money" : order.Lacks)}"
                    : order.Ready > state.Clock ? $"{nameOf(order.Yard)}: ready in {(order.Ready - state.Clock) / 3600:0.0} h" : $"{nameOf(order.Yard)}: ready, waiting for a pad",
                Can = order.Ready == 0,
            });
        return view;
    }

    private static PersonLine Line(PersonRecord p, long wage) => new()
    {
        Id = p.Id, Name = p.Name, Nature = p.Personality?.Name ?? "", Wage = wage,
        Skills = SkillCatalog.All.Skills.ToDictionary(s => s.Name, s => (int)Math.Round(Crews.Level(p, s.Id) * 100)),
    };

    private static string Doing(CargoShipRecord s, Func<string, string> nameOf)
    {
        string load = s.Tonnes > 0 ? $", {s.Tonnes} t of {GoodsCatalog.Find(s.Good)?.Name ?? s.Good}" : "";
        return s.Phase == CargoShipRecord.Parked ? $"at {nameOf(s.At)}{load}" : s.Phase == CargoShipRecord.Loose ? "in a fight" : $"on its way to {nameOf(s.Going)}{load}";
    }
}
