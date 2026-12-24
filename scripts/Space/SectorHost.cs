using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Xpace.Menu;
using Xpace.Ship;

namespace Xpace.Space;

/// <summary>
/// The game's shell: it loads sectors, each into a world of its own (a
/// SubViewport with its own World3D, shown through a container filling the
/// window), puts the player's ship into the sector it starts in, and moves
/// it whole from one sector to another (<see cref="Jump"/>). Only the sector
/// the player is in is drawn and heard.
///
/// A session's host also runs the sectors its guests are in
/// (<see cref="Hold"/>): loaded the same way, nothing drawn or heard and what
/// they show left out (<see cref="SectorVisuals"/>), let go when nobody is
/// left in them (<see cref="Release"/>, and <see cref="Keep"/> when the player
/// leaves one). A sector's number in the map is its place in a session.
/// </summary>
public partial class SectorHost : Node
{
    [Export] public SectorMap Map;
    /// <summary>The player's ship.</summary>
    [Export] public PackedScene ShipScene;
    /// <summary>The Id of the sector to start in (empty: the map's start).</summary>
    [Export] public string StartSector = "";

    public static SectorHost Current { get; private set; }

    /// <summary>The player's ship.</summary>
    public ShipBody Ship { get; private set; }
    /// <summary>
    /// The ship the player is in now: the big ship they walk or fly (its interior, its hangar), else their own. The
    /// sector's origin follows it, and it is what a gate takes them through with.
    /// </summary>
    public ShipBody Vessel
    {
        get
        {
            ShipBody big = Interiors.ShipInterior.Shown?.Ship ?? (OnFoot.Walker.Local is { } walker && IsInstanceValid(walker) ? ShipBody.Of(walker) : null);
            return big != null && IsInstanceValid(big) ? big : Ship;
        }
    }

    /// <summary>The sector the player is in.</summary>
    public Sector Here => _here?.Info;
    /// <summary>The root of the sector the player is in.</summary>
    public FloatingOrigin Sector => _here?.Origin;
    /// <summary>The world of the sector the player is in.</summary>
    public SubViewport View => _here?.Port;

    private sealed class Running
    {
        public Sector Info;
        public SubViewportContainer Frame;
        public SubViewport Port;
        public FloatingOrigin Origin;
        public SectorVisuals Visuals;
    }

    /// <summary>A sector was loaded (its root), before anything in it has run a step.</summary>
    public event System.Action<FloatingOrigin> Loaded;

    /// <summary>The player's ship went from one sector to another.</summary>
    public event System.Action<Sector, Sector> Jumped;

    /// <summary>Whether the sector the player leaves stays loaded (a session's host, with others there); null: never.</summary>
    public System.Func<string, bool> Keep;

    private readonly Dictionary<string, Running> _loaded = new();
    private Running _here;

    public override void _EnterTree()
    {
        Current = this;
        Combat.Damaged += Fought;
        if (Xpace.World.Universe.Current is Xpace.World.Universe universe)
            universe.Fitted += Built;
    }

    /// <summary>How long after the last hit a sector the player left goes on running, seconds.</summary>
    [Export] public double FightQuietSeconds = 30;

    // When each loaded sector last saw a hit, in game time. A fight goes on after the player leaves, with real
    // ships and nothing drawn, and what comes of it reaches the records as it does anywhere else
    private readonly Dictionary<string, double> _fought = new();
    private readonly HashSet<string> _lingering = new();
    private double _clock;

    private void Fought(Node3D who, Node3D by) => Fought(who);

    private void Fought(Node who)
    {
        foreach (Running l in _loaded.Values)
            if (who != null && GodotObject.IsInstanceValid(who) && l.Origin.IsAncestorOf(who))
                _fought[l.Info.Id] = _clock;
    }

    /// <summary>Someone was hit in that sector lately.</summary>
    public bool Fighting(string sectorId) => _fought.TryGetValue(sectorId, out double at) && _clock - at < FightQuietSeconds;

    public override void _PhysicsProcess(double delta)
    {
        _clock += delta;
        if (_here != null && Vessel is ShipBody vessel && _here.Origin.Ship != vessel && _here.Origin.Ship is ShipBody && _here.Origin.IsAncestorOf(vessel))
            _here.Origin.Ship = vessel;
        foreach (string id in _lingering.ToList())
            if (!Fighting(id))
            {
                _lingering.Remove(id);
                if (_loaded.TryGetValue(id, out Running l) && l != _here && l != _behind && Keep?.Invoke(id) != true)
                    Unload(l);
            }
    }

    // A sector nobody needs now goes, unless a fight there has not ended
    private void LetGo(Running l)
    {
        if (Fighting(l.Info.Id))
            _lingering.Add(l.Info.Id);
        else
            Unload(l);
    }

    public override void _ExitTree()
    {
        if (Current == this)
            Current = null;
        Combat.Damaged -= Fought;
        if (Xpace.World.Universe.Current is Xpace.World.Universe universe)
            universe.Fitted -= Built;
        if (GameSettings.Current is GameSettings s)
            s.Changed -= ApplySettings;
    }

    public override void _Ready()
    {
        Sector start = PilotPlace.SavedSector(Map) ?? (StartSector != "" ? Map?.Find(StartSector) : null) ?? Map?.First;
        if (start == null || ShipScene == null)
        {
            GD.PushError("SectorHost: no sector to start in, or no ship");
            return;
        }
        Ship = ShipScene.Instantiate<ShipBody>();
        Ship.Name = "Ship";
        _here = Load(start, Ship);
        Xpace.World.Universe.Current?.Run(Map);
        Show(_here);
        if (GameSettings.Current is GameSettings s)
            s.Changed += ApplySettings;
    }

    /// <summary>
    /// Takes a ship to another sector, at a place in it (that sector's scene frame), with the ships in its hangar and
    /// whoever is in it: the one the player is in (<see cref="Vessel"/>) if none is given. If the player goes with it,
    /// that sector is the one shown from now on, and the one left behind is let go, unless the player's own ship stays
    /// in it.
    /// </summary>
    public void Jump(string sectorId, Transform3D at, ShipBody ship = null)
    {
        ship ??= Vessel;
        Sector info = Map?.Find(sectorId);
        if (info == null || ship == null)
        {
            GD.PushError($"SectorHost: no sector '{sectorId}'");
            return;
        }
        ShipBody vessel = Vessel;
        bool aboard = ship == vessel || vessel?.Carrier == ship;
        Running from = _loaded.Values.FirstOrDefault(l => l.Origin.IsAncestorOf(ship)) ?? _here;
        if (!_loaded.TryGetValue(sectorId, out Running to))
            to = Load(info, null);
        if (to == from)
            return;
        // Whose sector it was, before what is aboard is anywhere else
        Transform3D was = ship.GlobalTransform.AffineInverse();
        var carried = ship.Carried.Select(c => (Ship: c, At: was * c.GlobalTransform)).ToList();
        if (from.Origin.Ship == ship || carried.Any(c => c.Ship == from.Origin.Ship))
            from.Origin.Ship = null;
        Sectors.Move(ship, to.Origin, at);
        foreach (var c in carried)
            Sectors.Move(c.Ship, to.Origin, at * c.At);
        if (aboard)
        {
            to.Origin.Ship = vessel;
            _here = to;
        }
        Show(_here);
        if (aboard)
            Jumped?.Invoke(from.Info, to.Info);
        foreach (Running l in new[] { from, _behind })
            if (l != null && l != _here && _loaded.ContainsValue(l) && !l.Origin.IsAncestorOf(Ship) && Keep?.Invoke(l.Info.Id) != true)
                LetGo(l);
        _behind = _loaded.Values.FirstOrDefault(l => l != _here && l.Origin.IsAncestorOf(Ship));
    }

    // Where the player's own ship waits while they are in another sector with somebody else's
    private Running _behind;

    /// <summary>The player is in their own ship again (the big one they were aboard is lost): the sector it waits in is the one shown.</summary>
    public void Rejoin()
    {
        if (_here == null || Ship == null || _here.Origin.IsAncestorOf(Ship) || _loaded.Values.FirstOrDefault(l => l.Origin.IsAncestorOf(Ship)) is not Running there)
            return;
        Running from = _here;
        there.Origin.Ship = Ship;
        _here = there;
        _behind = null;
        Show(_here);
        Jumped?.Invoke(from.Info, there.Info);
        if (Keep?.Invoke(from.Info.Id) != true)
            LetGo(from);
    }

    /// <summary>The player's own ship, waiting in another sector, is brought to the one they are in, at a place of its scene.</summary>
    public void Bring(Transform3D at)
    {
        if (_here == null || Ship == null || _here.Origin.IsAncestorOf(Ship) || _loaded.Values.FirstOrDefault(l => l.Origin.IsAncestorOf(Ship)) is not Running from)
            return;
        Sectors.Move(Ship, _here.Origin, at);
        _here.Origin.Ship = Ship;
        _behind = null;
        Jumped?.Invoke(from.Info, _here.Info);
        if (Keep?.Invoke(from.Info.Id) != true)
            LetGo(from);
    }

    /// <summary>A sector's number in the map (its place in a session).</summary>
    public byte PlaceOf(string sectorId)
    {
        for (int i = 0; Map != null && i < Map.Sectors.Count; i++)
            if (Map.Sectors[i]?.Id == sectorId)
                return (byte)i;
        return 0;
    }

    /// <summary>The Id of the loaded sector a node is in (null if it is in none).</summary>
    public string SectorIdOf(Node node)
    {
        foreach (Running l in _loaded.Values)
            if (node != null && (node == l.Origin || l.Origin.IsAncestorOf(node)))
                return l.Info.Id;
        return null;
    }

    /// <summary>The number in the map of the sector a node is in (0 if it is in none).</summary>
    public byte PlaceOf(Node node)
    {
        foreach (Running l in _loaded.Values)
            if (node != null && (node == l.Origin || l.Origin.IsAncestorOf(node)))
                return PlaceOf(l.Info.Id);
        return 0;
    }

    /// <summary>The root of the sector of that number, if it is loaded.</summary>
    public FloatingOrigin RootAt(byte place) => place < (Map?.Sectors.Count ?? 0) ? Root(Map.Sectors[place].Id) : null;

    /// <summary>The numbers of the sectors loaded.</summary>
    public IEnumerable<byte> LoadedPlaces
    {
        get
        {
            foreach (string id in _loaded.Keys)
                yield return PlaceOf(id);
        }
    }

    /// <summary>Runs the sector of that number too (without the player: nothing drawn); its root.</summary>
    public FloatingOrigin Hold(byte place)
    {
        if (RootAt(place) is FloatingOrigin root)
            return root;
        if (Map == null || place >= Map.Sectors.Count || Map.Sectors[place] == null)
            return null;
        Running l = Load(Map.Sectors[place], null);
        Show(_here);
        return l.Origin;
    }

    /// <summary>Lets go of the sector of that number, unless the player is in it.</summary>
    public void Release(byte place)
    {
        if (place < (Map?.Sectors.Count ?? 0) && _loaded.TryGetValue(Map.Sectors[place].Id, out Running l) && l != _here && l != _behind)
            LetGo(l);
    }

    /// <summary>What the sector of that Id shows is left out (it is loaded and the player is elsewhere).</summary>
    public SectorVisuals VisualsOf(string sectorId) => _loaded.TryGetValue(sectorId, out Running l) ? l.Visuals : null;

    /// <summary>A node's sector is the one on the screen (with no sectors at all, it is).</summary>
    public static bool Seen(Node node)
    {
        if (Current == null || Current._here == null || node == null)
            return true;
        return node == Current._here.Origin || Current._here.Origin.IsAncestorOf(node);
    }

    /// <summary>The root of the sector of that Id if it is loaded, or null.</summary>
    public FloatingOrigin Root(string sectorId) => _loaded.TryGetValue(sectorId, out Running l) ? l.Origin : null;

    // A sector in a world of its own; the ship, if one comes with it, is in it before it starts
    // The sectors being read on another thread, and made there, for Prepare
    private readonly Dictionary<string, Task<FloatingOrigin>> _making = new();
    private readonly HashSet<string> _reading = new();

    /// <summary>
    /// Whether the sector of that number is running; if not, it is got ready with the game going on: its scene read and
    /// made on other threads, so the game doesn't stop for it. Ask again until it is.
    /// </summary>
    public bool Prepare(byte place)
    {
        if (RootAt(place) != null)
            return true;
        if (Map == null || place >= Map.Sectors.Count || Map.Sectors[place] is not Sector info)
            return false;
        if (_making.Remove(info.Id, out Task<FloatingOrigin> making))
        {
            if (!making.IsCompleted)
                _making[info.Id] = making;
            else
            {
                Load(info, null, making.Result);
                Show(_here);
                return true;
            }
        }
        else if (_reading.Add(info.Id))
            ResourceLoader.LoadThreadedRequest(info.Scene);
        else if (ResourceLoader.LoadThreadedGetStatus(info.Scene) == ResourceLoader.ThreadLoadStatus.Loaded)
        {
            _reading.Remove(info.Id);
            var scene = (PackedScene)ResourceLoader.LoadThreadedGet(info.Scene);
            _making[info.Id] = Task.Run(() => scene.Instantiate<FloatingOrigin>());
        }
        return false;
    }

    private Running Load(Sector info, ShipBody ship, FloatingOrigin made = null)
    {
        var origin = made ?? Xpace.World.ResourceCache.Load<PackedScene>(info.Scene).Instantiate<FloatingOrigin>();
        origin.Name = info.Id;
        if (ship != null)
        {
            Node3D start = origin.GetNodeOrNull<Node3D>("PlayerStart");
            ship.Transform = start?.Transform ?? Transform3D.Identity;
            origin.AddChild(ship);
            origin.MoveChild(ship, start?.GetIndex() + 1 ?? 0);    // ready before the sector's session starts with it
            origin.Ship = ship;
        }
        AddBases(origin, info.Id);
        var port = new SubViewport { Name = "World", OwnWorld3D = true };
        port.AddChild(origin);
        var frame = new SubViewportContainer { Name = info.Id, Stretch = true, Visible = false };
        frame.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        frame.AddChild(port);
        var loaded = new Running { Info = info, Frame = frame, Port = port, Origin = origin, Visuals = new SectorVisuals(origin) };
        _loaded[info.Id] = loaded;
        AddChild(frame);
        MoveChild(frame, 0);                        // under the menus
        GameSettings.Current?.ApplyTo(port);
        Loaded?.Invoke(origin);
        return loaded;
    }

    // The bases built there in play, which no scene has
    private static bool AddBases(FloatingOrigin origin, string sector)
    {
        bool any = false;
        if (Xpace.World.Universe.Current is not Xpace.World.Universe universe)
            return false;
        foreach (Xpace.World.BaseRecord record in universe.BasesBuilt.Where(b => b.Sector == sector).ToList())
            if (origin.GetNodeOrNull(record.Id) == null && Xpace.World.Bases.Make(record) is Node3D station)
            {
                station.Position = origin.Origin.To(new SectorPoint(record.X, record.Y, record.Z));
                origin.AddChild(station);
                any = true;
            }
        return any;
    }

    // Something was built: a base may stand where there was none
    private void Built(string station)
    {
        foreach (Running l in _loaded.Values)
            if (AddBases(l.Origin, l.Info.Id) && l == _here)
                Show(l);                                // its floors, to walk on
    }

    private void Unload(Running l)
    {
        _loaded.Remove(l.Info.Id);
        _fought.Remove(l.Info.Id);
        l.Visuals.Forget();
        l.Frame.QueueFree();
    }

    // Only the player's sector is drawn, heard and given the keys and mouse
    private void Show(Running here)
    {
        foreach (Running l in _loaded.Values)
        {
            bool shown = l == here;
            l.Frame.Visible = shown;
            l.Port.RenderTargetUpdateMode = shown ? SubViewport.UpdateMode.Always : SubViewport.UpdateMode.Disabled;
            l.Port.AudioListenerEnable3D = shown;
            if (shown)
            {
                l.Visuals.Show();
                foreach (Node surface in GetTree().GetNodesInGroup(Xpace.OnFoot.WalkSurface.Group))
                    if (l.Origin.IsAncestorOf(surface))
                        ((Xpace.OnFoot.WalkSurface)surface).Build();
            }
            else
                l.Visuals.Hide();
        }
    }

    private void ApplySettings()
    {
        foreach (Running l in _loaded.Values)
            GameSettings.Current.ApplyTo(l.Port);
    }
}
