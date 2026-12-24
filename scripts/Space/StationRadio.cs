using System.Collections.Generic;
using System.Linq;
using Godot;
using Xpace.World;

namespace Xpace.Space;

/// <summary>
/// A station's radio and traffic control, placed in the station's scene:
/// other radios list it by <see cref="Callsign"/>. It sends the station's
/// <see cref="Laws"/> to every ship radio that comes into the laws' zone
/// (once, as it comes in: a radio that was off then missed them), with a
/// word of welcome, and answers what ships ask (<see cref="Request"/>),
/// <see cref="ReplySeconds"/> later:
///
///   laws      sent again;
///   docking   a dock (<see cref="HangarDock"/>, any below the station) is
///             cleared for the ship, and in it a landing pad that fits it
///             and is no one else's (several ships can share a hangar, one
///             to a pad; a hangar with no pads takes one ship): its door
///             opens and its beacon lights, and only that pad lights; the
///             clearance lasts <see cref="ClearanceSeconds"/>, and on while
///             the ship is in the hangar. A ship the station's security has
///             a quarrel with is refused. The door is open while a ship it
///             cleared is on its way in or out, and shuts once every one of
///             them is docked. With no pad free the ship goes in line,
///             behind everyone who asked before, pilots and cargo ships
///             alike (<see cref="PadQueue"/>); its turn come, the station
///             calls it and keeps the pad <see cref="ConfirmSeconds"/> for it
///             to ask again, which clears it; with no answer it is out of
///             the line and the pad goes to the next. Out of radio reach, or
///             its radio off, it loses its place;
///   launch    a docked ship asks to leave: the door opens, the pad lets
///             it go, and once it is out of the hangar the door shuts and
///             the clearance is over.
///
/// In a session the host's station is the station: a guest's request for a
/// dock goes to it, and its answers, words and docks reach the guest (see
/// <see cref="SessionNode"/>). A guest's own copy only sends the laws (the
/// same everywhere) as its ship comes into the zone.
///
/// A ship with a hangar (<see cref="Carrier"/>) has one of these too, a child of the ship: the same traffic control for
/// its pads, wherever it flies. It is on no record of the universe's: no owner, no log, no cargo ships. While the ship
/// has a docking operator's post (<see cref="Interiors.DutyPost"/>) and nobody works it, it clears nobody in or out.
///
/// What it says is in the exported texts ({0}, {1}... as each one tells),
/// shown on the ships' screens, and spoken by its operator's
/// <see cref="Voice"/> as the speech beside each text (lines of the voice,
/// {0} as in the text: see <see cref="RadioVoicePack"/>).
/// </summary>
public partial class StationRadio : Node3D, IRadio
{
    /// <summary>Up to 8 characters; empty: the station's node name.</summary>
    /// <summary>What the universe knows it by, for good: up to 8 characters, whatever it comes to be called (none: its callsign here).</summary>
    [Export] public string StationId { get; set; } = "";
    /// <summary>The callsign it starts with; it can be changed in play (<see cref="Universe.Rename"/>).</summary>
    [Export] public string Callsign { get; set; } = "";
    /// <summary>The name it starts with, as people read it (none: its callsign).</summary>
    [Export] public string Title = "";
    /// <summary>How far a plain receiver hears it, metres.</summary>
    [Export] public float Range = 500000f;
    [Export] public StationLaws Laws;
    /// <summary>Who owns it when a universe starts: its money and its name are theirs (<see cref="Cash"/>).</summary>
    [Export] public Xpace.World.Organisation OwnedBy;
    /// <summary>How long traffic control takes to answer a ship that asks.</summary>
    [Export] public double ReplySeconds = 0.5;
    [Export] public double ClearanceSeconds = 300;
    /// <summary>How long a pad is kept for the ship whose turn it is, for it to confirm.</summary>
    [Export] public double ConfirmSeconds = 60;
    [Export] public bool On { get; set; } = true;
    /// <summary>Its operator's voice; none: one of <see cref="Voices"/>, picked by the callsign (the same on every machine).</summary>
    [Export] public RadioVoicePack Voice;
    [Export] public Godot.Collections.Array<RadioVoicePack> Voices = new();

    [ExportGroup("Texts")]
    /// <summary>{0} the zone (km), {1} the speed limit (m/s), {2} where it holds (km).</summary>
    [Export] public string WelcomeText = "Welcome. No weapons within {0} km. Speed limit {1} m/s within {2} km.";
    /// <summary>{0} the dock's number (a hangar with no pads).</summary>
    [Export] public string ClearedText = "Cleared to dock, hangar {0}. Follow the lights in.";
    /// <summary>{0} the dock's number, {1} the pad's.</summary>
    [Export] public string ClearedPadText = "Cleared to dock, hangar {0}, pad {1}. Follow the lights in.";
    /// <summary>{0} its place in line.</summary>
    [Export] public string QueuedText = "No pad free. You are number {0} in line. Hold outside, we will call you.";
    /// <summary>{0} the dock's number, {1} the pad's, {2} the seconds to confirm.</summary>
    [Export] public string TurnText = "Your turn: hangar {0}, pad {1}. Request docking within {2} s to confirm.";
    [Export] public string PassedText = "No answer. Your turn went to the next ship. Ask again to get in line.";
    [Export] public string NoPadText = "No pad here takes a ship your size. Docking denied.";
    [Export] public string DeniedText = "Docking denied.";
    /// <summary>A ship's hangar, the ship pushing hard.</summary>
    [Export] public string UnsteadyText = "Cleared for launch. The clamps let go once we fly steady.";
    /// <summary>A ship's hangar with nobody at the operator's desk.</summary>
    [Export] public string NoOperatorText = "No docking operator on duty. Hangar closed.";
    [Export] public string NotOnRecordText = "Your callsign is not on record. Docking denied.";
    /// <summary>To the ships in the zone, as a hangar shuts for a ship it can't tell ({0} the hangar).</summary>
    [Export] public string LockdownText = "Unidentified ship at hangar {0}. Hangar {0} closed.";
    /// <summary>{0} the hangar.</summary>
    [Export] public string LockdownOverText = "Hangar {0} open again.";
    /// <summary>{0} the dock's number, {1} the pad's.</summary>
    [Export] public string DockedText = "Docked on pad {1}, hangar {0}. Welcome aboard.";
    /// <summary>{0} the dock's number, {1} the pad's.</summary>
    [Export] public string LaunchText = "Hangar {0} opening. Pad {1}, cleared for launch.";
    /// <summary>To a pilot who docks in an escape pod ({0}: what the insurer charges).</summary>
    [Export] public string InsuredText = "Glad you made it, commander. Your insurer's new ship is on your pad, for {0:N0} credits.";
    [Export] public string NotDockedText = "You are not docked here.";
    /// <summary>{0} the bounty.</summary>
    [Export] public string HeldText = "You are wanted here. Launch denied until your bounty of {0} credits is paid.";
    /// <summary>{0} the dock's number.</summary>
    [Export] public string DepartedText = "Hangar {0} closing. Fly safe.";
    /// <summary>{0} the dock's number.</summary>
    [Export] public string ExpiredText = "Your clearance for hangar {0} has expired.";
    /// <summary>A gate's: {0} where it leads, {1} the toll taken.</summary>
    [Export] public string TransitText = "Cleared for transit to {0}. Toll of {1} credits paid. The ring is yours.";
    [Export] public string NewsText = "Market data for {0} stations sent.";
    /// <summary>A gate's: {0} the toll.</summary>
    [Export] public string TollText = "Transit denied: the toll is {0} credits.";
    [Export] public string TransitDeniedText = "Transit denied.";
    [Export] public string NoGateText = "This is no gate.";

    [ExportGroup("Speech")]
    [Export] public string WelcomeSpeech = "welcome";
    [Export] public string ClearedSpeech = "cleared hangar_{0} follow_lights";
    /// <summary>{0} the dock's number, {1} the pad's.</summary>
    [Export] public string ClearedPadSpeech = "cleared hangar_{0} pad_{1} follow_lights";
    [Export] public string QueuedSpeech = "no_dock";
    /// <summary>{0} the dock's number, {1} the pad's.</summary>
    [Export] public string TurnSpeech = "hangar_{0} pad_{1}";
    [Export] public string PassedSpeech = "expired";
    [Export] public string NoPadSpeech = "denied";
    [Export] public string DeniedSpeech = "denied";
    [Export] public string NotOnRecordSpeech = "not_on_record";
    [Export] public string ExpiredSpeech = "expired";
    [Export] public string DockedSpeech = "docked";
    [Export] public string LaunchSpeech = "launch";
    [Export] public string NotDockedSpeech = "not_docked";
    [Export] public string HeldSpeech = "held";
    [Export] public string DepartedSpeech = "departed";
    [Export] public string TransitSpeech = "transit";
    [Export] public string TollSpeech = "toll_short";
    [Export] public string TransitDeniedSpeech = "transit_denied";
    [Export] public string NoGateSpeech = "no_gate";
    [Export] public string NewsSpeech = "news";
    [Export] public string LockdownSpeech = "lockdown";
    [Export] public string LockdownOverSpeech = "lockdown_over";

    [ExportGroup("Traffic")]
    /// <summary>{0} the ship.</summary>
    [Export] public string TrafficAskText = "{0}, inbound. Requesting a pad.";
    [Export] public string TrafficAskSpeech = "ship_request";
    /// <summary>{0} the ship, {1} the dock's number, {2} the pad's.</summary>
    [Export] public string TrafficClearedText = "{0}, cleared to land, hangar {1}, pad {2}.";
    [Export] public string TrafficClearedSpeech = "traffic_cleared hangar_{1} pad_{2}";
    [Export] public string TrafficHoldText = "{0}, no pads free. Hold outside.";
    [Export] public string TrafficHoldSpeech = "traffic_hold";
    [Export] public string TrafficLaunchAskText = "{0}, on the pad. Requesting launch.";
    [Export] public string TrafficLaunchAskSpeech = "ship_launch";
    [Export] public string TrafficLaunchText = "{0}, cleared for launch.";
    [Export] public string TrafficLaunchSpeech = "traffic_launch";

    public static readonly List<StationRadio> All = new();

    // A ship cleared to a dock (and a pad in it), or the dock held for the station's own ship (no radio)
    private sealed class Clearance
    {
        public HangarDock Dock;
        public LandingPad Pad;
        public IRadioReceiver Ship;
        public Node3D Held;
        public double Until;
        public bool Docked, Departing, Passing;
    }

    // A pilot's ship in line for a pad: until when the one kept for it is kept, and the place it was last told
    private sealed class Waiting
    {
        public IRadioReceiver Ship;
        public PadQueue.Wait Wait;
        public double Until;
        public int Told;
    }

    /// <summary>Its security, if the station has one (beside it in the station's scene).</summary>
    public StationSecurity Security { get; private set; }

    /// <summary>Its registry, if the station keeps one (beside it in the station's scene).</summary>
    public StationRegistry Registry { get; private set; }

    /// <summary>The gate this radio speaks for (its parent), or null: a station's.</summary>
    public JumpGate Gate { get; private set; }

    /// <summary>The ship whose hangar it speaks for, or null: a station's.</summary>
    public Ship.ShipBody Carrier { get; private set; }

    /// <summary>Someone works the docking operator's post, or there is none here.</summary>
    public bool Manned => _operator == null || !IsInstanceValid(_operator) || _operator.Manned;

    private Interiors.DutyPost _operator;
    private static int _carriers;
    private readonly int _carrierNumber = ++_carriers;

    /// <summary>Its callsign, as radios send it.</summary>
    public string Sign => Carrier != null ? Radio.Callsign(Callsign, Carrier) : Xpace.World.Universe.Current?.CallsignOf(Id) is { Length: > 0 } given ? given : Radio.Callsign(Callsign, GetParent() ?? this);

    /// <summary>What the universe's records and other machines know it by. It never changes.</summary>
    public string Id => Carrier != null ? Net.NetBody.Of(Carrier) is { Joined: true } body ? $"#{body.NetId}" : $"#L{_carrierNumber}" : Radio.Callsign(string.IsNullOrEmpty(StationId) ? Callsign : StationId, GetParent() ?? this);

    /// <summary>Its name on screens.</summary>
    public string ShownName => Carrier != null ? string.IsNullOrEmpty(Title) ? Sign : Title : Xpace.World.Universe.Current?.TitleOf(Id) is { Length: > 0 } given ? given : string.IsNullOrEmpty(Title) ? Sign : Title;

    public IReadOnlyList<HangarDock> Docks => _docks;

    /// <summary>The owner's id now: its record's, which can change hands; until then what the scene says.</summary>
    public string OwnerId
    {
        get
        {
            if (Carrier != null)
                return "";
            Xpace.World.StationRecord record = Xpace.World.Universe.Current?.State.Station(Id);
            if (record == null)
                return OwnedBy?.Id ?? "";
            if (string.IsNullOrEmpty(record.Owner))
                record.Owner = OwnedBy?.Id ?? "";
            return record.Owner;
        }
    }

    /// <summary>The account its takings go to and its bills come from (none: nobody's). Only on the universe's owner.</summary>
    public Xpace.World.IAccount Cash => Xpace.World.Universe.Current?.Account(OwnerId);

    string IRadio.Callsign => Sign;
    char IRadio.Kind => GetParent() is CommercialBeacon ? 'B' : Gate != null ? 'G' : 'S';
    Vector3 IRadio.RadioPosition => GlobalPosition;
    float IRadio.RadioRange => Range;
    bool IRadio.RadioOn => On && Carrier is not { Wrecked: true };

    private readonly HashSet<IRadioReceiver> _inside = new();
    private readonly List<(IRadioReceiver To, RadioRequest What, double At)> _replies = new();
    private readonly List<Clearance> _cleared = new();
    private readonly List<Waiting> _waiting = new();
    private readonly PadQueue _line = new();
    private List<HangarDock> _docks = new();
    private double _now;

    /// <summary>The sector it is in.</summary>
    public World3D World { get; private set; }

    public override void _EnterTree()
    {
        Carrier = Ship.ShipBody.Of(this);
        World = GetWorld3D();
        All.Add(this);
    }
    public override void _ExitTree()
    {
        All.Remove(this);
        foreach (Waiting w in _waiting)
            Line.Leave(w.Wait.Who);
        _waiting.Clear();
    }

    /// <summary>Who waits for a pad here: the universe's own line, or this radio's where there is no universe.</summary>
    public PadQueue Line => Carrier == null && Universe.Current is { IsGuest: false } universe ? universe.State.Station(Id).Queue : _line;

    public override void _Ready()
    {
        AddToGroup(Radio.Group);
        Node station = GetParent() ?? this;
        _docks = station.FindChildren("*", "", true, false).OfType<HangarDock>().ToList();
        for (int i = 0; i < _docks.Count; i++)
            if (_docks[i].Number == 0)
                _docks[i].Number = i + 1;
        _docks.Sort((a, b) => a.Number.CompareTo(b.Number));
        foreach (HangarDock d in _docks)
            d.Station = this;
        foreach (Node n in station.GetChildren())
        {
            Security ??= n as StationSecurity;
            Registry ??= n as StationRegistry;
        }
        Gate = station as JumpGate;
        if (Carrier != null)
            _operator = Interiors.DutyPost.Of(Carrier, Interiors.DutyPost.DockingOperator);
    }

    /// <summary>The station whose protected zone holds the point, or null.</summary>
    public static StationRadio ProtectingAt(World3D world, Vector3 point)
    {
        foreach (StationRadio s in All)
            if (s.World == world && s.Protects(point))
                return s;
        return null;
    }

    /// <summary>
    /// The one rule for a ship that respects zones: it may not go after a
    /// point inside a protected zone, nor from inside one.
    /// </summary>
    public static bool Shields(World3D world, Vector3 point, Vector3 from) =>
        ProtectingAt(world, point) != null || ProtectingAt(world, from) != null;

    /// <summary>The point, or the nearest one outside every protected zone (with a margin) if it is in one.</summary>
    public static Vector3 Outside(World3D world, Vector3 point, float margin = 500f)
    {
        for (int pass = 0; pass < 3; pass++)
        {
            StationRadio s = ProtectingAt(world, point);
            if (s == null)
                break;
            Vector3 away = point - s.GlobalPosition;
            if (away.LengthSquared() < 1)
                away = Vector3.Right;
            point = s.GlobalPosition + away.Normalized() * (s.Laws.ZoneRadius + margin);
        }
        return point;
    }

    public bool Protects(Vector3 point) => Laws != null && GlobalPosition.DistanceTo(point) <= Laws.ZoneRadius;

    /// <summary>A ship's radio asks something.</summary>
    public void Request(IRadioReceiver from, RadioRequest what)
    {
        if (!On || Carrier is { Wrecked: true } || what == RadioRequest.None || !from.RadioOn || from.RadioPosition.DistanceTo(GlobalPosition) > from.RadioRange)
            return;
        if (what is (RadioRequest.Docking or RadioRequest.Launch or RadioRequest.Transit or RadioRequest.News) && Net.SessionNode.Instance is { Active: true } session && !session.Session.IsHost)
            session.Request(from, this, what);      // the host's station answers
        else
            _replies.Add((from, what, _now + ReplySeconds));
    }

    /// <summary>The station <paramref name="node"/> is part of (its radio is beside it or beside something above it), or null.</summary>
    public static StationRadio Above(Node node)
    {
        for (Node n = node; n != null; n = n.GetParent())
            foreach (Node child in n.GetChildren())
                if (child is StationRadio radio)
                    return radio;
        return null;
    }

    /// <summary>The station of that callsign, if there is one here.</summary>
    public static StationRadio Called(string id) => All.FirstOrDefault(s => s.Id == id);

    /// <summary>The voice its operator speaks with (null: none).</summary>
    public RadioVoicePack Operator => Voice ?? RadioVoicePack.Pick(Voices, Carrier != null ? Sign : Id);

    /// <summary>Says something to a ship's radio (if it hears the station): the words, and the operator's lines for them ({0}... from <paramref name="args"/>).</summary>
    public void Say(IRadioReceiver to, string text, string lines = "", params object[] args)
    {
        if (On && to != null && Radio.Hears(to, this))
            to.Hear(this, text, Operator?.Speech(lines, args) ?? "");
    }

    public override void _PhysicsProcess(double delta)
    {
        _now += delta;
        foreach (Node node in Laws == null ? new Godot.Collections.Array<Node>() : Sectors.InGroup(this, Radio.Group))
        {
            if (node is not IRadioReceiver ship || ship.Relayed || !IsInstanceValid(node))
                continue;
            bool inside = Protects(ship.RadioPosition);
            if (inside && _inside.Add(ship))
                SendLaws(ship, welcome: true);
            else if (!inside)
                _inside.Remove(ship);
        }
        _inside.RemoveWhere(r => r is not GodotObject o || !IsInstanceValid(o));
        Lockdowns();
        for (int i = _replies.Count - 1; i >= 0; i--)
        {
            if (_replies[i].At > _now)
                continue;
            var (to, what, _) = _replies[i];
            _replies.RemoveAt(i);
            if (to is not GodotObject o || !IsInstanceValid(o))
                continue;
            if (what == RadioRequest.Laws)
                SendLaws(to, welcome: false);
            else if (what == RadioRequest.Docking)
                Dock(to);
            else if (what == RadioRequest.Launch)
                Launch(to);
            else if (what == RadioRequest.Transit)
                Transit(to);
            else if (what == RadioRequest.News)
                News(to);
        }
        Clearances();
        Turns();
    }

    private void SendLaws(IRadioReceiver ship, bool welcome)
    {
        if (!On || Laws == null || !Radio.Hears(ship, this))
            return;
        ship.Receive(this, Laws);
        if (welcome)
            Say(ship, string.Format(System.Globalization.CultureInfo.InvariantCulture, WelcomeText,
                Laws.ZoneRadius / 1000, Laws.SpeedLimit, Laws.SpeedRadius / 1000), WelcomeSpeech);
    }

    private void Dock(IRadioReceiver ship)
    {
        if (!Manned)
        {
            Say(ship, NoOperatorText);
            return;
        }
        if (Security?.Refuses(ShipOf(ship)) == true)
        {
            Say(ship, DeniedText, DeniedSpeech);
            return;
        }
        // Who the radio says it is must be on someone's record: a false callsign of a pirate base's making passes,
        // while it has dockings left and nobody found it out
        Xpace.World.ForgedRecord forged = null;
        if (Xpace.World.Universe.Current is { IsGuest: false } universe)
        {
            var (kind, f) = universe.IdentityOf(ShipOf(ship));
            if (kind == Xpace.World.Identity.Unknown || f != null && (f.Burned || f.Uses <= 0))
            {
                Say(ship, NotOnRecordText, NotOnRecordSpeech);
                return;
            }
            forged = f;
        }
        Clearance c = Of(ship);
        if (c == null)
        {
            Node3D body = ShipOf(ship);
            if (!_docks.Any(d => d.Pads.Count == 0 || d.Pads.Any(p => p.Fits(body))))
            {
                Say(ship, NoPadText, NoPadSpeech);
                return;
            }
            if (PlaceFor(ship) is not (HangarDock dock, var pad))
            {
                Queue(ship);
                return;
            }
            Unqueue(ship);
            c = new Clearance { Dock = dock, Pad = pad, Ship = ship };
            _cleared.Add(c);
            if (c.Pad != null)
                c.Pad.AssignedTo = body;
            if (forged != null)
                forged.Uses--;
        }
        c.Until = _now + ClearanceSeconds;
        Doors(c.Dock);
        ship.Cleared(this, c.Dock.Number, c.Pad?.Number ?? 0);
        int number = c.Pad?.Number ?? 0;
        Say(ship, string.Format(c.Pad != null ? ClearedPadText : ClearedText, c.Dock.Number, number), c.Pad != null ? ClearedPadSpeech : ClearedSpeech, c.Dock.Number, number);
    }

    private static string Who(IRadioReceiver ship) => $"radio:{(ship as GodotObject)?.GetInstanceId()}";

    // The nearest place free for the ship now, those ahead of it in line served; the one kept for it, if there is one
    private (HangarDock Dock, LandingPad Pad)? PlaceFor(IRadioReceiver ship)
    {
        Node3D body = ShipOf(ship);
        var free = new List<(HangarDock Dock, LandingPad Pad)>();
        foreach (HangarDock d in _docks.OrderBy(d => d.GlobalPosition.DistanceTo(ship.RadioPosition)))
            if (d.Pads.Count == 0)
            {
                if (Free(d, body, out _))
                    free.Add((d, null));
            }
            else
                free.AddRange(FreePads(d).Select(p => (d, p)));
        List<(int Dock, int Pad)> spared = Line.Spared(free.Select(f => (f.Dock.Number, f.Pad?.Number ?? 0)), Who(ship));
        (int, int)? kept = _waiting.Find(w => w.Ship == ship)?.Wait.Kept;
        foreach (var f in free.Where(f => (f.Pad == null || f.Pad.Fits(body)) && spared.Contains((f.Dock.Number, f.Pad?.Number ?? 0)))
                     .OrderBy(f => (f.Dock.Number, f.Pad?.Number ?? 0) == kept ? 0 : 1))
            return f;
        return null;
    }

    // In line, or told its place again if it is
    private void Queue(IRadioReceiver ship)
    {
        Waiting w = _waiting.Find(x => x.Ship == ship);
        if (w == null)
        {
            Node3D body = ShipOf(ship);
            w = new Waiting
            {
                Ship = ship,
                Wait = Line.Join(Who(ship), at => _docks.Find(d => d.Number == at.Dock) is HangarDock d && (d.Pads.Count == 0 || IsInstanceValid(body) && d.PadNumbered(at.Pad)?.Fits(body) == true), () => true),
            };
            _waiting.Add(w);
        }
        w.Told = Line.PlaceOf(w.Wait.Who);
        ship.Queued(this, w.Told, 0);
        Say(ship, string.Format(QueuedText, w.Told), QueuedSpeech);
    }

    private void Unqueue(IRadioReceiver ship)
    {
        if (_waiting.Find(x => x.Ship == ship) is not Waiting w)
            return;
        _waiting.Remove(w);
        Line.Leave(w.Wait.Who);
        if (ship is GodotObject o && IsInstanceValid(o))
            ship.Queued(this, 0, 0);
    }

    private double _sinceTurns;

    // The pilots in line: called when a pad is free for them, passed over when they don't answer, told as they move up;
    // out of reach, off, or cleared elsewhere, out of the line
    private void Turns()
    {
        _sinceTurns += GetPhysicsProcessDeltaTime();
        if (_waiting.Count == 0 || _sinceTurns < 0.5)
            return;
        _sinceTurns = 0;
        // Whoever is on a pad with nothing to do leaves it to the first in line
        if (On && Carrier == null && Universe.Current is { IsGuest: false, Book: StationBook book } universe && book.Find(Id) is StationBook.Station here)
            CargoShips.MakeRoom(here, p => _waiting[0].Wait.Fits((p.Dock, p.Number)), universe.State, book, universe.Account);
        foreach (Waiting w in _waiting.ToList())
        {
            if (!On || w.Ship is not GodotObject o || !IsInstanceValid(o) || !w.Ship.RadioOn || w.Ship.RadioPosition.DistanceTo(GlobalPosition) > w.Ship.RadioRange ||
                All.Any(s => s != this && s.DockOf(w.Ship) != null))
            {
                Unqueue(w.Ship);
                continue;
            }
            if (w.Wait.Kept != null && w.Until <= _now)
            {
                Unqueue(w.Ship);
                Say(w.Ship, PassedText, PassedSpeech);
                continue;
            }
            (HangarDock Dock, LandingPad Pad)? free = PlaceFor(w.Ship);
            (int Dock, int Pad)? pad = free is (HangarDock d, var p) ? (d.Number, p?.Number ?? 0) : null;
            int place = Line.PlaceOf(w.Wait.Who);
            if (pad != w.Wait.Kept)
            {
                // Someone sat on the pad kept for it (a ship that slipped in): another, or back to waiting, its place kept
                w.Wait.Kept = pad;
                if (pad is (int dock, int number))
                {
                    w.Until = _now + ConfirmSeconds;
                    Say(w.Ship, string.Format(TurnText, dock, number, ConfirmSeconds), TurnSpeech, dock, number);
                }
                w.Ship.Queued(this, place, pad != null ? ConfirmSeconds : 0);
            }
            else if (place != w.Told && pad == null)
                w.Ship.Queued(this, place, 0);
            w.Told = place;
        }
    }

    // The dock's pads nobody has. The station's own ships only pass through: they take none
    private IEnumerable<LandingPad> FreePads(HangarDock dock) =>
        dock.Pads.Where(p => _cleared.All(c => c.Pad != p) && !CargoOn(dock, p) && p.Occupant == null);

    // The dock can take the ship: a pad that fits it and is no one else's; or no pads, no one else in it, and not held
    // for the station's own ships
    private bool Free(HangarDock dock, Node3D ship, out LandingPad pad)
    {
        pad = null;
        if (dock.Pads.Count == 0)
            return !_cleared.Any(c => c.Dock == dock && !c.Passing);
        pad = FreePads(dock).FirstOrDefault(p => p.Fits(ship));
        return pad != null;
    }

    // A beacon gives its data to whoever flies the ship
    private void News(IRadioReceiver ship)
    {
        if (GetParent() is not CommercialBeacon || Xpace.World.Universe.Current is not Xpace.World.Universe universe || universe.IsGuest ||
            universe.Book?.Beacons.FirstOrDefault(b => b.Id == Id) is not Xpace.World.StationBook.Beacon beacon || universe.PilotOf(ShipOf(ship)) is not Xpace.World.PilotRecord pilot)
            return;
        int stations = Xpace.World.MarketNews.Hear(pilot, beacon, universe.State, universe.Book, universe.Account);
        universe.Touch(pilot);
        Say(ship, string.Format(NewsText, stations), NewsSpeech);
    }

    // A gate clears a ship to go through, the toll taken from its pilot then (a ship flown by the game pays none)
    private void Transit(IRadioReceiver ship)
    {
        if (Gate == null)
        {
            Say(ship, NoGateText, NoGateSpeech);
            return;
        }
        Node3D body = ShipOf(ship);
        if (Security?.Refuses(body) == true)
        {
            Say(ship, TransitDeniedText, TransitDeniedSpeech);
            return;
        }
        long toll = Laws?.Toll ?? 0;
        if (toll > 0 && Xpace.World.Universe.Current is Xpace.World.Universe universe && !universe.IsGuest &&
            universe.PilotOf(body) is Xpace.World.PilotRecord pilot)
        {
            if (pilot.Credits < toll)
            {
                Say(ship, string.Format(TollText, toll), TollSpeech);
                return;
            }
            pilot.Credits -= toll;
            if (Cash is Xpace.World.IAccount cash)
                cash.Credits += toll;
            universe.Touch(pilot);
        }
        else
            toll = 0;
        Gate.Clear(body, ClearanceSeconds);
        Say(ship, string.Format(TransitText, Gate.Leads, toll), TransitSpeech);
    }

    private void Launch(IRadioReceiver ship)
    {
        Clearance c = Of(ship);
        if (c == null || !c.Docked)
        {
            Say(ship, NotDockedText, NotDockedSpeech);
            return;
        }
        if (!Manned)
        {
            Say(ship, NoOperatorText);
            return;
        }
        if (Security?.Detains(ShipOf(ship)) == true && Security.Jurisdiction(ShipOf(ship)) is (_, World.CrimeRecord record))
        {
            Say(ship, string.Format(HeldText, record.Bounty), HeldSpeech);
            return;
        }
        c.Departing = true;
        Doors(c.Dock);
        if (c.Pad is { Steady: false })
            Say(ship, UnsteadyText);
        else
            Say(ship, string.Format(LaunchText, c.Dock.Number, c.Pad?.Number ?? 0), LaunchSpeech, c.Dock.Number);
    }

    /// <summary>
    /// Gives a ship that starts the game here a pad as if it had docked: cleared to it and sitting on it, the door shut.
    /// The pad it asks for if that is free, else the nearest free one that fits; false if none. Only where the station
    /// acts (alone or the host).
    /// </summary>
    public bool Berth(IRadioReceiver ship, int dock = 0, int pad = 0)
    {
        Node3D body = ShipOf(ship);
        if (body is not Xpace.Ship.ShipBody held || Of(ship) != null)
            return false;
        Clearance c = null;
        foreach (HangarDock d in _docks.OrderBy(d => d.Number == dock ? 0 : 1).ThenBy(d => d.Number))
            if (Free(d, body, out LandingPad p) && p != null)
            {
                if (d.Number == dock && pad > 0 && d.PadNumbered(pad) is LandingPad asked && asked != p && asked.Fits(body) &&
                    _cleared.All(x => x.Pad != asked) && !CargoOn(d, asked) && asked.Occupant == null)
                    p = asked;
                c = new Clearance { Dock = d, Pad = p, Ship = ship, Docked = true, Until = _now + ClearanceSeconds };
                break;
            }
        if (c == null)
            return false;
        _cleared.Add(c);
        c.Pad.AssignedTo = body;
        c.Pad.Berth(held);
        ship.Cleared(this, c.Dock.Number, c.Pad.Number);
        Doors(c.Dock);
        return true;
    }

    /// <summary>The ship is in one of the station's hangars (docked or not: a ship that slipped in counts).</summary>
    public bool Inside(Node3D ship) => ship != null && _docks.Any(d => d.Holds(ship));

    /// <summary>The ship is cleared to dock here and on its way in (or docked), not leaving.</summary>
    public bool Expects(Node3D ship) =>
        ship != null && _cleared.Any(c => !c.Departing && c.Ship is GodotObject o && IsInstanceValid(o) && ShipOf(c.Ship) == ship);

    /// <summary>
    /// The ship is docked here: on the pad it was cleared to (and not leaving), or on any of the station's pads without
    /// clearance (it slipped in: the pad's clamps took it; the market can't tell).
    /// </summary>
    public bool DockedHere(Node3D ship) =>
        ship != null && (_cleared.Any(c => c.Docked && !c.Departing && c.Ship is GodotObject o && IsInstanceValid(o) && ShipOf(c.Ship) == ship) ||
                         _docks.Any(d => d.Pads.Any(p => p.Stowaway && p.HeldShip == ship || p.Occupant == ship && p.Docks(ship))));

    /// <summary>What a cargo ship and the station say to each other, heard by the ships in its zone.</summary>
    public void Traffic(string ship, string ask, string askSpeech, string answer, string answerSpeech, int dock = 0, int pad = 0)
    {
        RadioVoicePack pilot = RadioVoiceSet.Pilots.Pick(ship);       // the ship's commander, the same at every station
        foreach (IRadioReceiver to in _inside.Where(r => r is GodotObject o && IsInstanceValid(o)))
        {
            if (ask != null && Radio.Hears(to, this))
                to.Hear(this, string.Format(ask, ship), pilot?.Speech(askSpeech) ?? "");
            Say(to, string.Format(answer, ship, dock, pad), answerSpeech, ship, dock, pad);
        }
    }

    /// <summary>A ship sits on that pad, cleared to it or not.</summary>
    public bool Occupied(int dock, int pad) => _docks.FirstOrDefault(d => d.Number == dock)?.PadNumbered(pad)?.Occupant != null;

    /// <summary>A pilot's ship is cleared to that pad.</summary>
    public bool PilotOn(int dock, int pad) => _cleared.Any(c => c.Ship != null && c.Dock.Number == dock && c.Pad?.Number == pad);

    /// <summary>A cargo ship has that pad (the universe's record says so).</summary>
    private bool CargoOn(HangarDock dock, LandingPad pad) =>
        Carrier == null && Xpace.World.Universe.Current is Xpace.World.Universe universe && Xpace.World.CargoShips.Taken(universe.State, Id, dock.Number, pad.Number);

    /// <summary>A ship passing through a hangar: the door stays open for it, and pilots can still be cleared there.</summary>
    public void OpenFor(int dock, Node3D ship, double seconds)
    {
        if (_docks.FirstOrDefault(d => d.Number == dock) is not HangarDock door)
            return;
        if (_cleared.FirstOrDefault(c => c.Dock == door && c.Passing && c.Held == ship) is Clearance held)
            held.Until = _now + seconds;
        else
            _cleared.Add(new Clearance { Dock = door, Held = ship, Passing = true, Until = _now + seconds });
        Doors(door);
    }

    /// <summary>A dock the station's own ships use (its police): opened for them. Its pads are still given meanwhile; with none, it is no one else's.</summary>
    public void Hold(HangarDock dock, Node3D ship, double seconds)
    {
        _cleared.Add(new Clearance { Dock = dock, Held = ship, Until = _now + seconds });
        Doors(dock);
    }

    // A clearance lasts its time, and on while the ship is in the hangar; docked on its pad, it no longer needs the
    // door; leaving after a launch, once out of the hangar, the clearance is over
    private void Clearances()
    {
        foreach (Clearance c in _cleared.ToList())
        {
            if (c.Ship == null)
            {
                if (c.Until <= _now)
                    End(c);
                continue;
            }
            bool gone = c.Ship is not GodotObject o || !IsInstanceValid(o);
            Node3D body = gone ? null : ShipOf(c.Ship);
            if (!gone && c.Dock.Holds(body))
            {
                c.Until = _now + ClearanceSeconds;
                if (!c.Docked && c.Pad != null && c.Pad.Docks(body))
                {
                    c.Docked = true;
                    Doors(c.Dock);
                    if (Carrier == null && Universe.Current is Universe universe)
                        Registries.Log(universe.State.Station(Id), (c.Ship as IRadio)?.Callsign, universe.State.Clock, c.Dock.Number, c.Pad.Number);
                    Say(c.Ship, string.Format(DockedText, c.Dock.Number, c.Pad.Number), DockedSpeech, c.Dock.Number);
                    if (Carrier == null && Universe.Current is { IsGuest: false } insurer && insurer.PilotOf(body) is PilotRecord pilot && Escapes.Insure(pilot))
                    {
                        long fee = InsuranceRules.Current.Charge(pilot, pilot.Ship.Hull, pod: true);
                        insurer.Touch(pilot);
                        Say(c.Ship, string.Format(InsuredText, fee));
                    }
                }
                continue;
            }
            if (!gone && !c.Departing && c.Until > _now)
                continue;
            End(c);
            if (gone)
                continue;
            c.Ship.Cleared(this, 0, 0);
            if (c.Departing)
                Say(c.Ship, string.Format(DepartedText, c.Dock.Number), DepartedSpeech, c.Dock.Number);
            else
                Say(c.Ship, string.Format(ExpiredText, c.Dock.Number), ExpiredSpeech, c.Dock.Number);
        }
    }

    private void End(Clearance c)
    {
        _cleared.Remove(c);
        // (a ship destroyed is gone, and its radio with it: its pad is nobody's)
        if (c.Pad != null && (!IsInstanceValid(c.Pad.AssignedTo) || Valid(c.Ship) && c.Pad.AssignedTo == ShipOf(c.Ship)))
            c.Pad.AssignedTo = null;
        Doors(c.Dock);
    }

    // A dock's door is open while a ship it cleared is on its way in or out (or the station's own ships use it)
    // A hangar's watch noticed a ship it can't tell: the door stays shut until it has been gone a while; everyone in the
    // zone is told
    private readonly HashSet<HangarDock> _lockedDown = new();

    private void Lockdowns()
    {
        foreach (HangarDock dock in _docks)
        {
            bool alarm = dock.Watch?.Alarm == true;
            if (alarm == _lockedDown.Contains(dock))
                continue;
            if (alarm)
                _lockedDown.Add(dock);
            else
                _lockedDown.Remove(dock);
            Doors(dock);
            foreach (IRadioReceiver to in _inside.Where(r => r is GodotObject o && IsInstanceValid(o)))
                Say(to, string.Format(alarm ? LockdownText : LockdownOverText, dock.Number), alarm ? LockdownSpeech : LockdownOverSpeech);
        }
    }

    /// <summary>The hangar is shut for a ship its watch can't tell.</summary>
    public bool LockedDown(HangarDock dock) => _lockedDown.Contains(dock);

    private void Doors(HangarDock dock)
    {
        Node3D user = null;
        bool open = false, own = false;
        foreach (Clearance c in _cleared)
        {
            if (c.Dock != dock)
                continue;
            if (!c.Passing && (c.Ship == null || c.Pad == null))
                user = c.Held ?? (Valid(c.Ship) ? ShipOf(c.Ship) : null);
            open |= c.Ship == null || c.Pad == null || !c.Docked || c.Departing;
            own |= c.Held != null;                  // the station's own ships come and go, shut or not
        }
        dock.Use(user, open && (own || !_lockedDown.Contains(dock)));
    }

    private static bool Valid(IRadioReceiver ship) => ship is GodotObject o && IsInstanceValid(o);

    private Clearance Of(IRadioReceiver ship) => ship == null ? null : _cleared.FirstOrDefault(c => c.Ship == ship);

    /// <summary>The dock cleared for the ship, if any.</summary>
    public HangarDock DockOf(IRadioReceiver ship) => Of(ship)?.Dock;

    /// <summary>The pad in it cleared for the ship, if any.</summary>
    public LandingPad PadOf(IRadioReceiver ship) => Of(ship)?.Pad;

    private static Node3D ShipOf(IRadioReceiver radio) => Combat.ShipOf(radio as Node) ?? radio as Node3D;
}
