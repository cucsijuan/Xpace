using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;
using Xpace.Computer;
using Xpace.Space;
using Xpace.World;

namespace Xpace.Ship;

/// <summary>
/// The fleet card, bus slot 21 (250h): the pilot's ships and people as they were last heard, a map to show them on, and
/// the orders they are given. The same card is in the ship's bus, where it goes through the ship's radio, and in a
/// station's fleet terminal, which also puts people aboard ships standing there and copies the pilot's diskette for the
/// crews. It asks the universe's owner (<see cref="FleetDesk"/>) only when its program tells it to.
///
/// Registers: +0 type 23  +1 version 1  +2 status: bit 0 the window is filled in, bit 1 waiting for an answer, bit 2 it
/// is a station's, bit 3 no radio (the ship's is off)  +3 counts up with every answer  +4 write, a command: 1 look,
/// 2 give the ship in +5 the orders in +6 (1 stay put, 2 trade anywhere, 3 trade for, 4 go to) with the place in +7,
/// 3 put the person in +8 aboard the ship in +5, 4 take that ship's pilot off, 5 let the person in +8 go, 6 keep back as
/// many times 500 credits more as the word in +10 (signed), 7 copy the pilot's diskette for the crews (3, 4 and 7 at a
/// station only)  +12 segment and +14 offset of the window (<see cref="ShipMemory.Fleet"/>).
/// The window: +0 ships  +1 people  +2 places  +3 notices  +4 sectors  +5 the sector it is in  +6 bit 0 the pilot is at
/// the station, bit 1 the crews have a copy of the pilot's diskette, bit 2 the position in +56 is good  +7 counts up with every message  +16 credits, +28 pay an
/// hour, +40 credits kept back (12 characters each)  +56 +58 +60 where it is (x, height, z)  +64 the station's name (24)
/// +88 the message (64)  +160 the sectors' names (6 of 16)
/// +<see cref="ShipsAt"/> ships, 96 bytes each: callsign 8, model 16, pilot 20, +44 bits (0 takes orders, 1 stands here,
/// 2 orders on their way), +45 0 on a pad, 1 under way, 2 holding for a pad, 3 landing, 4 in a fight, +46 sector,
/// +47 the place it is at or going to, +48 orders, +49 their place, +50 hull (%), +52 cargo (t, word), +54 +56 +58 where
/// it was, +60 how long ago that was (s, word), +62 what it carries (12), +74 what it has earned (10 characters),
/// +84 seconds until the orders get there (word)
/// +<see cref="PeopleAt"/> people, 48 bytes: name 20, +20 skills (4, 0 to 100), +24 pay an hour (word), +26 owed (word),
/// +28 the ship they are aboard, +29 the place they wait at, +30 bit 0 they wait here, +32 character 16
/// +<see cref="PlacesAt"/> places, 32 bytes: callsign 8, name 16, +24 kind (1 station, 2 gate, 3 beacon), +25 sector,
/// +26 +28 +30 where
/// +<see cref="NewsAt"/> notices, newest first, 128 bytes: minutes ago (word), text (126).
/// Positions are words from the sector's centre in tenths of a kilometre; 255 is no ship, place or sector.
/// </summary>
public partial class FleetDevice : Node, IShipDevice, IStationCard
{
    public const int Slot = 21;
    public const byte Type = 23, Version = 1;
    public const byte Ready = 1, Waiting = 2, AtStation = 4, NoRadio = 8;
    public const byte CmdLook = 1, CmdOrder = 2, CmdAboard = 3, CmdPilotOff = 4, CmdLetGo = 5, CmdKeepBack = 6, CmdDiskette = 7;
    public const int ShipsAt = 0x100, PeopleAt = 0xA00, PlacesAt = 0x1000, NewsAt = 0x1600;
    public const int MaxShips = 24, MaxPeople = 32, MaxPlaces = 48, MaxNews = 10, MaxSectors = 6;
    public const int KeepBackStep = 500;
    public const byte None = 255;

    private static readonly string[] OrderCodes = { "", CargoShipRecord.Hold, CargoShipRecord.Trade, CargoShipRecord.Supply, CargoShipRecord.GoTo };
    private static readonly string[] Phases = { CargoShipRecord.Parked, CargoShipRecord.Flying, CargoShipRecord.Holding, CargoShipRecord.Landing, CargoShipRecord.Loose };

    /// <summary>The station whose terminal it is in; null: aboard a ship.</summary>
    public string Station { get; set; }

    /// <summary>The last answer (null: none yet).</summary>
    public FleetView View { get; private set; }

    private RadioDevice _radio;
    private byte _changes, _messages;
    private bool _waiting, _dirty, _noRadio;
    private double _since;
    private string _said = "";

    public override void _EnterTree()
    {
        if (Universe.Current is Universe universe)
            universe.Changed += Changed;
    }

    public override void _ExitTree()
    {
        if (Universe.Current is Universe universe)
            universe.Changed -= Changed;
    }

    void IShipDevice.BeforeStep(ShipBody ship, double delta)
    {
        _radio ??= ship.Device<RadioDevice>();
        _noRadio = _radio?.Powered != true;
        BeforeStep(ship.Computer, delta);
        if (FloatingOrigin.Of(ship) is FloatingOrigin origin)
            Here(ship.Computer, origin.Origin + origin.ToLocal(ship.GlobalPosition));
    }

    void IShipDevice.AfterStep(ShipBody ship, double delta) => AfterStep(ship.Computer, delta);

    public void BeforeStep(ShipComputer computer, double delta)
    {
        ShipBus bus = computer.Bus;
        _since += delta;
        bus[Slot, 0] = Type;
        bus[Slot, 1] = Version;
        bus[Slot, 2] = (byte)((View != null ? Ready : 0) | (_waiting ? Waiting : 0) | (Station != null ? AtStation : 0) | (_noRadio ? NoRadio : 0));
        bus.SetWord(Slot, 12, unchecked((short)ShipMemory.Segment));
        bus.SetWord(Slot, 14, unchecked((short)ShipMemory.Fleet));
        if (_dirty)
        {
            _dirty = false;
            _changes++;
            Show(computer);
        }
        else if (View != null)
            Ages(computer);
        bus[Slot, 3] = _changes;
    }

    public void AfterStep(ShipComputer computer, double delta)
    {
        ShipBus bus = computer.Bus;
        if (!bus.TakeWritten(Slot, 4) || _noRadio)
            return;
        string ship = View?.Ships.ElementAtOrDefault(bus[Slot, 5])?.Id ?? "", person = View?.People.ElementAtOrDefault(bus[Slot, 8])?.Id ?? "";
        switch (bus[Slot, 4])
        {
            case CmdLook:
                Ask(new FleetRequest());
                break;
            case CmdOrder when bus[Slot, 6] is > 0 and < 5:
                Ask(new FleetRequest { Do = FleetRequest.Order, Ship = ship, Orders = OrderCodes[bus[Slot, 6]], To = View?.Places.ElementAtOrDefault(bus[Slot, 7])?.Id ?? "" });
                break;
            case CmdAboard:
                Ask(new FleetRequest { Do = FleetRequest.Assign, Ship = ship, Person = person });
                break;
            case CmdPilotOff:
                Ask(new FleetRequest { Do = FleetRequest.Relieve, Ship = ship });
                break;
            case CmdLetGo:
                Ask(new FleetRequest { Do = FleetRequest.Dismiss, Person = person });
                break;
            case CmdKeepBack when View != null:
                View.KeepBack = Math.Max(0, View.KeepBack + bus.Word(Slot, 10) * (long)KeepBackStep);     // several in a row add up
                Ask(new FleetRequest { Do = FleetRequest.KeepBack, Credits = View.KeepBack });
                break;
            case CmdDiskette when Station != null && View?.Present == true:
                Copy();
                break;
        }
    }

    // The diskette of the pilot's own ship, as it is now: their ships boot it when they next come up
    private void Copy()
    {
        ShipComputer kept = ShipComputer.Kept;
        _said = kept != null && IsInstanceValid(kept) && CrewDisk.Give(kept.DiskImage(), kept.Factory()) ? "Copied. Your crews start from it." : "It couldn't be copied.";
        Ask(new FleetRequest());
    }

    private void Ask(FleetRequest request)
    {
        // One look at a time, unless the answer got lost
        if (Universe.Current is not Universe universe || request.Do == FleetRequest.Look && _waiting && _since < 10)
            return;
        request.Station = Station ?? "";
        _waiting = true;
        _since = 0;
        universe.Ask(FleetDesk.Topic, JsonSerializer.Serialize(request));
    }

    private void Changed(string topic)
    {
        if (topic != FleetDesk.Topic || !_waiting || Universe.Current?.Document(topic) is not string text)
            return;
        FleetView view;
        try
        {
            view = JsonSerializer.Deserialize<FleetView>(text);
        }
        catch (JsonException)
        {
            return;
        }
        if (view == null || view.Station != (Station ?? ""))
            return;
        _waiting = false;
        _since = 0;
        View = view;
        if (_said != "" && view.Message == "")
            view.Message = _said;
        _said = "";
        if (view.Message != "")
            _messages++;
        _dirty = true;
    }

    private unsafe void Here(ShipComputer computer, SectorPoint at)
    {
        byte* window = Window(computer);
        window[6] |= 4;
        Word(window, 56, Tenths(at.X));
        Word(window, 58, Tenths(at.Y));
        Word(window, 60, Tenths(at.Z));
    }

    private static unsafe byte* Window(ShipComputer computer) => computer.Memory + ShipMemory.Base + ShipMemory.Fleet;

    // Between answers what was heard gets older
    private unsafe void Ages(ShipComputer computer)
    {
        byte* window = Window(computer);
        for (int i = 0; i < View.Ships.Count && i < MaxShips; i++)
        {
            FleetShip ship = View.Ships[i];
            Word(window, ShipsAt + i * 96 + 60, (int)Math.Min(65535, ship.Age + _since));
            Word(window, ShipsAt + i * 96 + 84, (int)Math.Clamp(ship.Telling - _since, 0, 65535));
        }
    }

    private unsafe void Show(ShipComputer computer)
    {
        byte* window = Window(computer);
        FleetView v = View;
        List<string> sectors = v.Sectors.Take(MaxSectors).Select(s => s.Id).ToList();
        byte SectorOf(string id) => sectors.IndexOf(id) is int i and >= 0 ? (byte)i : None;
        byte PlaceOf(string id) => v.Places.FindIndex(p => p.Id == id) is int i and >= 0 and < MaxPlaces ? (byte)i : None;
        window[0] = (byte)Math.Min(MaxShips, v.Ships.Count);
        window[1] = (byte)Math.Min(MaxPeople, v.People.Count);
        window[2] = (byte)Math.Min(MaxPlaces, v.Places.Count);
        window[3] = (byte)Math.Min(MaxNews, v.News.Count);
        window[4] = (byte)sectors.Count;
        window[5] = SectorOf(v.Sector);
        FleetPlace here = v.Places.Find(p => p.Id == v.Station);
        window[6] = (byte)((v.Present ? 1 : 0) | (v.HasCrewDisk ? 2 : 0) | (here != null ? 4 : 0));
        window[7] = _messages;
        Text(window, 16, 12, $"{v.Credits:N0}");
        Text(window, 28, 12, $"{v.Payroll:N0}");
        Text(window, 40, 12, $"{v.KeepBack:N0}");
        if (here != null)
            At(window, 56, here.X, here.Y, here.Z);
        Text(window, 64, 24, v.Title);
        Text(window, 88, 64, v.Message);
        for (int i = 0; i < sectors.Count; i++)
            Text(window, 160 + i * 16, 16, v.Sectors[i].Name);
        for (int i = 0; i < window[0]; i++)
        {
            FleetShip s = v.Ships[i];
            ShipReport r = s.Report;
            byte* e = window + ShipsAt + i * 96;
            Text(e, 0, 8, s.Callsign);
            Text(e, 8, 16, s.Model);
            Text(e, 24, 20, r.Pilot);
            e[44] = (byte)((s.Own ? 1 : 0) | (s.Here ? 2 : 0) | (s.Telling >= 0 ? 4 : 0));
            e[45] = (byte)Math.Max(0, Array.IndexOf(Phases, r.Phase == CargoShipRecord.Boarding ? CargoShipRecord.Flying : r.Phase == CargoShipRecord.Moored ? CargoShipRecord.Parked : r.Phase));
            e[46] = SectorOf(r.Sector);
            e[47] = PlaceOf(r.Station);
            e[48] = (byte)Math.Max(0, Array.IndexOf(OrderCodes, r.Orders));
            e[49] = PlaceOf(r.OrderStation);
            e[50] = (byte)Math.Round(r.Hull * 100);
            Word(e, 52, r.Tonnes);
            At(e, 54, r.At[0], r.At[1], r.At[2]);
            Text(e, 62, 12, r.Tonnes > 0 ? GoodsCatalog.Find(r.Good)?.Name ?? r.Good : "");
            Text(e, 74, 10, $"{r.Earned:N0}");
        }
        for (int i = 0; i < window[1]; i++)
        {
            FleetHand p = v.People[i];
            byte* e = window + PeopleAt + i * 48;
            Text(e, 0, 20, p.Name);
            for (int k = 0; k < 4; k++)
                e[20 + k] = (byte)p.Skills.ElementAtOrDefault(k);
            Word(e, 24, (int)Math.Min(65535, p.Wage));
            Word(e, 26, (int)Math.Min(65535, p.Owed));
            e[28] = v.Ships.FindIndex(s => s.Id == p.Ship) is int on and >= 0 and < MaxShips ? (byte)on : None;
            e[29] = PlaceOf(p.Ashore);
            e[30] = (byte)(p.Here ? 1 : 0);
            Text(e, 32, 16, p.Nature);
        }
        for (int i = 0; i < window[2]; i++)
        {
            FleetPlace p = v.Places[i];
            byte* e = window + PlacesAt + i * 32;
            Text(e, 0, 8, p.Callsign);
            Text(e, 8, 16, p.Name);
            e[24] = (byte)p.Kind;
            e[25] = SectorOf(p.Sector);
            At(e, 26, p.X, p.Y, p.Z);
        }
        for (int i = 0; i < window[3]; i++)
        {
            Word(window, NewsAt + i * 128, (int)Math.Min(65535, v.News[i].Age / 60));
            Text(window, NewsAt + i * 128 + 2, 126, v.News[i].Text);
        }
        Ages(computer);
    }

    private static short Tenths(double metres) => (short)Math.Clamp(Math.Round(metres / 100), short.MinValue, short.MaxValue);

    private static unsafe void At(byte* to, int at, double x, double y, double z)
    {
        Word(to, at, Tenths(x));
        Word(to, at + 2, Tenths(y));
        Word(to, at + 4, Tenths(z));
    }

    private static unsafe void Word(byte* to, int at, int value)
    {
        to[at] = (byte)value;
        to[at + 1] = (byte)(value >> 8);
    }

    // Zeros after it, up to its length; the last byte always 0
    private static unsafe void Text(byte* to, int at, int length, string text)
    {
        for (int i = 0; i < length; i++)
        {
            char c = i < length - 1 && i < (text?.Length ?? 0) ? char.ToUpperInvariant(text[i]) : '\0';
            to[at + i] = c is '\0' or >= ' ' and <= '~' ? (byte)c : (byte)'?';
        }
    }
}
