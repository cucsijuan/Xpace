using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;
using Xpace.World;

namespace Xpace.Space;

/// <summary>What a pilot asks through a fleet card (<see cref="Do"/>).</summary>
public sealed class FleetRequest
{
    public const string Look = "look", Order = "order", Assign = "assign", Relieve = "relieve", Dismiss = "dismiss", KeepBack = "keep back";
    /// <summary>The station whose terminal it is; empty: the pilot's own ship.</summary>
    public string Station { get; set; } = "";
    public string Do { get; set; } = Look;
    public string Ship { get; set; } = "";
    public string Person { get; set; } = "";
    /// <summary>For <see cref="Order"/>: what (<see cref="CargoShipRecord.Orders"/>) and at which station; for <see cref="KeepBack"/>: how much.</summary>
    public string Orders { get; set; } = "";
    public string To { get; set; } = "";
    public long Credits { get; set; }
}

/// <summary>A pilot's ships and people as they know them, and the map to show them on.</summary>
public sealed class FleetView
{
    public string Station { get; set; } = "";
    public string Title { get; set; } = "";
    /// <summary>The sector it is asked from.</summary>
    public string Sector { get; set; } = "";
    public string Message { get; set; } = "";
    public long Credits { get; set; }
    public long KeepBack { get; set; }
    public long Payroll { get; set; }
    /// <summary>The pilot is at the station: people can get on and off, and the crews be given a diskette.</summary>
    public bool Present { get; set; }
    public bool HasCrewDisk { get; set; }
    public List<FleetShip> Ships { get; set; } = new();
    public List<FleetHand> People { get; set; } = new();
    public List<FleetNotice> News { get; set; } = new();
    public List<FleetPlace> Places { get; set; } = new();
    /// <summary>The sectors, by id and name.</summary>
    public List<PlaceLine> Sectors { get; set; } = new();
}

/// <summary>One of the pilot's ships, as its last report told.</summary>
public sealed class FleetShip
{
    public string Id { get; set; } = "";
    public string Callsign { get; set; } = "";
    public string Model { get; set; } = "";
    /// <summary>It takes the pilot's orders (not one of a station's fleet).</summary>
    public bool Own { get; set; }
    /// <summary>It stands at the terminal's station.</summary>
    public bool Here { get; set; }
    /// <summary>How old the report is, and how long until the orders sent get to it (below 0: none on their way), seconds.</summary>
    public double Age { get; set; }
    public double Telling { get; set; } = -1;
    public ShipReport Report { get; set; }
}

/// <summary>Someone who works for the pilot.</summary>
public sealed class FleetHand
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Nature { get; set; } = "";
    /// <summary>How good they are at each skill, 0 to 100, in the catalog's order.</summary>
    public List<int> Skills { get; set; } = new();
    public long Wage { get; set; }
    public long Owed { get; set; }
    /// <summary>The ship they are aboard, or the station they wait at.</summary>
    public string Ship { get; set; } = "";
    public string Ashore { get; set; } = "";
    /// <summary>They wait at the terminal's station.</summary>
    public bool Here { get; set; }
}

public sealed class FleetNotice
{
    public double Age { get; set; }
    public string Text { get; set; } = "";
}

/// <summary>A place on the map.</summary>
public sealed class FleetPlace
{
    public const int Station = 1, Gate = 2, Beacon = 3;
    public string Id { get; set; } = "";
    public string Callsign { get; set; } = "";
    public string Name { get; set; } = "";
    public int Kind { get; set; }
    public string Sector { get; set; } = "";
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }
}

/// <summary>
/// The universe's owner answering fleet cards (<see cref="Xpace.Ship.FleetDevice"/>), aboard the pilot's ship and on a
/// station's terminal. It shows a pilot's ships as they were last heard (<see cref="FleetNet"/>), and what they are told
/// goes by radio too. Putting people aboard and taking them off is done at the station they are at.
/// </summary>
public static class FleetDesk
{
    public const string Topic = "fleet";
    public const int NoticesShown = 10;

    public static string Desk(string pilotId, string text)
    {
        FleetRequest request;
        try
        {
            request = JsonSerializer.Deserialize<FleetRequest>(text);
        }
        catch (JsonException)
        {
            return null;
        }
        if (request == null || Universe.Current is not Universe { Book: not null } universe)
            return null;
        PilotRecord pilot = universe.State.Pilot(pilotId);
        FleetView view = Serve(universe.State, universe.Book, universe.Account, pilot, request, StaffDesk.Present(universe, pilotId, request.Station),
            universe.NameOf, universe.CallsignOf, () => universe.Touch(pilot));
        return JsonSerializer.Serialize(view);
    }

    /// <summary>The same on the records alone.</summary>
    public static FleetView Serve(UniverseState state, StationBook book, Func<string, IAccount> account, PilotRecord pilot, FleetRequest request, bool present, Func<string, string> nameOf, Func<string, string> callsignOf, Action touch)
    {
        string owner = PilotRecord.OwnerPrefix + pilot.Id, message = "";
        StationBook.Station here = book.Find(request.Station);
        present &= here != null;
        if (request.Do != FleetRequest.Look)
        {
            message = Act(request, pilot, owner, present, state, book, account) ?? "";
            touch();
        }
        FleetNet.Work(state, book, account, pilot.Id);
        FleetRecord fleet = FleetNet.Of(state, pilot.Id);
        var view = new FleetView
        {
            Station = here?.Id ?? "", Title = here != null ? nameOf(here.Id) : "", Sector = here?.Sector ?? fleet.Sector, Message = message,
            Credits = pilot.Credits, KeepBack = pilot.KeepBack, Payroll = (long)Staff.Payroll(owner, state), Present = present,
            HasCrewDisk = state.CrewDisks.GetValueOrDefault(pilot.Id)?.Count > 0,
            Sectors = book.Space.Keys.Select(s => new PlaceLine { Id = s, Name = book.SectorTitle(s) }).ToList(),
            News = Enumerable.Reverse(pilot.Notices).Where(n => n.Arrives >= 0 && n.Arrives <= state.Clock).Take(NoticesShown)
                .Select(n => new FleetNotice { Age = Math.Max(0, state.Clock - n.Clock), Text = n.Text }).ToList(),
        };
        foreach (KnownShip known in fleet.Ships.Values.Where(k => k.Last != null).OrderBy(k => k.Id, StringComparer.Ordinal))
        {
            CargoShipRecord ship = state.CargoShips.GetValueOrDefault(known.Id);
            FleetMessage told = fleet.Messages.FirstOrDefault(m => m.Ship == known.Id);
            view.Ships.Add(new FleetShip
            {
                Id = known.Id, Callsign = CargoShips.CallsignOf(known.Id), Model = ModelName(known.Model), Own = known.Last.Orders != "",
                Here = present && ship?.Phase == CargoShipRecord.Parked && ship.At == here.Id, Report = known.Last,
                Age = Math.Max(0, state.Clock - known.Last.Sent), Telling = told == null ? -1 : Math.Max(0, told.Arrives - state.Clock),
            });
        }
        foreach (PersonRecord p in Staff.Of(state, owner))
        {
            CargoShipRecord on = Staff.ShipOf(p, state);
            view.People.Add(new FleetHand
            {
                Id = p.Id, Name = p.Name, Nature = p.Personality?.Name ?? "", Wage = p.Wage, Owed = (long)p.Owed, Ship = on?.Id ?? "", Ashore = on == null ? p.Ashore : "",
                Here = present && on == null && p.Ashore == here.Id, Skills = SkillCatalog.All.Skills.Select(s => (int)Math.Round(Crews.Level(p, s.Id) * 100)).ToList(),
            });
        }
        foreach (StationBook.Station s in book.Stations)
            view.Places.Add(Place(s.Id, FleetPlace.Station, s.Sector, s.At, nameOf, callsignOf));
        foreach (StationBook.Gate g in book.Gates)
            view.Places.Add(Place(g.Id, FleetPlace.Gate, g.Sector, g.At, _ => "to " + book.SectorTitle(g.Leads), callsignOf));
        foreach (StationBook.Beacon b in book.Beacons)
            view.Places.Add(Place(b.Id, FleetPlace.Beacon, b.Sector, b.At, _ => "Relay beacon", callsignOf));
        return view;
    }

    private const string AtStation = "You have to be at the station.", NotYours = "Not one of yours.", NotHere = "That ship isn't standing here.";

    private static string Act(FleetRequest request, PilotRecord pilot, string owner, bool present, UniverseState state, StationBook book, Func<string, IAccount> account)
    {
        PersonRecord person = state.People.GetValueOrDefault(request.Person ?? "");
        CargoShipRecord ship = state.CargoShips.GetValueOrDefault(request.Ship ?? "") is { } s && s.Owner == owner && s.Orders != "" ? s : null;
        switch (request.Do)
        {
            case FleetRequest.Order:
                return Orders(request, ship, pilot, state, book, account);
            case FleetRequest.Dismiss when person?.Employer != owner:
                return NotYours;
            case FleetRequest.Dismiss:
                return FleetNet.Tell(new FleetMessage { Do = FleetMessage.Dismiss, Person = person.Id }, pilot, state, book, account) ?? Sent(FleetNet.Of(state, pilot.Id).Messages[^1], state);
            case FleetRequest.Assign or FleetRequest.Relieve when !present:
                return AtStation;
            case FleetRequest.Assign or FleetRequest.Relieve when ship?.At != request.Station || ship.Phase != CargoShipRecord.Parked:
                return NotHere;
            case FleetRequest.Assign when person?.Employer != owner:
                return NotYours;
            case FleetRequest.Assign:
                return Staff.Assign(person, ship, state) ?? Boarded(ship, person, pilot);
            case FleetRequest.Relieve:
                return Staff.Relieve(ship, state) ?? "The pilot got off, and waits here.";
            case FleetRequest.KeepBack:
                pilot.KeepBack = Math.Max(0, request.Credits);
                return $"Your ships leave you {pilot.KeepBack:N0} cr.";
            default:
                return "";
        }
    }

    private static string Orders(FleetRequest request, CargoShipRecord ship, PilotRecord pilot, UniverseState state, StationBook book, Func<string, IAccount> account)
    {
        // One lost that the pilot hasn't heard of yet: the orders go out, and nobody answers
        string model = ship?.Model ?? FleetNet.Of(state, pilot.Id).Ships.GetValueOrDefault(request.Ship ?? "")?.Model;
        if (model == null)
            return NotYours;
        bool place = request.Orders is CargoShipRecord.Supply or CargoShipRecord.GoTo;
        if (request.Orders is not (CargoShipRecord.Hold or CargoShipRecord.Trade) && !place || place && book.Find(request.To) == null)
            return "Orders to where?";
        if (request.Orders is CargoShipRecord.Trade or CargoShipRecord.Supply && ship != null && (CargoShips.ModelOf(ship)?.Hull.CargoCapacity ?? 0) <= 0)
            return "It has no hold to trade with.";
        var message = new FleetMessage { Ship = request.Ship, Orders = request.Orders, To = place ? request.To : "" };
        return FleetNet.Tell(message, pilot, state, book, account) ?? Sent(message, state);
    }

    private static string Sent(FleetMessage message, UniverseState state) =>
        message.Arrives > state.Clock ? $"Sent. It gets there in {Math.Ceiling((message.Arrives - state.Clock) / 60):0} min." : "Sent. It gets there when it can be heard.";

    // They bring what the owner knows of markets aboard, to start with
    private static string Boarded(CargoShipRecord ship, PersonRecord person, PilotRecord pilot)
    {
        foreach ((string station, StationNews news) in pilot.Known)
            if (!ship.News.TryGetValue(station, out StationNews old) || old.AsOf < news.AsOf)
                ship.News[station] = news;
        return $"{person.Name} has the controls.";
    }

    private static string ModelName(string model) => ResourceLoader.Exists(model) ? Xpace.World.ResourceCache.Load<ShipModel>(model)?.Name ?? "" : "";

    private static FleetPlace Place(string id, int kind, string sector, Vector3 at, Func<string, string> nameOf, Func<string, string> callsignOf) =>
        new() { Id = id, Kind = kind, Callsign = callsignOf(id) is { Length: > 0 } sign ? sign : id, Name = nameOf(id), Sector = sector, X = at.X, Y = at.Y, Z = at.Z };
}
