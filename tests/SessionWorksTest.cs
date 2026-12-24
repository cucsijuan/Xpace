using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Godot;
using Xpace.Net;
using Xpace.Ship;
using Xpace.Space;
using Xpace.World;

namespace Xpace.Tests;

/// <summary>
/// Building in a session, from both sides, a scene each so they can run at once.
/// tests/session_works_test.tscn: the game is the host. A guest in plain code, its pilot the owner of Quartz and docked
/// there, orders a module at the terminal; the guest is told of the yard, of the module when it is done, and of a bigger
/// base with where it stands.
/// tests/session_works_guest_test.tscn: the game is the guest of a host in plain code: told of a yard, a module and a
/// base, it shows them.
/// Run: Godot --headless --fixed-fps 60 --path . res://tests/session_works_test.tscn
/// Exits with 0 if every check passed.
/// </summary>
public partial class SessionWorksTest : Node
{
    private const float Dt = 1f / 60;
    private const byte GuestPeer = 1;
    private static readonly ushort GuestShipId = NetIds.PlayerShip(GuestPeer);
    private static readonly Hitbox Box = new(Vector3.Zero, new Vector3(5, 3, 10));
    [Export] public bool Guest;

    private int _failures;

    private sealed class CodeShip : INetEntity
    {
        public ushort NetId { get; init; }
        public bool IsLocal { get; init; }
        public RemoteTrack Track { get; init; }
        public Hitbox[] Hitboxes => new[] { Box };
        public SectorPoint Position;
        public Quaternion Orientation = Quaternion.Identity;
        public Vector3 Velocity;

        public ShipSnapshot Snapshot(uint tick) => new()
        {
            Tick = tick, Position = Position, Orientation = Orientation, Velocity = Velocity,
        };

        public void TakeHit(HitEvent hit) { }
    }

    private SimulatedNetwork _net;
    private Session _code;
    private CodeShip _ship;

    public override async void _Ready()
    {
        if (Guest)
            await AsGuest();
        else
            await AsHost();
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private async Task AsHost()
    {
        Universe universe = Universe.Current;
        universe.Forget();
        var main = GD.Load<PackedScene>("res://scenes/main.tscn").Instantiate<SectorHost>();
        AddChild(main);
        var node = main.GetNode<SessionNode>("SessionNode");
        await Frames(2);
        _net = new SimulatedNetwork { Latency = 0.05, Jitter = 0.01, Loss = 0.02 };
        node.Start(Session.HostPeer, _net.Join(Session.HostPeer));
        _code = new Session(GuestPeer, _net.Join(GuestPeer)) { TickSeconds = Dt };
        _ship = new CodeShip { NetId = GuestShipId, IsLocal = true };
        var documents = new Dictionary<string, string>();
        _code.DocumentArrived += (topic, text) => documents[topic] = text;
        var quartz = main.Sector.GetNode<Node3D>("Quartz");
        HangarDock dock = quartz.FindChildren("*", "", true, false).OfType<HangarDock>().First();
        LandingPad pad = dock.Pads[0];
        _ship.Position = node.Sector(pad.ToGlobal(new Vector3(0, 60, 0)), 0);
        _code.Move(0);
        _code.Add(_ship);
        _code.SetRadio(GuestShipId, "ACE", true);
        _code.Introduce("ace-pilot", "Ace");
        await Run(90);
        RemoteShip puppet = main.Sector.GetNodeOrNull<RemoteShip>($"Player{GuestPeer}");
        Check("the guest is told what every station is made of", documents.TryGetValue(Works.Topic, out string works) && works.Contains("Stations"));

        universe.Transfer("QUARTZ", PilotRecord.OwnerPrefix + "ace-pilot");
        PilotRecord ace = universe.State.Pilot("ace-pilot");
        ace.Credits = 5_000_000;
        BaseView View() => documents.TryGetValue(BaseDesk.Topic, out string text) ? JsonSerializer.Deserialize<BaseView>(text) : null;
        async Task<BaseView> Ask(string what, string id = "")
        {
            documents.Remove(BaseDesk.Topic);
            _code.Ask(BaseDesk.Topic, JsonSerializer.Serialize(new BaseRequest { Station = "QUARTZ", Do = what, What = id }));
            await Run(120, () => documents.ContainsKey(BaseDesk.Topic));
            return View();
        }
        BaseView view = await Ask(BaseRequest.Build, "machine_shop");
        Check($"from away, its owner sees it and can't build ({view?.Message})", view is { Mine: true, Present: false, Site: null } && view.Modules.Count == 2);

        // Docked: its ship at rest on a pad, as its own machine has it
        Transform3D rest = pad.GlobalTransform * pad.Rest(puppet);
        _ship.Position = node.Sector(rest.Origin, 0);
        _ship.Orientation = rest.Basis.Orthonormalized().GetRotationQuaternion();
        Check("the guest docks at its station", await Run(600, () => main.Sector.GetNode<StationRadio>("Quartz/Radio").DockedHere(puppet)));
        view = await Ask(BaseRequest.Build, "machine_shop");
        Check($"at it, the guest orders a machine shop through the host ({view?.Message})", view?.Site?.Name == "Machine shop" && Construction.At(universe.State, "QUARTZ")?.Module == "machine_shop");
        SiteRecord site = Construction.At(universe.State, "QUARTZ");
        Check("a construction ship is hired", site != null && await Run(2400, () => site.Ship != ""));
        if (site == null)
            return;
        CargoShipRecord builder = universe.State.CargoShips[site.Ship];
        await Run(240);
        builder.Arrives = universe.State.Clock;
        foreach ((string good, double tonnes) in site.Materials())
            site.Laid[good] = tonnes / 2;
        WorksDocument Told() => JsonSerializer.Deserialize<WorksDocument>(documents[Works.Topic]);
        Check("the guest is told of the yard", await Run(1200, () => Told().Stations["QUARTZ"] is { Yard: true, Share: > 0.3 }));
        foreach ((string good, double tonnes) in site.Materials())
            site.Laid[good] = tonnes;
        await Run(1800, () => site.Ready > 0);
        site.Ready = universe.State.Clock;
        Check("and of the module when it is done", await Run(1200, () => Told().Stations["QUARTZ"].Modules.Contains("machine_shop")));
        main.QueueFree();
        await Frames(5);
    }

    private sealed class WorksDocument
    {
        public Dictionary<string, WorksView> Stations { get; set; } = new();
        public List<BaseRecord> Bases { get; set; } = new();
    }

    private async Task AsGuest()
    {
        Universe universe = Universe.Current;
        universe.Forget();
        var main = GD.Load<PackedScene>("res://scenes/main.tscn").Instantiate<SectorHost>();
        AddChild(main);
        var node = main.GetNode<SessionNode>("SessionNode");
        await Frames(2);
        _net = new SimulatedNetwork { Latency = 0.05, Jitter = 0.01, Loss = 0.02 };
        _code = new Session(Session.HostPeer, _net.Join(Session.HostPeer)) { TickSeconds = Dt };
        node.Start(GuestPeer, _net.Join(GuestPeer));
        await Run(120);
        var modules = main.Sector.GetNode<StationModules>("Quartz/Modules");
        var told = new WorksDocument();
        void Tell() => _code.SendDocument(GuestPeer, Works.Topic, JsonSerializer.Serialize(told));

        told.Stations["QUARTZ"] = new WorksView { Modules = new List<string> { "solar_array", "chip_fab" }, Module = "machine_shop", Yard = true, Share = 0.5 };
        Tell();
        Check("told of a yard, the guest shows it, half full", await Run(300, () => modules.Yard is { Loads: 6 }) && modules.Shown == 2);
        told.Stations["QUARTZ"] = new WorksView { Modules = new List<string> { "solar_array", "chip_fab", "machine_shop" } };
        Tell();
        Check("the module done, it stands there and the yard is gone", await Run(300, () => modules.Shown == 3 && modules.Yard == null));
        told.Stations["QUARTZ"] = new WorksView { Modules = new List<string>() };
        told.Stations["BASE1"] = new WorksView { Modules = new List<string> { "solar_array", "chip_fab", "machine_shop" } };
        told.Bases.Add(new BaseRecord
        {
            Id = "BASE1", Number = 1, Plan = "keel_base", Sector = "sector_01", X = 26000, Y = 2000, Z = 61500, Replaces = "QUARTZ", Title = "Quartz II", Callsign = "BASE-1",
            Paint = "res://assets/materials/synty_station_works.tres",
        });
        Tell();
        Check("a base built stands in the guest's sector", await Run(300, () => main.Sector.GetNodeOrNull("BASE1") != null));
        if (main.Sector.GetNodeOrNull<Node3D>("BASE1") is Node3D made)
        {
            await Run(10);
            SectorPoint at = main.Sector.Origin + made.Position;
            Check($"where the host has it ({at.X:0}, {at.Y:0}, {at.Z:0}), with its modules and colours", Math.Abs(at.X - 26000) < 1 && Math.Abs(at.Z - 61500) < 1 && made.GetNode<StationModules>("Modules").Shown == 3
                  && modules.Shown == 0 && PaintTheme.HullPaint(made) == told.Bases[0].Paint);
        }
        main.QueueFree();
        await Frames(5);
    }

    // Both machines run so many ticks (until done, if given); the code ship flies on
    private async Task<bool> Run(int ticks, Func<bool> done = null)
    {
        for (int i = 0; i < ticks; i++)
        {
            if (done?.Invoke() == true)
                return true;
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            uint tick = SectorClock.Instance?.Tick ?? 0;
            _net.Now = tick * Dt;
            if (_ship != null)
                _ship.Position += _ship.Velocity * Dt;
            _code.Tick(tick);
        }
        return done?.Invoke() ?? true;
    }

    private async Task Frames(int n)
    {
        for (int i = 0; i < n; i++)
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
    }

    private void Check(string what, bool ok)
    {
        GD.Print($"{(ok ? "ok  " : "FAIL")} {what}");
        if (!ok)
            _failures++;
    }
}
