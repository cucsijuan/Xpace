using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Xpace.World;

/// <summary>What a ship's crew told its owner by radio, as it was when it was sent.</summary>
public sealed class ShipReport
{
    /// <summary>When it was sent, and when it gets to the owner (universe time).</summary>
    public double Sent { get; set; }
    public double Arrives { get; set; }
    public string Sector { get; set; } = "";
    public double[] At { get; set; } = new double[3];
    public string Phase { get; set; } = "";
    /// <summary>The station it stands at, or is on its way to.</summary>
    public string Station { get; set; } = "";
    public string Good { get; set; } = "";
    public int Tonnes { get; set; }
    public double Hull { get; set; } = 1;
    public string Orders { get; set; } = "";
    public string OrderStation { get; set; } = "";
    /// <summary>Who has the controls, by name.</summary>
    public string Pilot { get; set; } = "";
    public long Earned { get; set; }
    /// <summary>Word that the ship is gone.</summary>
    public bool Lost { get; set; }

    [System.Text.Json.Serialization.JsonIgnore] public Vector3 Point => new((float)At[0], (float)At[1], (float)At[2]);

    /// <summary>It says something new, not only that the ship is further on.</summary>
    public bool Differs(ShipReport o) =>
        Sector != o.Sector || Phase != o.Phase || Station != o.Station || Good != o.Good || Tonnes != o.Tonnes || Math.Abs(Hull - o.Hull) > 0.01 ||
        Orders != o.Orders || OrderStation != o.OrderStation || Pilot != o.Pilot || Earned != o.Earned || Lost != o.Lost;
}

/// <summary>A ship as its owner knows it: the last report that got to them, and those on their way.</summary>
public sealed class KnownShip
{
    public string Id { get; set; } = "";
    public string Model { get; set; } = "";
    public ShipReport Last { get; set; }
    public List<ShipReport> Coming { get; set; } = new();
}

/// <summary>Something a pilot told a ship or an employee of theirs by radio, on its way.</summary>
public sealed class FleetMessage
{
    public const string Order = "order", Dismiss = "dismiss";

    public string Do { get; set; } = Order;
    public string Ship { get; set; } = "";
    public string Person { get; set; } = "";
    public string Orders { get; set; } = "";
    public string To { get; set; } = "";
    /// <summary>The sector it was sent from, when, and when it should get there as things stand.</summary>
    public string From { get; set; } = "";
    public double Sent { get; set; }
    public double Arrives { get; set; }
}

/// <summary>What a pilot knows of their ships, and what they have told them (<see cref="FleetNet"/>).</summary>
public sealed class FleetRecord
{
    /// <summary>The sector the pilot was last in: where reports are sent to.</summary>
    public string Sector { get; set; } = "";
    public Dictionary<string, KnownShip> Ships { get; set; } = new();
    public List<FleetMessage> Messages { get; set; } = new();
}

/// <summary>
/// The radio between pilots and their ships. Across a sector it is heard at once; between sectors a message goes from
/// gate to gate (<see cref="StationBook.MailSeconds"/>): relayed by the commercial beacon beside a gate, or, where there is
/// none, carried by whoever goes through next. So a pilot knows each ship as its last report told, and an order takes
/// that long to get to it, following it if it moves on. Nothing is heard of a ship in a gate's tunnel.
/// </summary>
public static class FleetNet
{
    /// <summary>A ship under way says where it is this often (s), or ten times in the time a message takes to come.</summary>
    public const double ReportEverySeconds = 5;

    /// <summary>Where a ship flying off its way is (the owner of the universe shows it as a real one), by the record's id.</summary>
    public static Func<string, StationBook.Fix?> Real;

    public static FleetRecord Of(UniverseState state, string pilotId)
    {
        if (!state.Fleets.TryGetValue(pilotId, out FleetRecord fleet))
            state.Fleets[pilotId] = fleet = new FleetRecord();
        return fleet;
    }

    /// <summary>Every pilot's ships report, what was sent gets where it goes.</summary>
    public static void Work(UniverseState state, StationBook book, Func<string, IAccount> account)
    {
        foreach (string pilot in state.CargoShips.Values.Where(s => Staff.IsPilot(s.Owner)).Select(s => Staff.ActorOf(s.Owner)).Concat(state.Fleets.Keys).Distinct().ToList())
            Work(state, book, account, pilot);
    }

    /// <summary>The same for one pilot.</summary>
    public static void Work(UniverseState state, StationBook book, Func<string, IAccount> account, string pilotId)
    {
        FleetRecord fleet = Of(state, pilotId);
        string owner = PilotRecord.OwnerPrefix + pilotId;
        foreach (FleetMessage message in fleet.Messages.ToList())
            if (Delivered(message, owner, state, book))
            {
                fleet.Messages.Remove(message);
                string said = Do(message, owner, state, book, account, out bool done);
                if (!done || message.Do == FleetMessage.Dismiss)
                    Notices.Tell(state, owner, said, "", SectorOf(message, owner, state, book) ?? "");
            }
        foreach (CargoShipRecord ship in state.CargoShips.Values.Where(s => s.Owner == owner))
            if (Now(ship, state, book) is ShipReport now)
            {
                if (!fleet.Ships.TryGetValue(ship.Id, out KnownShip known))
                    fleet.Ships[ship.Id] = known = new KnownShip { Id = ship.Id };
                known.Model = ship.Model;
                Send(known, now, fleet, state, book);
            }
        foreach (KnownShip known in fleet.Ships.Values.ToList())
        {
            if (state.CargoShips.GetValueOrDefault(known.Id)?.Owner != owner && Newest(known) is { Lost: false } last)
                Send(known, new ShipReport { Lost = true, Sector = last.Sector, At = last.At, Station = last.Station, Sent = state.Clock }, fleet, state, book);
            foreach (ShipReport report in known.Coming.Where(r => r.Arrives <= state.Clock).ToList())
            {
                known.Coming.Remove(report);
                if (known.Last == null || report.Sent >= known.Last.Sent)
                    known.Last = report;
            }
            if (known.Last?.Lost == true)
                fleet.Ships.Remove(known.Id);
        }
        fleet.Messages.RemoveAll(m => m.Do == FleetMessage.Order && !state.CargoShips.ContainsKey(m.Ship) && !fleet.Ships.ContainsKey(m.Ship));
        if (state.Pilots.TryGetValue(pilotId, out PilotRecord pilot))
            foreach (NoticeRecord notice in pilot.Notices.Where(n => n.Arrives < 0))
                notice.Arrives = notice.Clock + Math.Max(0, book.MailSeconds(notice.Sector != "" ? notice.Sector : book.Find(notice.Station)?.Sector ?? "", fleet.Sector));
    }

    /// <summary>The pilot tells a ship or an employee something. What came of it if it was heard at once; null: it is on its way.</summary>
    public static string Tell(FleetMessage message, PilotRecord pilot, UniverseState state, StationBook book, Func<string, IAccount> account)
    {
        FleetRecord fleet = Of(state, pilot.Id);
        string owner = PilotRecord.OwnerPrefix + pilot.Id;
        message.From = fleet.Sector;
        message.Sent = message.Arrives = state.Clock;
        // Only the last thing told to a ship counts
        fleet.Messages.RemoveAll(m => m.Do == message.Do && m.Ship == message.Ship && m.Person == message.Person);
        if (Delivered(message, owner, state, book))
            return Do(message, owner, state, book, account, out _);
        fleet.Messages.Add(message);
        return null;
    }

    /// <summary>The sector the owner last had word of the ship from, or it was last sent from ("": none).</summary>
    public static string LastSector(UniverseState state, string owner, string ship) =>
        Staff.IsPilot(owner) && state.Fleets.GetValueOrDefault(Staff.ActorOf(owner))?.Ships.GetValueOrDefault(ship) is KnownShip known ? Newest(known)?.Sector ?? "" : "";

    private static ShipReport Newest(KnownShip known) => known.Coming.Count > 0 ? known.Coming.MaxBy(r => r.Sent) : known.Last;

    private static void Send(KnownShip known, ShipReport now, FleetRecord fleet, UniverseState state, StationBook book)
    {
        double mail = book.MailSeconds(now.Sector, fleet.Sector);
        ShipReport before = Newest(known);
        // One already on its way to where the pilot was gets to them where they are now, if that is nearer
        bool late = before != null && before.Arrives > state.Clock + mail;
        if (mail < 0 || before != null && !late && !now.Differs(before) &&
            (now.Phase == CargoShipRecord.Parked ? now.Sent - before.Sent < 60 : now.Sent - before.Sent < Math.Max(ReportEverySeconds, mail / 10)))
            return;
        now.Arrives = state.Clock + mail;
        if (late && !now.Differs(before))
            known.Coming.Clear();
        known.Coming.Add(now);
    }

    // The ship as it is now; null: nothing gets out of where it is
    private static ShipReport Now(CargoShipRecord ship, UniverseState state, StationBook book)
    {
        if (Fix(ship, state, book) is not StationBook.Fix fix)
            return null;
        return new ShipReport
        {
            Sent = state.Clock, Sector = fix.Sector, At = new double[] { fix.At.X, fix.At.Y, fix.At.Z }, Phase = ship.Phase,
            Station = ship.Phase == CargoShipRecord.Parked ? ship.At : ship.Going, Good = ship.Good, Tonnes = ship.Tonnes, Hull = ship.Hull,
            Orders = ship.Orders, OrderStation = ship.OrderStation, Earned = ship.Earned,
            Pilot = state.People.GetValueOrDefault(Crews.At(ship, CrewPost.Pilot) ?? "")?.Name ?? "",
        };
    }

    private static StationBook.Fix? Fix(CargoShipRecord ship, UniverseState state, StationBook book)
    {
        if (ship.Phase == CargoShipRecord.Loose)
            return Real?.Invoke(ship.Id);
        if (CargoShips.ModelOf(ship) is ShipModel model && book.FixOf(ship, model, state.Clock) is StationBook.Fix fix)
            return fix;
        // On the ground with no pad of its own (none was free): it is at the station all the same
        return ship.Phase == CargoShipRecord.Parked && book.Find(ship.At) is StationBook.Station at ? new StationBook.Fix(at.Sector, at.At, Vector3.Forward, 0) : null;
    }

    // Where whoever it is for is now; null: out of reach for the moment, "": there is nobody any more
    private static string SectorOf(FleetMessage message, string owner, UniverseState state, StationBook book)
    {
        CargoShipRecord ship = message.Do == FleetMessage.Dismiss
            ? state.People.TryGetValue(message.Person, out PersonRecord person) ? Staff.ShipOf(person, state) : null
            : state.CargoShips.GetValueOrDefault(message.Ship);
        if (ship != null)
            return ship.Owner == owner ? Fix(ship, state, book)?.Sector : "";
        return message.Do == FleetMessage.Dismiss ? book.Find(state.People.GetValueOrDefault(message.Person)?.Ashore ?? "")?.Sector ?? "" : "";
    }

    // It has had the time to get to where they are; if not, when it will have
    private static bool Delivered(FleetMessage message, string owner, UniverseState state, StationBook book)
    {
        if (message.Do == FleetMessage.Order && state.CargoShips.GetValueOrDefault(message.Ship)?.Owner != owner && Of(state, Staff.ActorOf(owner)).Ships.TryGetValue(message.Ship, out KnownShip lost))
        {
            // Nobody hears it, and the pilot can't know until word of the ship comes
            message.Arrives = message.Sent + Math.Max(0, book.MailSeconds(message.From, Newest(lost)?.Sector ?? ""));
            return false;
        }
        if (SectorOf(message, owner, state, book) is not string sector)
            return false;
        double mail = book.MailSeconds(message.From, sector);
        if (mail < 0)
            return false;
        message.Arrives = message.Sent + mail;
        return message.Arrives <= state.Clock;
    }

    private static string Do(FleetMessage message, string owner, UniverseState state, StationBook book, Func<string, IAccount> account, out bool done)
    {
        done = false;
        if (message.Do == FleetMessage.Dismiss)
        {
            if (!state.People.TryGetValue(message.Person, out PersonRecord person) || person.Employer != owner)
                return "They don't work for you.";
            string stopped = Staff.Dismiss(person, state, account);
            done = stopped == null;
            return stopped ?? $"{person.Name} no longer works for you.";
        }
        if (state.CargoShips.GetValueOrDefault(message.Ship) is not { } ship || ship.Owner != owner || ship.Orders == "")
            return "That ship isn't there any more.";
        ship.Orders = message.Orders;
        ship.OrderStation = message.To;
        ship.NextLook = Math.Min(ship.NextLook, state.Clock);
        done = true;
        return ship.Phase == CargoShipRecord.Parked ? "Orders received." : "Orders received: once it lands.";
    }
}
