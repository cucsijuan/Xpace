using System.Collections.Generic;
using System.Linq;
using Godot;
using Xpace.Menu;
using Xpace.OnFoot;
using Xpace.Ship;
using Xpace.Space;
using World3 = Xpace.World;

namespace Xpace.Interiors;

/// <summary>
/// The inside of a ship big enough to walk in: a node of the ship, which makes the interior's scene
/// (<see cref="ShipSpec.Interior"/>) when the player on this machine goes in. The interior is a world of its own (a
/// SubViewport below the ship, so it goes with the ship to other sectors and ends with it) that stays at its origin
/// whatever the ship does: its frame is the ship's, walkers walk on still ground, and nothing shakes far from the
/// sector's origin.
///
/// It is drawn over the picture of the sector, with nothing where its windows are: there the sector shows through, seen
/// by <see cref="Eye"/>, a camera on the ship that sees out from where the player's eye is inside. While no window
/// (<see cref="SpaceWindow"/>) is in view the sector is not drawn at all.
///
/// Things of the interior find their ship as things of the ship do (<see cref="ShipBody.Of"/>): it is above them in the
/// tree. What marks the sector on a head-up display asks <see cref="SectorCamera"/> for the camera to mark it by.
/// </summary>
public partial class ShipInterior : Node3D
{
    /// <summary>What to make in place of the hull's interior (tests).</summary>
    [Export] public PackedScene Scene;
    /// <summary>How long the sector goes on being drawn after the last window left the view.</summary>
    [Export] public double LingerSeconds = 0.5;
    /// <summary>The ship's outside, which the player inside doesn't see.</summary>
    [Export] public Node3D[] Outside = System.Array.Empty<Node3D>();

    /// <summary>The interior this machine's player is in, or null.</summary>
    public static ShipInterior Shown { get; private set; }

    public ShipBody Ship { get; private set; }

    /// <summary>The interior's scene, or null while nobody on this machine has been in.</summary>
    public Node3D Root { get; private set; }

    /// <summary>The world it is in.</summary>
    public SubViewport World { get; private set; }

    /// <summary>The camera that sees the sector from in here.</summary>
    public Camera3D Eye { get; private set; }

    /// <summary>A window is in view (or was a moment ago): the sector is being drawn.</summary>
    public bool WindowInView { get; private set; } = true;

    public IReadOnlyList<Compartment> Compartments => _compartments;

    /// <summary>The ship has an inside.</summary>
    public bool Exists => Scene != null || Path != "";

    private string Path => Ship?.Spec?.Interior ?? "";

    /// <summary>The seats of its controls.</summary>
    public IReadOnlyList<ShipSeat> Seats => _seats;

    private readonly List<Compartment> _compartments = new();
    private readonly List<ShipSeat> _seats = new();
    private SubViewportContainer _frame;
    private ColorRect _dark;
    private CanvasLayer _layer;
    private Viewport _sector;
    private double _unseen;
    private int _look;

    public override void _Ready()
    {
        Ship = ShipBody.Of(this);
        ProcessPriority = 1000;                 // after whoever moves the eye
    }

    public override void _EnterTree()
    {
        if (Shown == this)
            CallDeferred(MethodName.Resettle);          // the ship went to another sector: that one's view now
    }

    public override void _ExitTree()
    {
        LetSectorDraw();
        if (Shown == this && !Sectors.Moving)
            Shown = null;
    }

    /// <summary>The interior a node is in, or null.</summary>
    public static ShipInterior Of(Node node)
    {
        for (Node n = node?.GetParent(); n != null; n = n.GetParent())
            if (n is ShipInterior interior)
                return interior;
        return null;
    }

    /// <summary>The camera that sees the sector for a node drawn over it: an interior's own eye, else the node's view's.</summary>
    public static Camera3D SectorCamera(Node node) => Of(node)?.Eye ?? node.GetViewport()?.GetCamera3D();

    /// <summary>The room a point of the interior is in, or null.</summary>
    public Compartment At(Vector3 point) => _compartments.FirstOrDefault(c => c.Holds(point));

    public Compartment Room(string id) => _compartments.FirstOrDefault(c => c.Id == id);

    /// <summary>Starts reading the interior on another thread, so that going in doesn't stop the game.</summary>
    public void Prepare()
    {
        if (Root == null && Scene == null && Path != "" && !_reading)
            _reading = ResourceLoader.LoadThreadedRequest(Path) == Error.Ok;
    }

    private bool _reading;

    /// <summary>Makes the interior, if it isn't made.</summary>
    public bool Load()
    {
        if (Root != null)
            return true;
        PackedScene scene = Scene ?? (Path == "" ? null : _reading ? (PackedScene)ResourceLoader.LoadThreadedGet(Path) : GD.Load<PackedScene>(Path));
        _reading = false;
        if (scene == null)
            return false;
        Root = scene.Instantiate<Node3D>();
        World = new SubViewport { Name = "World", OwnWorld3D = true, TransparentBg = true };
        World.AddChild(Root);
        // Premultiplied: what is half clear has its colour by its share already
        _frame = new SubViewportContainer
        {
            Name = "Frame", Stretch = true, Visible = false,
            Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.PremultAlpha },
        };
        _frame.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _frame.AddChild(World);
        _dark = new ColorRect { Name = "Dark", Color = Colors.Black, Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        _dark.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _layer = new CanvasLayer { Name = "Layer", Layer = -1, Visible = false };
        _layer.AddChild(_dark);
        _layer.AddChild(_frame);
        AddChild(_layer);
        foreach (Compartment c in Root.FindChildren("*", "", true, false).OfType<Compartment>())
            _compartments.Add(c);
        _seats.AddRange(Root.FindChildren("*", "", true, false).OfType<ShipSeat>());
        GameSettings.Current?.ApplyTo(World);
        if (GameSettings.Current is GameSettings s)
        {
            s.Changed += Apply;
            _settings = s;
        }
        Eye = new Camera3D { Name = "Eye", Near = 0.05f, Far = 120000f };
        AddChild(Eye);
        Eye.AddChild(new Cockpit.CruiseVeil { Name = "CruiseVeil" });
        Rest();
        return true;
    }

    private GameSettings _settings;

    private void Apply()
    {
        GameSettings.Current.ApplyTo(World);
        if (Shown == this)
            Resettle();                     // the sector's picture may have other effects now
    }

    public override void _Notification(int what)
    {
        if (what == NotificationPredelete && _settings != null && IsInstanceValid(_settings))
            _settings.Changed -= Apply;
    }

    /// <summary>The player on this machine is inside: the interior is what they see and hear, with the sector out of its windows.</summary>
    public void Enter()
    {
        if (!Load() || Shown == this)
            return;
        Shown?.Leave();
        Shown = this;
        foreach (Node3D n in Outside)
            if (n != null)
                n.Visible = false;
        Root.ProcessMode = ProcessModeEnum.Inherit;
        _layer.Visible = _frame.Visible = true;
        World.AudioListenerEnable3D = true;
        World.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;   // after showing it: that sets the mode itself
        Resettle();
    }

    /// <summary>The player on this machine is no longer inside.</summary>
    public void Leave()
    {
        if (Shown != this)
            return;
        Shown = null;
        LetSectorDraw();
        foreach (Node3D n in Outside)
            if (n != null)
                n.Visible = true;
        Eye.Current = false;
        Rest();
    }

    // Nobody here on this machine: nothing in it runs or is drawn (what is inside on record is the crew's business)
    private void Rest()
    {
        _layer.Visible = _frame.Visible = false;
        World.AudioListenerEnable3D = false;
        World.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;
        Root.ProcessMode = ProcessModeEnum.Disabled;
    }

    private void Resettle()
    {
        if (Shown != this || !IsInsideTree())
            return;
        LetSectorDraw();
        _sector = GetViewport();
        _unseen = 0;
        WindowInView = true;
        Follow();
        Eye.Environment = Plainer(_sector.FindWorld3D()?.Environment);
        Eye.MakeCurrent();
    }

    // The sector's own, without what is worked out for every pixel of the screen and can't be told through a window:
    // the shading of corners and the light between near surfaces
    private static Godot.Environment Plainer(Godot.Environment sector)
    {
        if (sector == null)
            return null;
        var plain = (Godot.Environment)sector.Duplicate();
        plain.SsaoEnabled = plain.SsilEnabled = false;
        return plain;
    }

    private void LetSectorDraw()
    {
        if (_sector != null && IsInstanceValid(_sector))
            _sector.Disable3D = false;
        _sector = null;
        if (_dark != null)
            _dark.Visible = false;
    }

    // The eye outside where the eye inside is: the interior's frame is the ship's, and so is this node's
    private void Follow()
    {
        if (World.GetCamera3D() is not Camera3D inside)
            return;
        Eye.Transform = GlobalTransform.AffineInverse() * Ship.GlobalTransform * inside.GlobalTransform;
        Eye.Fov = inside.Fov;
        Eye.HOffset = inside.HOffset;
        Eye.VOffset = inside.VOffset;
    }

    public override void _Process(double delta)
    {
        if (Shown != this || _sector == null)
            return;
        Follow();
        // Two looks each quarter of a second would miss a quick turn: every frame while blind, now and then while seeing
        if (!WindowInView || ++_look % 8 == 0)
        {
            bool seen = SeesOut();
            _unseen = seen ? 0 : _unseen + delta * (WindowInView ? 8 : 1);
            WindowInView = _unseen < LingerSeconds;
        }
        if (_sector.Disable3D == WindowInView)
        {
            _sector.Disable3D = !WindowInView;
            _dark.Visible = !WindowInView;
        }
    }

    private bool SeesOut()
    {
        if (World.GetCamera3D() is not Camera3D eye)
            return true;
        PhysicsDirectSpaceState3D space = World.FindWorld3D().DirectSpaceState;
        foreach (Node n in GetTree().GetNodesInGroup(SpaceWindow.Group))
            if (n is SpaceWindow window && World.IsAncestorOf(window) && window.Seen(eye, space))
                return true;
        return false;
    }

    // ---------- the ship lost ----------

    private bool _lost;

    public override void _PhysicsProcess(double delta)
    {
        Redden(Ship?.Down == true);
        bool lost = Ship?.BrokenUp == true;
        if (lost == _lost)
            return;
        _lost = lost;
        if (lost)
            Perish();
    }

    /// <summary>What whoever is aboard has to know while the ship breaks up ("" otherwise).</summary>
    public string Alarm => AlarmOf(Ship);

    public static string AlarmOf(ShipBody ship) => !World3.Escapes.Open(ship) ? ""
        : $"ABANDON SHIP: it breaks up in {Mathf.CeilToInt(ship.BreakUpSeconds - ship.DownFor)} s{(ship.Spec.Pods.Length > 0 ? $". Escape pods: {string.Join(", ", ship.Spec.Pods.Select(p => ship.Find<ShipInterior>()?.Room(p.Room)?.Title ?? p.Room).Distinct())}" : "")}";

    private readonly List<(Light3D Light, Color Was)> _lamps = new();
    private bool _red;

    // The lamps go red while the hull holds
    private void Redden(bool red)
    {
        if (Root == null || red == _red)
            return;
        _red = red;
        if (_lamps.Count == 0)
            foreach (Light3D lamp in Root.FindChildren("*", "", true, false).OfType<Light3D>())
                _lamps.Add((lamp, lamp.LightColor));
        foreach ((Light3D lamp, Color was) in _lamps)
            if (IsInstanceValid(lamp))
                lamp.LightColor = red ? new Color(1, 0.12f, 0.06f) : was;
    }

    // The ship blown up: the ships in its hangar go with it, and whoever was aboard. Each machine works out its own
    // ships and its own player, who goes on in the seat of their own ship (what the insurer gives them, if it was lost)
    private void Perish()
    {
        foreach (ShipBody ship in Ship.Carried.OfType<ShipBody>().Where(s => !Net.NetBody.IsPuppet(s)).ToArray())
            ship.Find<ShipHull>()?.Destroy();
        PutOff();
    }

    /// <summary>
    /// The ship goes from this machine as if it had never been (its owner left the session): whoever of this machine's
    /// is aboard goes on without it, their ships in space where they were and the player in the seat of their own.
    /// </summary>
    public void Abandon()
    {
        foreach (ShipBody ship in Ship.Carried.OfType<ShipBody>().Where(s => !Net.NetBody.IsPuppet(s)).ToArray())
            ship.Holder = null;
        PutOff();
    }

    /// <summary>This machine's player, if they are in the ship, is out of it and in the seat of their own.</summary>
    public void PutOff()
    {
        Walker walker = Walker.Local;
        bool inside = Shown == this;
        if (!inside && (walker == null || ShipBody.Of(walker) != Ship))
            return;
        if (inside)
        {
            foreach (ShipSeat seat in Root.FindChildren("*", "", true, false).OfType<ShipSeat>().Where(s => s.Taken))
                seat.GetUp();
            walker = Walker.Local;
            Leave();
        }
        walker?.QueueFree();                // (their ship's seat takes them back when they are gone)
        SectorHost.Current?.CallDeferred(SectorHost.MethodName.Rejoin);
    }

    // ---------- people ----------

    /// <summary>Someone on foot here comes in, at a place of the interior (its frame), from wherever they were.</summary>
    public void Admit(Walker walker, Transform3D at)
    {
        if (!Load())
            return;
        Enter();
        walker.MoveTo(Root, at);
    }
}
