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
    public const string Look = "look", Hire = "hire", Dismiss = "dismiss", Assign = "assign", Relieve = "relieve", Order = "order",
                        Build = "build", Cancel = "cancel", Buy = "buy", KeepBack = "keep back";
    public string Station { get; set; } = "";
    public string Do { get; set; } = Look;
    /// <summary>The person, and the ship, order on a yard, sale or model.</summary>
    public string Person { get; set; } = "";
    public string Ship { get; set; } = "";
    /// <summary>For <see cref="Order"/>: what (<see cref="CargoShipRecord.Orders"/>) and at which station; for <see cref="KeepBack"/>: how much.</summary>
    public string Orders { get; set; } = "";
    public string To { get; set; } = "";
    public long Credits { get; set; }
}

/// <summary>A station's personnel terminal as a pilot sees it.</summary>
public sealed class StaffView
{
    public string Station { get; set; } = "";
    public string Title { get; set; } = "";
    public string Message { get; set; } = "";
    public long Credits { get; set; }
    public long KeepBack { get; set; }
    public bool Present { get; set; }
    /// <summary>What all the pilot's people are paid an hour.</summary>
    public long Payroll { get; set; }
    public bool HasCrewDisk { get; set; }
    public List<PersonLine> Candidates { get; set; } = new();
    public List<PersonLine> Mine { get; set; } = new();
    public List<OwnShipLine> Ships { get; set; } = new();
    public List<YardLine> Yard { get; set; } = new();
    /// <summary>The stations that build ships, by name.</summary>
    public List<string> Yards { get; set; } = new();
    public List<PlaceLine> Places { get; set; } = new();
    public List<string> Notices { get; set; } = new();
}

public sealed class PersonLine
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>Their character, by name.</summary>
    public string Nature { get; set; } = "";
    /// <summary>How good they are at each skill, 0 to 100, by the skill's name.</summary>
    public Dictionary<string, int> Skills { get; set; } = new();
    /// <summary>What they ask (below 0: they won't) or are paid an hour, and what they are owed.</summary>
    public long Wage { get; set; }
    public long Owed { get; set; }
    public string Where { get; set; } = "";
    /// <summary>They wait ashore at the terminal's station.</summary>
    public bool Here { get; set; }
    public bool CanDismiss { get; set; }
}

public sealed class OwnShipLine
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Pilot { get; set; } = "";
    public string Doing { get; set; } = "";
    public string Orders { get; set; } = "";
    public string To { get; set; } = "";
    public long Earned { get; set; }
    public int Hull { get; set; }
    /// <summary>It stands at the terminal's station: people can get on and off.</summary>
    public bool Here { get; set; }
    /// <summary>It is the pilot's to order (not one of a station's fleet).</summary>
    public bool Own { get; set; }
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
/// (<see cref="Staff"/>), puts them aboard ships of their own that stand there, and orders ships from its yard; orders to
/// ships already out, and letting people go, are given from any terminal.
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
        StationRadio radio = StationRadio.Called(request.Station);
        Node3D ship = universe.ShipOf(pilot.Id);
        bool present = radio?.DockedHere(ship) == true || radio?.Inside(ship) == true || universe.OnFootAt(pilot.Id) == request.Station;
        return Serve(universe.State, universe.Book, universe.Population?.Crew, universe.Account, pilot, request, present, universe.NameOf, () => universe.Touch(pilot));
    }

    /// <summary>The same on the records alone.</summary>
    public static StaffView Serve(UniverseState state, StationBook book, CrewSpec crew, Func<string, IAccount> account, PilotRecord pilot, StaffRequest request, bool present, Func<string, string> nameOf, Action touch)
    {
        string owner = PilotRecord.OwnerPrefix + pilot.Id;
        PersonRecord person = state.People.GetValueOrDefault(request.Person ?? "");
        CargoShipRecord ship = state.CargoShips.GetValueOrDefault(request.Ship ?? "") is { } s && s.Owner == owner && s.Orders != "" ? s : null;
        StationBook.Station here = book.Find(request.Station);
        bool mine = person?.Employer == owner;
        string message = "";
        if (request.Do != StaffRequest.Look)
        {
            message = request.Do switch
            {
                StaffRequest.Hire when !present => AtStation,
                StaffRequest.Hire when crew == null || person?.Ashore != request.Station => "Not looking for work here any more.",
                StaffRequest.Hire => Staff.SignOn(person, owner, state, crew, account) ?? $"{person.Name} works for you now, and waits here for a ship.",
                StaffRequest.Dismiss when !mine => NotYours,
                StaffRequest.Dismiss => Staff.Dismiss(person, state, account) ?? $"{person.Name} no longer works for you.",
                StaffRequest.Assign when !present => AtStation,
                StaffRequest.Assign when ship?.At != request.Station => NotHere,
                StaffRequest.Assign => Staff.Assign(person, ship, state) ?? Boarded(ship, person, pilot, state),
                StaffRequest.Relieve when !present => AtStation,
                StaffRequest.Relieve when ship?.At != request.Station => NotHere,
                StaffRequest.Relieve => Staff.Relieve(ship, state) ?? "The pilot got off, and waits here.",
                StaffRequest.Order => GiveOrders(ship, request, state, book),
                StaffRequest.Build when !present => AtStation,
                StaffRequest.Build => OrderShip(pilot, owner, here, request.Ship, state),
                StaffRequest.Cancel => Cancel(owner, request.Ship, state),
                StaffRequest.Buy when !present => AtStation,
                StaffRequest.Buy => BuyUsed(owner, request.Ship, state, book, account),
                StaffRequest.KeepBack => Keep(pilot, request.Credits),
                _ => "",
            };
            touch();
        }
        return View(state, book, crew, account, pilot, owner, here, present, message, nameOf);
    }

    private const string AtStation = "You have to be at the station.", NotYours = "Not one of yours.", NotHere = "That ship isn't standing here.";

    // They bring what the owner knows of markets aboard, to start with
    private static string Boarded(CargoShipRecord ship, PersonRecord person, PilotRecord pilot, UniverseState state)
    {
        foreach ((string station, StationNews news) in pilot.Known)
            if (!ship.News.TryGetValue(station, out StationNews old) || old.AsOf < news.AsOf)
                ship.News[station] = news;
        return $"{person.Name} has the controls.";
    }

    private static string GiveOrders(CargoShipRecord ship, StaffRequest request, UniverseState state, StationBook book)
    {
        if (ship == null)
            return NotYours;
        bool place = request.Orders is CargoShipRecord.Supply or CargoShipRecord.GoTo;
        if (request.Orders is not (CargoShipRecord.Hold or CargoShipRecord.Trade) && !place || place && book.Find(request.To) == null)
            return "Orders to where?";
        if (request.Orders is CargoShipRecord.Trade or CargoShipRecord.Supply && (CargoShips.ModelOf(ship)?.Hull.CargoCapacity ?? 0) <= 0)
            return "It has no hold to trade with.";
        ship.Orders = request.Orders;
        ship.OrderStation = place ? request.To : "";
        ship.NextLook = Math.Min(ship.NextLook, state.Clock);
        return ship.Phase == CargoShipRecord.Parked ? "Orders given." : "Orders given: once it is where it is going.";
    }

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
        return "Ordered. You pay when the yard has the materials and starts on it.";
    }

    private static string Cancel(string owner, string id, UniverseState state)
    {
        if (!state.ShipOrders.TryGetValue(id ?? "", out ShipOrderRecord order) || order.Owner != owner || !order.Private)
            return NotYours;
        if (order.Ready > 0)
            return "It is paid and on the slip.";
        state.ShipOrders.Remove(id);
        return "Order cancelled.";
    }

    private static string BuyUsed(string owner, string id, UniverseState state, StationBook book, Func<string, IAccount> account)
    {
        if (!state.Sales.TryGetValue(id ?? "", out SaleRecord sale) || sale.Kind != SaleRecord.Ship || sale.Seller == owner)
            return "Not on sale any more.";
        return Solvency.Buy(sale, owner, state, book, account) ? "Yours, with whoever flies it." : "You haven't the money.";
    }

    private static string Keep(PilotRecord pilot, long credits)
    {
        pilot.KeepBack = Math.Max(0, credits);
        return $"Your ships leave you {pilot.KeepBack:N0} cr.";
    }

    // What a pilot can have built for themselves: what carries cargo, which they can give orders to
    private static IEnumerable<ShipModel> ForSale(StationBook.Station yard) =>
        (yard?.Shipyard ?? Array.Empty<ShipModel>()).Where(m => m is { Escort: false, Scout: false, Hull: not null, Recipe: not null } && m.Hull.CargoCapacity > 0);

    private static StaffView View(UniverseState state, StationBook book, CrewSpec crew, Func<string, IAccount> account, PilotRecord pilot, string owner, StationBook.Station here, bool present, string message, Func<string, string> nameOf)
    {
        var view = new StaffView
        {
            Station = here.Id, Title = nameOf(here.Id), Message = message, Credits = pilot.Credits, KeepBack = pilot.KeepBack, Present = present,
            Payroll = (long)Staff.Payroll(owner, state), HasCrewDisk = state.CrewDisks.GetValueOrDefault(pilot.Id)?.Count > 0,
            Notices = Enumerable.Reverse(pilot.Notices).Take(5).Select(n => $"{Ago(state.Clock - n.Clock)}: {n.Text}").ToList(),
            Yards = book.Stations.Where(s => ForSale(s).Any()).Select(s => nameOf(s.Id)).ToList(),
            Places = book.Stations.Select(s => new PlaceLine { Id = s.Id, Name = nameOf(s.Id) }).ToList(),
        };
        if (crew != null)
            foreach (PersonRecord p in Staff.Candidates(state, here.Id))
                view.Candidates.Add(Line(p, Staff.Asks(p, owner, crew, state.Clock), "", true));
        foreach (PersonRecord p in Staff.Of(state, owner))
        {
            CargoShipRecord on = Staff.ShipOf(p, state);
            view.Mine.Add(Line(p, p.Wage, on != null ? $"{CargoShips.ModelOf(on)?.Name} {CargoShips.CallsignOf(on.Id)}" : $"waiting at {nameOf(p.Ashore)}", on == null && p.Ashore == here.Id,
                on == null || on.Phase == CargoShipRecord.Parked));
        }
        foreach (CargoShipRecord s in state.CargoShips.Values.Where(s => s.Owner == owner).OrderBy(s => s.Id, StringComparer.Ordinal))
            view.Ships.Add(new OwnShipLine
            {
                Id = s.Id, Name = $"{CargoShips.ModelOf(s)?.Name} {CargoShips.CallsignOf(s.Id)}", Own = s.Orders != "",
                Pilot = state.People.GetValueOrDefault(Crews.At(s, CrewPost.Pilot) ?? "")?.Name ?? "",
                Doing = Doing(s, nameOf), Orders = s.Orders, To = s.OrderStation, Earned = s.Earned, Hull = (int)Math.Round(s.Hull * 100),
                Here = s.Phase == CargoShipRecord.Parked && s.At == here.Id,
            });
        foreach (ShipModel m in ForSale(here))
        {
            long price = CargoShips.PriceOf(m, here, state, book, account);
            view.Yard.Add(new YardLine
            {
                Id = m.ResourcePath, Kind = YardLine.New, Name = m.Name, Price = price, Can = present,
                About = $"holds {m.Hull.CargoCapacity} t, {m.BuildHours:0} h to build once the materials are in",
            });
        }
        foreach (SaleRecord sale in state.Sales.Values.Where(x => x.Kind == SaleRecord.Ship && x.Seller != owner).OrderBy(x => x.Id, StringComparer.Ordinal))
            if (state.CargoShips.GetValueOrDefault(sale.Item) is CargoShipRecord used && CargoShips.ModelOf(used) is { Escort: false, Scout: false } model)
                view.Yard.Add(new YardLine
                {
                    Id = sale.Id, Kind = YardLine.Used, Name = $"{model.Name} {CargoShips.CallsignOf(used.Id)}, used", Price = sale.PriceAt(state.Clock),
                    About = Doing(used, nameOf), Can = present && pilot.Credits >= sale.PriceAt(state.Clock),
                });
        foreach (ShipOrderRecord order in state.ShipOrders.Values.Where(o => o.Owner == owner && o.Private).OrderBy(o => o.Id, StringComparer.Ordinal))
            view.Yard.Add(new YardLine
            {
                Id = order.Id, Kind = YardLine.OnOrder, Name = $"{(ResourceLoader.Exists(order.Model) ? Xpace.World.ResourceCache.Load<ShipModel>(order.Model)?.Name : "Ship")}, on order",
                About = order.Ready == 0 ? $"{nameOf(order.Yard)}: waiting for materials or your money"
                    : order.Ready > state.Clock ? $"{nameOf(order.Yard)}: ready in {(order.Ready - state.Clock) / 3600:0.0} h" : $"{nameOf(order.Yard)}: ready, waiting for a pad",
                Can = order.Ready == 0,
            });
        return view;
    }

    private static PersonLine Line(PersonRecord p, long wage, string where, bool here, bool dismiss = false) => new()
    {
        Id = p.Id, Name = p.Name, Nature = p.Personality?.Name ?? "", Wage = wage, Owed = (long)p.Owed, Where = where, Here = here, CanDismiss = dismiss,
        Skills = SkillCatalog.All.Skills.ToDictionary(s => s.Name, s => (int)Math.Round(Crews.Level(p, s.Id) * 100)),
    };

    private static string Doing(CargoShipRecord s, Func<string, string> nameOf)
    {
        string load = s.Tonnes > 0 ? $", {s.Tonnes} t of {GoodsCatalog.Find(s.Good)?.Name ?? s.Good}" : "";
        return s.Phase == CargoShipRecord.Parked ? $"at {nameOf(s.At)}{load}" : s.Phase == CargoShipRecord.Loose ? "in a fight" : $"on its way to {nameOf(s.Going)}{load}";
    }

    private static string Ago(double seconds) => seconds < 3600 ? $"{Math.Max(0, seconds) / 60:0} min ago" : $"{seconds / 3600:0} h ago";
}
