using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;
using Xpace.Menu;
using Xpace.Net;
using Xpace.Ship;
using Xpace.Space;

namespace Xpace.World;

/// <summary>
/// The universe as this machine has it (an autoload). The machine that owns it, the host or a player alone, holds
/// its whole <see cref="State"/>, changes it and keeps it on disk (<see cref="Open"/>, saved a few seconds after a
/// change and on the way out). A guest owns none of it: it keeps what the host sends it of its own pilot
/// (<see cref="Me"/>) and of what it looks at (<see cref="Document"/>), and asks the host for anything it wants done
/// (<see cref="Ask"/>), as it asks a station to dock.
///
/// Pilots are players, known by an id of their own (<see cref="LocalPilotId"/>): a guest says who flies its ship
/// when it comes (<see cref="Session.Introduce"/>), so its pilot's record is the same whichever ship or peer number
/// it has. Which pilot flies a ship: <see cref="PilotOf"/>.
///
/// Its clock (<see cref="UniverseState.Clock"/>) and each pilot's played time run while they play.
/// </summary>
public partial class Universe : Node
{
    public const string DefaultFolder = "user://universe";

    /// <summary>The topic of the document that carries a guest's own pilot's record.</summary>
    public const string PilotTopic = "pilot";

    /// <summary>A change is saved this long after it; the clocks alone, this often.</summary>
    [Export] public double SaveAfterSeconds = 5, SaveEverySeconds = 60;
    /// <summary>How much of a physics step the universe's own work and saving may take, milliseconds: the rest waits for the next.</summary>
    [Export] public double SliceMilliseconds = 1;
    /// <summary>How much the game allocates between collections of the young generation, megabytes.</summary>
    [Export] public int CollectEveryMegabytes = 4;

    /// <summary>A guest repeats who flies its ship this often until the host answers.</summary>
    [Export] public double IntroduceEverySeconds = 2;

    public static Universe Current { get; private set; }

    /// <summary>The universe this machine owns (on a guest it waits unused: the host's is the one that counts).</summary>
    public UniverseState State { get; private set; } = new();

    /// <summary>Where it is kept; null: only in memory (a test, a scene run on its own).</summary>
    public string Folder { get; private set; }

    /// <summary>This machine's player, to every universe (XPACE_PILOT names another: several players on one computer).</summary>
    public string LocalPilotId
    {
        get => _localId ??= OS.GetEnvironment("XPACE_PILOT") is { Length: > 0 } id ? id
                            : GameSettings.Current?.PilotId is { Length: > 0 } p ? p : "local";
        set => _localId = value;
    }

    public string LocalPilotName
    {
        get => _localName ?? MainMenu.PlayerName;
        set => _localName = value;
    }

    private string _localId, _localName;

    /// <summary>This machine plays in another's universe.</summary>
    public bool IsGuest => _session is { IsHost: false };

    /// <summary>This machine's pilot: the record itself, or on a guest the host's copy of it (null until it comes).</summary>
    public PilotRecord Me => IsGuest ? _mine : State.Pilot(LocalPilotId, LocalPilotName);

    /// <summary>This machine's pilot's record changed, or a document came (its topic; <see cref="PilotTopic"/> for the pilot).</summary>
    public event Action<string> Changed;

    private Session _session;
    private PilotRecord _mine;
    private readonly Dictionary<byte, string> _peers = new();              // the host: who flies each guest's ship
    private readonly Dictionary<Node3D, string> _flown = new();            // ships whose pilot was named
    private readonly HashSet<Node3D> _boarded = new();                     // this machine's pilot's ships in play
    private readonly Dictionary<string, string> _documents = new();        // a guest: what the host sent, by topic
    private readonly Dictionary<string, Func<string, string, string>> _answers = new();
    private bool _dirty, _touched;
    private double _sinceChange, _sinceSave, _sinceIntroduced, _sinceFiredSent;
    private readonly HashSet<string> _firedBy = new();                      // pilots who fired since their record was last sent

    public override void _EnterTree()
    {
        Current ??= this;
        Combat.Destroyed += Destroyed;
    }

    public override void _ExitTree()
    {
        Combat.Destroyed -= Destroyed;
        Save();
        if (Current == this)
            Current = null;
    }

    public override void _Notification(int what)
    {
        if (what == NotificationWMCloseRequest)
            Save();
    }

    /// <summary>Plays in the universe kept in <paramref name="folder"/> (made there if there is none).</summary>
    public void Open(string folder = DefaultFolder)
    {
        Save();
        string path = ProjectSettings.GlobalizePath(folder);
        try
        {
            State = UniverseStore.Load(path);
            Folder = path;
            _sinceSave = 0;
        }
        catch (Exception e) when (e is System.IO.IOException or JsonException or InvalidOperationException or UnauthorizedAccessException)
        {
            GD.PushError($"universe: {e.Message}; playing in a new one that will not be saved");
            State = new UniverseState();
            Folder = null;
        }
        _dirty = _touched = false;
    }

    /// <summary>How often the universe's work is brought up to date (<see cref="CargoShips"/>), seconds of universe time.</summary>
    [Export] public double WorkEverySeconds = 5;

    /// <summary>What the universe's stations are; with it, the universe works by itself (<see cref="CargoShips"/>).</summary>
    public StationBook Book { get; private set; }

    private double _sinceWork;

    /// <summary>Starts the universe's work, for the sectors of <paramref name="map"/>.</summary>
    public void Run(Xpace.Space.SectorMap map)
    {
        Book ??= StationBook.Read(map);
        Contracts.Rules = map?.Contracts ?? new ContractRules();
        InsuranceRules.Current = map?.Insurance ?? new InsuranceRules();
        Contracts.Story = map?.Story ?? Array.Empty<StoryChain>();
        Answer(Contracts.Topic, Xpace.Space.ContractBoard.Desk);
        Answer(Crews.Topic, Crews.Desk);
        Answer(Xpace.Space.StaffDesk.Topic, Xpace.Space.StaffDesk.Desk);
        Answer(Xpace.Space.BaseDesk.Topic, Xpace.Space.BaseDesk.Desk);
        Answer(CrewDisk.Topic, CrewDisk.Desk);
        Answer(Xpace.Space.FleetDesk.Topic, Xpace.Space.FleetDesk.Desk);
        Answer(Escapes.Topic, Escapes.Desk);
        CargoShips.Muster(State, Book, Account);
        Populate(map);
        Answer(FuelTopic, (pilot, text) =>
        {
            if (double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double burnt) && burnt > 0 && State.Pilot(pilot) is { } record)
            {
                double tank = (ResourceLoader.Exists(record.Ship.Hull) ? Xpace.World.ResourceCache.Load<Xpace.Ship.ShipSpec>(record.Ship.Hull)?.FuelTank : 0) ?? 0;
                record.Ship.Fuel = Math.Max(0, (record.Ship.Fuel < 0 ? tank : record.Ship.Fuel) - burnt);
            }
            return null;
        });
        Answer(ScanTopic, (pilot, text) =>
        {
            string[] asked = text.Split(' ');
            if (asked.Length != 2 || !ushort.TryParse(asked[0], out ushort id) || !int.TryParse(asked[1], out int number) || Xpace.Net.SessionNode.Instance?.NodeOf(id) is not Node3D ship)
                return null;
            Xpace.Ship.ScanReading reading = Scan(ship);
            reading.Asked = number;
            return JsonSerializer.Serialize(reading);
        });
        Answer(JettisonTopic, (pilot, _) =>
        {
            if (ShipOf(pilot) is Node3D ship && State.Pilot(pilot) is { } record && record.Ship.Cargo.Count > 0)
            {
                Spill(ship, record);
                Touch(record);
            }
            return null;
        });
    }

    // A universe kept on disk has its people; a test's doesn't, unless it sets Population itself
    private void Populate(Xpace.Space.SectorMap map)
    {
        if (Folder != null && map?.Population != null)
            Population = map.Population;
        CargoShips.Population = Population;
        People.Muster(State, Population, Book, Account);
    }

    /// <summary>The free people of this universe as they are set up, if it has any.</summary>
    public PopulationSpec Population { get; set; }

    /// <summary>A station or gate's new name and callsign (empty: leave it). Other machines are told.</summary>
    public void Rename(string station, string title, string callsign)
    {
        StationRecord record = State.Station(station);
        if (!string.IsNullOrEmpty(title))
            record.Title = title;
        if (!string.IsNullOrEmpty(callsign))
            record.Callsign = Xpace.Space.Radio.Callsign(callsign, null);
        Touch();
        Renamed?.Invoke(station, record.Callsign, record.Title);
    }

    /// <summary>The modules a station has now, by id (null: nothing known of it).</summary>
    public IReadOnlyList<string> ModulesOf(string station) => WorksOf(station)?.Modules;

    private readonly Works _works = new();
    private bool _worksChanged;
    private double _sinceWorksTold;
    private readonly Dictionary<string, (string Site, double Share, bool Yard)> _worksSeen = new();
    private readonly Dictionary<string, string> _ownersSeen = new();

    /// <summary>A station's modules and what is being built there, as this machine knows it (null: nothing known).</summary>
    public WorksView WorksOf(string station) =>
        string.IsNullOrEmpty(station) ? null : IsGuest ? _works.Told(station) : State.Stations.ContainsKey(station) ? Works.Of(State, station) : null;

    /// <summary>The bases built in play, as this machine knows them.</summary>
    public IEnumerable<BaseRecord> BasesBuilt => IsGuest ? _works.Bases : State.Bases.Values.OrderBy(b => b.Number);

    /// <summary>The universe's owner: something was built, or begun, at a station. Whoever shows it follows, here and on the guests.</summary>
    public void TellWorks(string station)
    {
        _dirty = _worksChanged = true;
        Fitted?.Invoke(station);
    }

    // Yards fill up a little at a time: told by tenths, and every few seconds at most
    private void WatchWorks(double delta)
    {
        _sinceWorksTold += delta;
        if (_sinceWorksTold < 2)
            return;
        _sinceWorksTold = 0;
        foreach (SiteRecord site in State.Sites.Values)
        {
            WorksView view = Works.Of(State, site.Station);
            var now = (site.Id, view.Share, view.Yard);
            if (!_worksSeen.TryGetValue(site.Station, out var seen) || seen != now)
            {
                _worksSeen[site.Station] = now;
                TellWorks(site.Station);
            }
        }
        // Bought, sold, taken over or left: a station's sign follows
        foreach ((string id, StationRecord station) in State.Stations.ToList())
            if (!_ownersSeen.TryGetValue(id, out string seen) || seen != station.Owner)
            {
                _ownersSeen[id] = station.Owner;
                TellWorks(id);
            }
        if (!_worksChanged)
            return;
        _worksChanged = false;
        if (_peers.Count == 0)
            return;
        string text = Works.Write(State);
        foreach (byte peer in _peers.Keys)
            _session?.SendDocument(peer, Works.Topic, text);
    }

    /// <summary>What a station is made of, or what is being built there, changed (empty: any of them may have).</summary>
    public event Action<string> Fitted;

    /// <summary>A station's modules change: what it makes, and what is seen of it.</summary>
    public void Fit(string station, List<string> modules)
    {
        State.Station(station).Modules = modules;
        Book?.Find(station)?.Fit(modules, Construction.Demand(State, station));
        Touch();
        TellWorks(station);
    }

    /// <summary>A station changes hands, with the ships that work for it.</summary>
    public void Transfer(string station, string owner)
    {
        StationRecord record = State.Station(station);
        foreach (CargoShipRecord ship in State.CargoShips.Values.Where(s => s.Home == station && s.Owner == record.Owner))
        {
            ship.Owner = owner;
            Crews.Serve(ship, owner, State);
        }
        foreach (ShipOrderRecord order in State.ShipOrders.Values.Where(o => o.Home == station && o.Owner == record.Owner))
            order.Owner = owner;
        record.Owner = owner;
        Touch();
    }

    /// <summary>A station was renamed: its id, callsign and title.</summary>
    public event Action<string, string, string> Renamed;

    private readonly Dictionary<string, (string Callsign, string Title)> _names = new();

    /// <summary>A guest: what the host says a station is called now.</summary>
    public void ShowName(string station, string callsign, string title) => _names[station] = (callsign, title);

    /// <summary>The callsign a station was given in play (empty: none).</summary>
    public string CallsignOf(string station) =>
        IsGuest ? _names.GetValueOrDefault(station).Callsign : State.Stations.GetValueOrDefault(station ?? "")?.Callsign;

    /// <summary>The name a station was given in play (empty: none).</summary>
    public string TitleOf(string station) =>
        IsGuest ? _names.GetValueOrDefault(station).Title : State.Stations.GetValueOrDefault(station ?? "")?.Title;

    /// <summary>A station's name on screens, loaded or not.</summary>
    public string NameOf(string station) =>
        TitleOf(station) is { Length: > 0 } given ? given : Book?.Find(station)?.Title ?? station;

    /// <summary>An owner's name on screens (empty: nobody's).</summary>
    public string OwnerName(string owner) =>
        string.IsNullOrEmpty(owner) || owner == Solvency.Abandoned ? "" : Account(owner)?.Name is { Length: > 0 } name ? name : owner;

    /// <summary>The account of an owner (<see cref="StationRecord.Owner"/>): a pilot's, or an organisation's as it was set up; none for no owner.</summary>
    public IAccount Account(string owner)
    {
        if (string.IsNullOrEmpty(owner))
            return null;
        if (owner.StartsWith(PilotRecord.OwnerPrefix))
            return State.Pilot(owner[PilotRecord.OwnerPrefix.Length..]);
        if (owner.StartsWith(PersonRecord.OwnerPrefix))
            return State.People.GetValueOrDefault(owner);
        return State.Organisation(owner, () =>
        {
            Organisation spec = OrganisationCatalog.Find(owner);
            return new OrganisationRecord { Id = owner, Name = spec?.Name ?? owner, Credits = spec?.StartingCredits ?? 0, Margin = spec?.Personality?.Margin ?? 0.15, Parent = spec?.Parent?.Id ?? "" };
        });
    }

    /// <summary>A new universe kept only in memory.</summary>
    public void Forget()
    {
        Save();
        State = new UniverseState();
        Folder = null;
        _dirty = _touched = false;
    }

    /// <summary>The universe is about to be written: what keeps its state in nodes puts it in the records now.</summary>
    public event Action Saving;

    /// <summary>
    /// Ends the universe kept in <paramref name="folder"/> for good: nothing of it is saved, its folder and the pilot's
    /// diskettes (in <paramref name="disks"/>; null: none) are deleted, and play goes on in a new one kept only in
    /// memory (the next <see cref="Open"/> starts it afresh).
    /// </summary>
    public void Delete(string folder = DefaultFolder, string disks = DisksFolder)
    {
        _saving = null;
        _writing?.Wait();
        State = new UniverseState();
        Folder = null;
        _dirty = _touched = false;
        foreach (string gone in new[] { folder, disks })
        {
            if (string.IsNullOrEmpty(gone))
                continue;
            string path = ProjectSettings.GlobalizePath(gone);
            try
            {
                if (System.IO.Directory.Exists(path))
                    System.IO.Directory.Delete(path, true);
            }
            catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
            {
                GD.PushError($"universe: couldn't delete {path}: {e.Message}");
            }
        }
    }

    /// <summary>Where the pilot's ship diskette and the insurer's copy are kept.</summary>
    public const string DisksFolder = "user://disks";

    /// <summary>Writes the universe to its folder now, if it changed.</summary>
    public void Save()
    {
        Saving?.Invoke();
        if (_saving != null)
        {
            _saving = null;
            _dirty = true;
        }
        _writing?.Wait();
        if (!_dirty || Folder == null || IsGuest)
            return;
        try
        {
            UniverseStore.Save(State, Folder);
            _dirty = _touched = false;
            _sinceSave = 0;
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
        {
            GD.PushError($"universe: couldn't save to {Folder}: {e.Message}");
        }
    }

    /// <summary>
    /// The state changed (saved a moment later). With a pilot: their record changed, and they hear of it, here
    /// (<see cref="Changed"/>) or on the guest they play from.
    /// </summary>
    public void Touch(PilotRecord pilot = null)
    {
        _dirty = _touched = true;
        _sinceChange = 0;
        if (pilot == null)
            return;
        if (pilot.Id == LocalPilotId && !IsGuest)
            Changed?.Invoke(PilotTopic);
        foreach ((byte peer, string id) in _peers)
            if (id == pilot.Id)
                _session?.SendDocument(peer, PilotTopic, JsonSerializer.Serialize(pilot));
    }

    // ---------- pilots and ships ----------

    /// <summary>Names the pilot of a ship (the ones the session knows find their own: see <see cref="PilotOf"/>).</summary>
    public void Fly(Node3D ship, string pilot)
    {
        if (pilot == null)
            _flown.Remove(ship);
        else
            _flown[ship] = pilot;
    }

    /// <summary>Who someone is to everyone else, for bounties and memories: a player's id, or a free person's; null: nobody known.</summary>
    public string ActorOf(Node3D ship) =>
        PilotIdOf(ship) ?? (ship is Xpace.Ship.ShipBody { Actor: { Length: > 0 } actor } ? actor : null);

    /// <summary>An actor's account: a player's or a free person's.</summary>
    public IAccount AccountOfActor(string actor) =>
        string.IsNullOrEmpty(actor) ? null : actor.StartsWith(PersonRecord.OwnerPrefix) ? State.People.GetValueOrDefault(actor) : State.Pilot(actor);

    /// <summary>The id of the pilot flying <paramref name="ship"/>, if a player flies it.</summary>
    public string PilotIdOf(Node3D ship)
    {
        if (ship == null || !IsInstanceValid(ship))
            return null;
        if (_flown.TryGetValue(ship, out string id))
            return id;
        if (ship is RemoteShip { NetId: var remote } && NetIds.IsPlayerShip(remote))
            return _peers.GetValueOrDefault(NetIds.Owner(remote));
        return FliesHere(ship) ? LocalPilotId : null;
    }

    // Whether the ship is one this machine's pilot owns, by its NetBody: found by walking the ship's children, so asked
    // once a physics step for each ship however often its devices look up their record
    private readonly Dictionary<Node3D, bool> _flies = new();
    private ulong _fliesStep = ulong.MaxValue;

    private bool FliesHere(Node3D ship)
    {
        ulong step = Sectors.Step;
        if (step != _fliesStep)
        {
            _flies.Clear();
            _fliesStep = step;
        }
        if (!_flies.TryGetValue(ship, out bool flies))
            _flies[ship] = flies = ship.GetChildren().OfType<NetBody>().FirstOrDefault() is { OwnedBy: NetOwner.Pilot, IsLocal: true, Puppet: false };
        return flies;
    }

    /// <summary>The record of the pilot flying <paramref name="ship"/> (the owner of the universe only).</summary>
    public PilotRecord PilotOf(Node3D ship) =>
        !IsGuest && PilotIdOf(ship) is string id ? State.Pilot(id, id == LocalPilotId ? LocalPilotName : null) : null;

    /// <summary>
    /// Who the ship's radio says it is: its own callsign; a false one out of a pirate base's making
    /// (<see cref="UniverseState.Forged"/>, which a station takes as a ship of its own until it is found out); or a
    /// callsign on nobody's record (null forged and not its own: <see cref="Identity.Unknown"/>).
    /// </summary>
    public (Identity Kind, ForgedRecord Forged) IdentityOf(Node3D ship)
    {
        IRadio radio = ship == null ? null : Radio.All(ship).FirstOrDefault(r => Combat.ShipOf(r as Node) == ship);
        string sign = radio?.Callsign ?? "";
        if (State.Forged.TryGetValue(sign, out ForgedRecord forged))
            return (Identity.Forged, forged);
        // Sending another callsign (another machine's ship as its owner says): one on nobody's record
        bool another = radio is Xpace.Ship.RadioDevice { Sending: not null } || radio is Xpace.Net.RemoteRadio { SendsAnother: true };
        return (another ? Identity.Unknown : Identity.Own, null);
    }

    /// <summary>The ship <paramref name="pilot"/> flies in this scene (the owner of the universe), or null.</summary>
    public Node3D ShipOf(string pilot)
    {
        foreach ((Node3D ship, string id) in _flown)
            if (id == pilot && IsInstanceValid(ship) && ship.IsInsideTree())
                return ship;
        if (pilot == LocalPilotId && _boarded.FirstOrDefault(s => IsInstanceValid(s) && s.IsInsideTree()) is Node3D mine)
            return mine;
        foreach ((byte peer, string id) in _peers)
            if (id == pilot && SessionNode.Instance?.NodeOf(NetIds.PlayerShip(peer)) is Node3D theirs)
                return theirs;
        return null;
    }

    /// <summary>
    /// The station (its callsign) where <paramref name="pilot"/> is on foot, as this machine knows (the owner of the
    /// universe: its own player's walker and the ones its guests send), or null.
    /// </summary>
    public string OnFootAt(string pilot)
    {
        if (pilot == LocalPilotId && Xpace.OnFoot.Walker.Local is { } walker && IsInstanceValid(walker))
            return walker.State()?.Station;
        foreach ((byte peer, string id) in _peers)
            if (id == pilot && _session?.WalkerOf(peer) is WalkerState state)
                return state.Station;
        return null;
    }

    private readonly Dictionary<string, ulong> _billed = new();

    /// <summary>A player's ship blew up (here or on its owner's machine): its cargo went with it, and the insurer's new ship comes loaded.</summary>
    public void Lose(Node3D ship)
    {
        if (PilotOf(ship) is PilotRecord pilot)
        {
            Spill(ship, pilot);
            Crews.Lost(State, pilot.Ship);
            if (SessionNode.Instance?.IdOf(ship) is ushort lost)
                TellCrew(lost);
            pilot.Ship.Magazine.Clear();
            pilot.Ship.Fuel = -1;
            Escapes.Insure(pilot);
            // (told by the hull and by whoever saw it blow up: one loss, one bill)
            ulong step = Engine.GetPhysicsFrames();
            if (!IsGuest && (!_billed.TryGetValue(pilot.Id, out ulong last) || step - last > (ulong)Engine.PhysicsTicksPerSecond))
            {
                _billed[pilot.Id] = step;
                InsuranceRules.Current.Charge(pilot, pilot.Ship.Hull, pod: false);
            }
            Touch(pilot);
        }
    }

    /// <summary>The pilot flying the ship throws everything out of the hold. On a guest, the host does it.</summary>
    public void Jettison(Node3D ship)
    {
        if (IsGuest)
            Ask(JettisonTopic, "");
        else if (PilotOf(ship) is PilotRecord pilot && pilot.Ship.Cargo.Count > 0)
        {
            Spill(ship, pilot);
            Touch(pilot);
        }
    }

    public const string JettisonTopic = "jettison", FuelTopic = "fuel", ScanTopic = "scan";

    /// <summary>A guest's pilot burnt fuel: the host hears of it now and then, and keeps the record.</summary>
    public void Burnt(double tonnes)
    {
        if (!IsGuest)
            return;
        _burnt += tonnes;
        if (Time.GetTicksMsec() - _burntSent < FuelReportMilliseconds)
            return;
        _burntSent = Time.GetTicksMsec();
        Ask(FuelTopic, _burnt.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
        _burnt = 0;
    }

    private const ulong FuelReportMilliseconds = 2000;
    private double _burnt;
    private ulong _burntSent;

    private void Spill(Node3D ship, PilotRecord pilot)
    {
        Xpace.Space.CargoPod.Spill(ship, (ship as Xpace.Ship.ShipBody)?.LinearVelocity ?? (ship as Xpace.Space.IRadarTarget)?.Velocity ?? Vector3.Zero, pilot.Ship.Cargo.ToList(), pilot.Id,
            pilot.Ship.Cargo.Keys.ToDictionary(g => g, g => pilot.Ship.StolenOf(g) + pilot.Ship.ConsignedOf(g)));    // what was carried for others isn't the pilot's
        pilot.Ship.Empty();
    }

    /// <summary>The tonnes a pilot's hold has free.</summary>
    public int Room(PilotRecord pilot) => (ResourceLoader.Exists(pilot.Ship.Hull) ? Xpace.World.ResourceCache.Load<Xpace.Ship.ShipSpec>(pilot.Ship.Hull)?.CargoCapacity ?? 0 : 0) - pilot.Ship.Tonnes;

    /// <summary>How many missiles of each of its factory models the pilot's new ship comes with.</summary>
    public static int RackSize(PilotRecord pilot) => Hull(pilot)?.MissileRack ?? 0;

    /// <summary>How many missile rails the pilot's ship has: the rails of the pylons fitted (<see cref="PylonSpec"/>).</summary>
    public static int Rails(PilotRecord pilot) =>
        Hull(pilot) is ShipSpec hull ? Fittings.Of(hull, pilot.Ship).Values.OfType<PylonSpec>().Sum(p => p.Rails) : 0;

    /// <summary>
    /// How many of <paramref name="item"/> the pilot's ship has aboard: what the record says, or with nothing there,
    /// what a new ship comes with (<see cref="Factory"/>).
    /// </summary>
    public static int Aboard(PilotRecord pilot, Outfit item) => item?.Id is string id ? pilot.Ship.Rack(id, Factory(pilot, item)) : 0;

    /// <summary>
    /// How many of <paramref name="item"/> a new ship comes with: the hull's missiles of each factory model (none of
    /// another model, and never more than its rails take), a full dispenser and magazine.
    /// </summary>
    public static int Factory(PilotRecord pilot, Outfit item) => item switch
    {
        MissileSpec m => Hull(pilot) is ShipSpec hull && hull.FactoryMissiles.Any(f => f?.ResourcePath == m.ResourcePath)
            ? Math.Min(hull.MissileRack, Rails(pilot) / Math.Max(1, hull.FactoryMissiles.Length)) : 0,
        _ => RackSize(pilot, item),
    };

    /// <summary>The missile models the pilot's ship may have aboard: its hull's factory models and any in its record.</summary>
    public static IEnumerable<MissileSpec> MissileModels(PilotRecord pilot)
    {
        var models = new Dictionary<string, MissileSpec>();
        foreach (MissileSpec m in Hull(pilot)?.FactoryMissiles ?? Array.Empty<MissileSpec>())
            if (m?.Id is string id)
                models[id] = m;
        foreach (string id in pilot.Ship.Magazine.Keys)
            if (!models.ContainsKey(id) && MissilesDir + id + ".tres" is string path && ResourceLoader.Exists(path) && Xpace.World.ResourceCache.Load<Resource>(path) is MissileSpec m)
                models[id] = m;
        return models.Values;
    }

    private const string MissilesDir = "res://assets/weapons/missiles/";

    /// <summary>How many missiles the pilot's ship has aboard, of every model.</summary>
    public static int MissilesAboard(PilotRecord pilot) => MissileModels(pilot).Sum(m => Aboard(pilot, m));

    /// <summary>
    /// How many of <paramref name="item"/> the pilot's ship can carry: missiles on the rails the others leave free,
    /// chaff and flares in its dispenser, rounds in its turret's magazine.
    /// </summary>
    public static int RackSize(PilotRecord pilot, Outfit item) => item switch
    {
        MissileSpec m => Math.Max(Aboard(pilot, m), Rails(pilot) - MissileModels(pilot).Where(o => o.Id != m.Id).Sum(o => Aboard(pilot, o))),
        ChaffSpec => Hull(pilot)?.Dispenser?.Chaff ?? 0,
        FlareSpec => Hull(pilot)?.Dispenser?.Flares ?? 0,
        AmmoSpec => FittedTurret(pilot)?.Rounds ?? 0,
        _ => 0,
    };

    /// <summary>The host: a guest's player ship fired a cannon round (its fire event came in); it comes off the magazine.</summary>
    public void FiredRound(Node3D ship)
    {
        if (RecordOf(ship) is PilotRecord pilot && FittedTurret(pilot)?.Ammunition is AmmoSpec ammo)
            Fired(ship, ammo);
    }

    // The turret on the pilot's ship, as fitted
    private static TurretSpec FittedTurret(PilotRecord pilot) =>
        Hull(pilot) is ShipSpec hull ? Fittings.Of(hull, pilot.Ship).Values.OfType<TurretSpec>().FirstOrDefault() : null;

    private static ShipSpec Hull(PilotRecord pilot) =>
        ResourceLoader.Exists(pilot.Ship.Hull) ? Xpace.World.ResourceCache.Load<ShipSpec>(pilot.Ship.Hull) : null;

    /// <summary>
    /// A player's ship let one of <paramref name="item"/> go: a missile launched, chaff or a flare thrown. The guest who
    /// did counts it at once on its copy of the record; the host hears of it from the thing itself, and what it then
    /// sends puts the record right. A gun fires many a second: what is sent goes out at most every
    /// <see cref="FiredSendSeconds"/>.
    /// </summary>
    public void Fired(Node3D ship, Outfit item)
    {
        if (item?.Id is not string model)
            return;
        if (ship is Xpace.Ship.ShipBody { RecordId.Length: > 0 } shown && State.CargoShips.TryGetValue(shown.RecordId, out CargoShipRecord record))
            record.Spent[model] = record.Spent.GetValueOrDefault(model) + 1;
        else if (ship is Xpace.Ship.ShipBody { Base.Length: > 0 } guard && State.Stations.TryGetValue(guard.Base, out StationRecord stores) && stores.Stock.ContainsKey(model))
            stores.Stock[model] = Math.Max(0, stores.Stock[model] - 1);
        if (RecordOf(ship) is not PilotRecord pilot)
            return;
        pilot.Ship.Magazine[model] = Math.Max(0, Aboard(pilot, item) - 1);
        if (!IsGuest)
            _firedBy.Add(pilot.Id);
    }

    public const double FiredSendSeconds = 0.5;

    private void Destroyed(Node3D ship, Node3D by, Vector3 at) => Lose(ship);

    /// <summary>
    /// The record of the pilot flying <paramref name="ship"/> as this machine has it: the owner of the universe, any
    /// player's; a guest, only its own pilot's (the host's copy).
    /// </summary>
    public PilotRecord RecordOf(Node3D ship) =>
        IsGuest ? PilotIdOf(ship) == LocalPilotId ? Me : null : PilotOf(ship);

    /// <summary>
    /// What a cargo scanner reads of a ship: a pilot's hold, a ship on the records', or what the ship carries itself; of
    /// a cargo pod: what is in it and whose seal is on it.
    /// </summary>
    public Xpace.Ship.ScanReading Scan(Node3D ship)
    {
        if (ship is Xpace.Space.CargoPod pod)
        {
            var seen = new Xpace.Ship.ScanReading { Seal = SealOf(pod.SealedBy) };
            if (pod.Good != "" && pod.Tonnes > 0)
            {
                seen.Cargo[pod.Good] = pod.Tonnes;
                if (pod.Stolen)
                    seen.Stolen[pod.Good] = pod.Tonnes;
            }
            seen.Tonnes = seen.Cargo.Values.Sum();
            seen.StolenTonnes = seen.Stolen.Values.Sum();
            return seen;
        }
        var reading = new Xpace.Ship.ScanReading { Callsign = Radio.All(ship).FirstOrDefault(r => Combat.ShipOf(r as Node) == ship)?.Callsign ?? "" };
        var body = ship as Xpace.Ship.ShipBody;
        if (PilotOf(ship) is PilotRecord pilot)
        {
            reading.Cargo = new Dictionary<string, int>(pilot.Ship.Cargo);
            foreach (string good in pilot.Ship.Cargo.Keys)
                if (pilot.Ship.StolenOf(good) > 0)
                    reading.Stolen[good] = pilot.Ship.StolenOf(good);
            reading.Capacity = (ResourceLoader.Exists(pilot.Ship.Hull) ? Xpace.World.ResourceCache.Load<Xpace.Ship.ShipSpec>(pilot.Ship.Hull)?.CargoCapacity : 0) ?? 0;
        }
        else if (body != null && State.CargoShips.TryGetValue(body.RecordId, out CargoShipRecord record))
        {
            if (record.Tonnes > 0 && record.Good != "")
                reading.Cargo[record.Good] = record.Tonnes;
            foreach ((string good, int tonnes) in record.Loot)
            {
                reading.Cargo[good] = reading.Cargo.GetValueOrDefault(good) + tonnes;
                reading.Stolen[good] = reading.Stolen.GetValueOrDefault(good) + tonnes;
            }
            reading.Capacity = body.Spec?.CargoCapacity ?? 0;
        }
        else if (body?.Device<Xpace.Ship.CargoHold>() is Xpace.Ship.CargoHold hold)
        {
            reading.Cargo = new Dictionary<string, int>(hold.Carried.Cargo);
            foreach (string good in hold.Carried.Cargo.Keys)
                if (hold.Carried.StolenOf(good) > 0)
                    reading.Stolen[good] = hold.Carried.StolenOf(good);
            reading.Capacity = hold.Capacity;
        }
        reading.Tonnes = reading.Cargo.Values.Sum();
        reading.StolenTonnes = reading.Stolen.Values.Sum();
        return reading;
    }

    /// <summary>A seal as the scanner reads it: its owner's name, in 8 characters (none: "NO SEAL").</summary>
    public string SealOf(string owner)
    {
        string name = string.IsNullOrEmpty(owner) ? "" : Account(owner)?.Name ?? AccountOfActor(owner)?.Name ?? "";
        name = name.ToUpperInvariant().Replace("-", " ");
        return name == "" ? "NO SEAL" : name.Length > 8 ? name[..8].TrimEnd() : name;
    }

    /// <summary>A ship this machine's pilot flies is in play (its played time runs while one is).</summary>
    public void Board(Node3D ship) => _boarded.Add(ship);

    public void Leave(Node3D ship) => _boarded.Remove(ship);

    // ---------- the session ----------

    /// <summary>Plays through <paramref name="session"/>: a host answers its guests, a guest is told by its host.</summary>
    public void Attach(Session session)
    {
        Detach();
        _session = session;
        _sinceIntroduced = double.MaxValue;
        if (session.IsHost)
        {
            session.PilotIntroduced += Introduced;
            session.Asked += Asked;
        }
        else
        {
            _mine = null;
            session.DocumentArrived += Arrived;
        }
    }

    public void Detach()
    {
        if (_session == null)
            return;
        _session.PilotIntroduced -= Introduced;
        _session.Asked -= Asked;
        _session.DocumentArrived -= Arrived;
        _session = null;
        _peers.Clear();
        _documents.Clear();
        _crews.Clear();
        _works.Forget();
        _mine = null;
    }

    /// <summary>The guests whose pilots the host knows.</summary>
    public IEnumerable<byte> Peers => _peers.Keys;

    /// <summary>The host: the pilot of a guest's ship.</summary>
    public string PilotOfPeer(byte peer) => _peers.GetValueOrDefault(peer);

    private void Introduced(byte peer, string id, string name)
    {
        _peers[peer] = id;
        PilotRecord pilot = State.Pilot(id, name);
        Touch(pilot);
        _session?.SendDocument(peer, Works.Topic, Works.Write(State));
    }

    /// <summary>
    /// The host: how it answers a guest's requests on <paramref name="topic"/>: given the asking pilot's id and what
    /// they ask, the document to send back on the same topic (null: none).
    /// </summary>
    public void Answer(string topic, Func<string, string, string> answer) => _answers[topic] = answer;

    private void Asked(byte peer, string topic, string text)
    {
        if (_peers.GetValueOrDefault(peer) is string pilot && _answers.TryGetValue(topic, out var answer) &&
            answer(pilot, text) is string reply)
            _session.SendDocument(peer, topic, reply);
    }

    /// <summary>
    /// Asks the owner of the universe something on <paramref name="topic"/>. On a guest it goes to the host and the
    /// answer comes later (<see cref="Changed"/>, then <see cref="Document"/>); here it is answered at once.
    /// </summary>
    public void Ask(string topic, string text)
    {
        if (IsGuest)
            _session.Ask(topic, text);
        else if (_answers.TryGetValue(topic, out var answer) && answer(LocalPilotId, text) is string reply)
        {
            _documents[topic] = reply;
            Changed?.Invoke(topic);
        }
    }

    // ---------- who is aboard ----------

    private readonly Dictionary<ushort, Crews.View> _crews = new();

    /// <summary>Who is aboard a ship changed, as this machine knows it (its session id): see <see cref="CrewSeen"/>.</summary>
    public event Action<ushort> CrewChanged;

    /// <summary>The people aboard a ship of the scene, by its session id (0: this machine's own ship): only the universe's owner has them.</summary>
    public ICrewed CrewOf(ushort ship) =>
        IsGuest ? null : ship == 0 ? Me?.Ship : CrewOf(SessionNode.Instance?.NodeOf(ship));

    public ICrewed CrewOf(Node3D ship) =>
        IsGuest || ship == null ? null
        : ship is Xpace.Ship.ShipBody { RecordId.Length: > 0 } body && State.CargoShips.TryGetValue(body.RecordId, out CargoShipRecord record) ? record
        : PilotOf(ship)?.Ship ?? (ICrewed)(ship as Xpace.Ship.ShipBody)?.People;

    /// <summary>Who is aboard a ship as last told (on a guest, ask first: <see cref="Crews.AskAboard"/>), or null.</summary>
    public List<CrewMember> CrewSeen(ushort ship) => CrewOf(ship)?.Aboard ?? _crews.GetValueOrDefault(ship)?.Aboard;

    /// <summary>The universe's owner tells every machine who is aboard a ship: after any change to it.</summary>
    public void TellCrew(ushort ship)
    {
        if (CrewOf(ship) is not ICrewed crewed)
            return;
        _dirty = true;
        CrewChanged?.Invoke(ship);
        foreach (byte peer in _peers.Keys)
            _session?.SendDocument(peer, Crews.Topic, Crews.Write(ship, crewed));
    }

    /// <summary>The latest answer on <paramref name="topic"/> (null: none yet).</summary>
    public string Document(string topic) => _documents.GetValueOrDefault(topic);

    private void Arrived(string topic, string text)
    {
        if (topic == PilotTopic)
        {
            try
            {
                _mine = JsonSerializer.Deserialize<PilotRecord>(text);
            }
            catch (JsonException)
            {
                return;
            }
        }
        else
            _documents[topic] = text;
        if (topic == Crews.Topic && Crews.Read(text) is Crews.View view)
        {
            _crews[view.Ship] = view;
            CrewChanged?.Invoke(view.Ship);
        }
        if (topic == Works.Topic && _works.Read(text))
            Fitted?.Invoke("");
        if (topic == Escapes.Topic)
            Escapes.Answered(text);
        Changed?.Invoke(topic);
    }

    // ---------- time ----------

    public override void _PhysicsProcess(double delta)
    {
        PaceCollector();
        if (IsGuest)
        {
            _sinceIntroduced += delta;
            if (_mine == null && _sinceIntroduced >= IntroduceEverySeconds)
            {
                _sinceIntroduced = 0;
                _session.Introduce(LocalPilotId, LocalPilotName);
            }
            return;
        }
        _boarded.RemoveWhere(s => !IsInstanceValid(s) || !s.IsInsideTree());
        var playing = new HashSet<string>();
        if (_boarded.Count > 0)
            playing.Add(LocalPilotId);
        if (_session != null)
            foreach (byte peer in _session.Peers)
                if (_peers.TryGetValue(peer, out string id))
                    playing.Add(id);
        if (playing.Count > 0)
        {
            State.Clock += delta;
            foreach (string id in playing)
                State.Pilot(id).PlayedSeconds += delta;
            _dirty = true;
            _sinceWork += delta;
            if (Book != null && _working == null && _sinceWork >= WorkEverySeconds)
            {
                _sinceWork = 0;
                CargoShips.Muster(State, Book, Account);
                People.Muster(State, Population, Book, Account);
                Contracts.Work(State, Book, Account, id => State.Pilots.GetValueOrDefault(id)?.Ship);
                _working = CargoShips.Work(State, Book, Account).GetEnumerator();
            }
            if (_working != null && !Slice(_working))
                _working = null;
            _sinceVisits += delta;
            if (_sinceVisits >= 1)
            {
                _sinceVisits = 0;
                Visits(playing);
            }
        }
        Journals();
        WatchWorks(delta);
        _sinceFiredSent += delta;
        if (_firedBy.Count > 0 && _sinceFiredSent >= FiredSendSeconds)
        {
            _sinceFiredSent = 0;
            foreach (string id in _firedBy)
                Touch(State.Pilot(id));
            _firedBy.Clear();
        }
        _sinceChange += delta;
        _sinceSave += delta;
        if (_saving != null)
            SaveSlice();
        else if ((_touched && _sinceChange >= SaveAfterSeconds || _dirty && _sinceSave >= SaveEverySeconds) && Folder != null && _writing?.IsCompleted != false)
            StartSaving();
    }

    // Left to itself the collector waits for tens of megabytes and then stops the game for tens of milliseconds. Collected
    // little and often it takes a few, and nobody sees it
    private void PaceCollector()
    {
        long allocated = GC.GetTotalAllocatedBytes();
        if (allocated - _collectedAt < CollectEveryMegabytes * 1048576L)
            return;
        _collectedAt = allocated;
        GC.Collect(0, GCCollectionMode.Forced, blocking: true);
    }

    private long _collectedAt;

    // Does what it can of a piece of work in this step's share of time; false: it is finished
    private bool Slice<T>(IEnumerator<T> work, Action<T> each = null)
    {
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        do
        {
            if (!work.MoveNext())
                return false;
            each?.Invoke(work.Current);
        }
        while (System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds < SliceMilliseconds);
        return true;
    }

    private IEnumerator<bool> _working;
    private double _sinceVisits;

    // Pilots with a place to be: whether their ship is there
    private void Visits(HashSet<string> playing)
    {
        foreach (string id in playing)
        {
            if (ShipOf(id) is not Node3D ship || !IsInstanceValid(ship) || !ship.IsInsideTree() || Xpace.Space.SectorHost.Current?.SectorIdOf(ship) is not string sector)
                continue;
            FleetNet.Of(State, id).Sector = sector;     // where their ships' reports go to
            if (!Contracts.Taken(State, id).Any(c => c.Kind == ContractRecord.Visit) || Xpace.Space.FloatingOrigin.Of(ship) is not Xpace.Space.FloatingOrigin origin)
                continue;
            Xpace.Space.SectorPoint at = origin.Origin + origin.ToLocal(ship.GlobalPosition);
            Contracts.Reached(State, id, sector, new Vector3((float)at.X, (float)at.Y, (float)at.Z), State.Pilot(id), Account);
        }
    }

    // Pilots whose contracts changed: their journals again, and their records sent
    private void Journals()
    {
        if (Contracts.Touched.Count == 0 || IsGuest)
            return;
        foreach (string id in Contracts.Touched.ToList())
            if (State.Pilots.TryGetValue(id, out PilotRecord pilot))
            {
                pilot.Journal = Contracts.Journal(State, Book, pilot, Account);
                Touch(pilot);
            }
        Contracts.Touched.Clear();
    }
    private IEnumerator<(string File, string Text)> _saving;
    private List<(string File, string Text)> _saved;
    private System.Threading.Tasks.Task _writing;

    // The documents are made here a few at a time and written on another thread, so a save stops nothing. Saved over a
    // few steps, two records may be a moment apart; a save that must be exact is Save, on leaving
    private void StartSaving()
    {
        _dirty = _touched = false;
        _sinceSave = 0;
        _saved = new List<(string, string)>();
        _saving = UniverseStore.Documents(State, Folder).GetEnumerator();
    }

    private void SaveSlice()
    {
        if (Slice(_saving, _saved.Add))
            return;
        _saving = null;
        string folder = Folder;
        List<(string File, string Text)> documents = _saved;
        List<string> gone = null;
        try
        {
            UniverseStore.Prepare(folder);
            gone = UniverseStore.Gone(State, folder);
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
        {
            GD.PushError($"universe: couldn't save to {folder}: {e.Message}");
            return;
        }
        _writing = System.Threading.Tasks.Task.Run(() =>
        {
            try
            {
                UniverseStore.Forget(folder, gone);
                foreach ((string file, string text) in documents)
                    UniverseStore.Write(file, text);
            }
            catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
            {
                GD.PushError($"universe: couldn't save to {folder}: {e.Message}");
            }
        });
    }
}
