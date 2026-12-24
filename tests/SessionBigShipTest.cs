using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Xpace.Interiors;
using Xpace.Net;
using Xpace.OnFoot;
using Xpace.Ship;
using Xpace.Space;
using Xpace.World;

namespace Xpace.Tests;

/// <summary>
/// A ship to walk in, in a session: the transport under way at 100 m/s, the real game on one side and plain code over a
/// simulated network on the other.
///
/// As the host (session_big_ship_test), the big ship its own: nobody at the desk, a guest is not cleared; a guest at the
/// desk works it; a guest's fighter shows in its place in the hangar whatever the network's delay, docks and is told; a
/// guest inside shows inside; jumping, the guest's fighter goes along on its pad; lost, the host's player is put off it.
///
/// As a guest (session_big_ship_guest_test), aboard the host's: cleared by the host, its fighter goes in and the clamps
/// take it; the player gets out, takes the lift; the big ship goes to another sector and takes them there; its owner
/// gone, they go on without it; blown up, their fighter goes with it.
/// </summary>
public partial class SessionBigShipTest : Node
{
    [Export] public bool AsGuest;

    private const float Dt = 1f / 60;
    private const byte GuestPeer = 1;
    private static readonly ushort GuestShip = NetIds.PlayerShip(GuestPeer);
    private int _failures;

    private sealed class CodeShip : INetEntity
    {
        public ushort NetId { get; init; }
        public bool IsLocal { get; init; }
        public RemoteTrack Track { get; init; }
        public Hitbox[] Hitboxes => new[] { new Hitbox(Vector3.Zero, new Vector3(5, 3, 10)) };
        public SectorPoint Position;
        public Quaternion Orientation = Quaternion.Identity;
        public Vector3 Velocity;
        public bool Destroyed;
        public ShipSnapshot Snapshot(uint tick) => new() { Tick = tick, Position = Position, Orientation = Orientation, Velocity = Velocity, Destroyed = Destroyed };
        public void TakeHit(HitEvent hit) { }
    }

    private SimulatedNetwork _net;
    private Session _other;
    private SectorHost _main;
    private SessionNode _node;
    private readonly List<CodeShip> _flying = new();

    public override async void _Ready()
    {
        var map = new SectorMap { Start = "a" };
        map.Sectors.Add(new Sector { Id = "a", Title = "A", Scene = "res://tests/fixtures/sectors/a.tscn" });
        map.Sectors.Add(new Sector { Id = "b", Title = "B", Scene = "res://tests/fixtures/sectors/b.tscn" });
        _main = new SectorHost { Map = map, ShipScene = GD.Load<PackedScene>("res://scenes/ships/player_ship.tscn") };
        AddChild(_main);
        _node = new SessionNode { Name = "SessionNode", RemoteShipScene = GD.Load<PackedScene>("res://scenes/ships/remote_fighter.tscn") };
        _node.Spawnables.Add(GD.Load<PackedScene>("res://scenes/ships/transport_01.tscn"));
        _main.AddChild(_node);
        await Frames(2);
        _net = new SimulatedNetwork { Latency = 0.06, Jitter = 0.02, Loss = 0.05 };
        byte here = AsGuest ? GuestPeer : Session.HostPeer, there = AsGuest ? Session.HostPeer : GuestPeer;
        if (AsGuest)
            _other = new Session(there, _net.Join(there)) { TickSeconds = Dt };
        _node.Start(here, _net.Join(here));
        _other ??= new Session(there, _net.Join(there)) { TickSeconds = Dt };
        _other.SpawnRemote = id => new CodeShip { NetId = id, Track = new RemoteTrack { TickSeconds = Dt } };
        _other.SpawnDynamic = (id, scene, look) => new CodeShip { NetId = id, Track = new RemoteTrack { TickSeconds = Dt } };
        _other.Move(0);
        if (AsGuest)
            await Guest();
        else
            await Host();
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    // ---------- the real game hosts, and flies the big ship ----------

    private async Task Host()
    {
        var fighter = new CodeShip { NetId = GuestShip, IsLocal = true, Position = new SectorPoint(0, 3000, 400) };
        _other.Add(fighter);
        _flying.Add(fighter);
        _other.SetRadio(GuestShip, "ACE", true);
        _other.Introduce("ace-pilot", "Ace");
        Crews.View crew = null;
        _other.DocumentArrived += (topic, text) => crew = topic == Crews.Topic ? Crews.Read(text) : crew;
        var told = new List<string>();
        var cleared = new List<(int Dock, int Pad)>();
        var doors = new Dictionary<int, bool>();
        _other.RadioHeard += (e, from, text, speech) => told.Add(text);
        _other.DockCleared += (e, station, dock, pad) => cleared.Add((dock, pad));
        _other.DockChanged += (station, dock, open) => doors[dock] = open;

        var big = GD.Load<PackedScene>("res://scenes/ships/transport_01.tscn").Instantiate<ShipBody>();
        big.Position = new Vector3(0, 3000, 0);
        _main.Sector.AddChild(big);
        await Frames(5);
        Cruise(big);
        ushort id = NetBody.Of(big).NetId;
        Check($"the big ship joined the session and the guest sees it (#{id})", await Until(() => _other.Entity(id) is { Track.ShownTick: not null }, 3));
        var traffic = big.GetNode<StationRadio>("Traffic");
        string name = traffic.Id;
        await Until(() => Puppet() is { Visible: true }, 3);
        fighter.Velocity = big.LinearVelocity;

        // The desk
        SetBeside(new Vector3(100, -7, -15), Quaternion.Identity, false);
        await Frames(30);
        _other.Request(GuestShip, name, (byte)RadioRequest.Docking);
        Check($"nobody at the desk: the guest is not cleared, and told", await Until(() => told.Any(t => t.Contains("operator")), 2) && cleared.Count == 0);
        var desk = DutyPost.Of(big, DutyPost.DockingOperator);
        Walk(big.GlobalTransform.AffineInverse() * desk.GlobalPosition, inside: false);
        Check("a guest on foot at the desk works it", await Until(() => traffic.Manned, 2) && _node.WalkerOf(GuestPeer).GetParent() == big);
        Check("the guest is on the ship's list, in the hangar, and is told so", await Until(() => crew?.Ship == id && crew.Aboard.Any(m => m.Actor == "ace-pilot" && m.Compartment == "hangar"), 2));
        _other.Ask(Crews.Topic, System.Text.Json.JsonSerializer.Serialize(new { Ship = id, Place = CrewPost.DockingOperator }));
        Check("and has the post when their machine asks for it", await Until(() => Crews.At(big.People, CrewPost.DockingOperator) == "ace-pilot" && crew.Aboard.Any(m => m.At == CrewPost.DockingOperator), 2));
        _other.Request(GuestShip, name, (byte)RadioRequest.Docking);
        Check("and the guest's fighter is cleared", await Until(() => cleared.Count > 0 && cleared[^1].Dock > 0, 2));
        HangarDock dock = traffic.Docks.First(d => d.Number == cleared[^1].Dock);
        Check("the leaves open, on the guest's machine too", dock.IsOpen && await Until(() => doors.GetValueOrDefault(dock.Number), 2) && await Until(() => dock.Door.At >= 1, 12));

        // In through the mouth, as the guest's machine has it
        LandingPad pad = dock.Pads[0];
        RemoteShip puppet = Puppet();
        Transform3D rest = big.GlobalTransform.AffineInverse() * pad.GlobalTransform * pad.Rest(puppet);
        Vector3 from = new(100, rest.Origin.Y + 3, rest.Origin.Z);
        SetBeside(from, rest.Basis.GetRotationQuaternion(), false);
        await Frames(60);
        float worst = 0, hull = big.Find<ShipHull>().Left;
        for (int i = 0; i <= 240; i++)
        {
            Vector3 at = from.Lerp(rest.Origin + Vector3.Up * 3, i / 240f);
            SetBeside(at, rest.Basis.GetRotationQuaternion(), false, (rest.Origin - from + Vector3.Up * 3) / 4);
            await Frames(1);
            worst = Mathf.Max(worst, (big.GlobalTransform.AffineInverse() * puppet.GlobalPosition).DistanceTo(at));
        }
        Check($"the guest's fighter shows where it is beside a ship at {big.LinearVelocity.Length():0} m/s ({worst:0.0} m behind at most, going in at {from.DistanceTo(rest.Origin) / 4:0} m/s)", worst < 6);
        SetBeside(rest.Origin, rest.Basis.GetRotationQuaternion(), true);
        Check($"docked there: the pad here shows it, and the guest is told",
              await Until(() => pad.Docks(puppet) && pad.State == LandingPad.PadState.Docked && told[^1].Contains("ocked"), 4));
        Check("the leaves shut", await Until(() => !dock.IsOpen && !doors[dock.Number], 3) && await Until(() => dock.Door.At <= 0, 12));
        float drift = await Drift(big, puppet, rest.Origin);
        Check($"it rides on its pad ({drift * 1000:0.0} mm off), sheltered by the hull, which is whole", drift < 0.01f && puppet.Carrier == big && puppet.RadarCrossSection == 0 && big.Find<ShipHull>().Left >= hull);

        // The host's player at the helm, the guest inside
        var interior = big.Find<ShipInterior>();
        interior.Enter();
        ShipSeat helm = interior.Root.FindChildren("*", "", true, false).OfType<ShipSeat>().First();
        helm.SitDown(null);
        Transform3D beside = interior.Root.GlobalTransform.AffineInverse() * helm.Exit.GlobalTransform;
        Walk(beside.Origin, inside: true);
        Check("a guest inside shows inside, on the bridge", await Until(() => _node.WalkerOf(GuestPeer) is { } w && w.GetParent() == interior.Root && w.Position.DistanceTo(beside.Origin) < 0.1f, 2));

        // At the ship's panels, on the guest's machine: its screens there, and its buttons
        var screens = new Dictionary<byte, byte[]>();
        _other.ScreenShown += (peer, ship, screen, packed) => { if (ship == id) screens[screen] = packed; };
        Check($"the bridge's screens are on the guest's machine too ({screens.Count})", await Until(() => screens.Count == big.Device<DisplayDevice>().Count, 3));
        var decoys = big.Device<DispenserDevice>();
        Check("the ship's programs are up", await Until(() => big.Computer.ScreenText().Contains("Bridge status resident"), 90));
        await Frames(60);
        int chaff = decoys.ChaffLeft;
        _other.Work(id, ShipWork.Button, (byte)ShipButton.Chaff, 0);
        await Frames(60);
        Check("a guest who is at no post presses nothing", decoys.ChaffLeft == chaff);
        _other.Ask(Crews.Topic, System.Text.Json.JsonSerializer.Serialize(new { Ship = id, Place = CrewPost.FirstOfficer }));
        Check("the guest sits at the first officer's post", await Until(() => Crews.At(big.People, CrewPost.FirstOfficer) == "ace-pilot", 2));
        _other.Work(id, ShipWork.Button, (byte)ShipButton.Chaff, 0);
        Check("and throws the ship's chaff", await Until(() => decoys.ChaffLeft == chaff - 1, 2));
        byte threat = (byte)big.Device<DisplayDevice>().IndexOf("THREAT");
        byte[] before = screens[threat];
        _other.Work(id, ShipWork.Key, threat, (byte)DisplayKey.Sound);
        Check("and works a screen's keys, and sees it", await Until(() => screens[threat] != before, 3));
        long sent = big.Find<ScreenRelay>().BytesSent;
        await Frames(300);
        Check($"for {(big.Find<ScreenRelay>().BytesSent - sent) / 5.0 / 1000:0.0} kB/s", big.Find<ScreenRelay>().BytesSent - sent < 5 * 40000);

        // To another sector, the guest's fighter on its pad
        FloatingOrigin a = _main.Sector;
        byte? went = null;
        _other.KeepShown = (e, place, there) => { if (e.NetId == id) went = place; return true; };
        _main.Jump("b", big.GlobalTransform, big);
        Check("the host is in the other sector, with the big ship and the guest's fighter", _main.Here.Id == "b" && _main.Sector.IsAncestorOf(big) && _main.Sector.IsAncestorOf(puppet));
        Cruise(big);
        Check("the guest hears where it went", await Until(() => went == 1, 2));
        _other.Move(1);
        drift = await Drift(big, puppet, rest.Origin);
        Check($"the guest's fighter is still the same, on its pad ({drift * 1000:0.0} mm off)", IsInstanceValid(puppet) && Puppet() == puppet && drift < 0.01f && _node.Session.PlaceOf(GuestShip) == 1);
        Check("and so is the guest, on the bridge", _node.WalkerOf(GuestPeer)?.GetParent() == interior.Root);

        // Their own ship stayed behind: the session knows where each is
        Check($"the host's own ship waits where it was, its player elsewhere", _other.PlaceOf(NetIds.PlayerShip(0)) == 0 && _other.PlaceOfPeer(0) == 1 && _main.Root("a") == a);

        Check("the list says who is where: the host's player at the controls, the guest on the bridge",
              await Until(() => Crews.At(big.People, CrewPost.Pilot) == Universe.Current.LocalPilotId && Crews.Member(big.People, "ace-pilot")?.Compartment == "bridge", 2));
        Crews.Leave(big.People, "ace-pilot");
        PersonRecord operatorHired = big.People.Enlist(CrewPost.DockingOperator);
        Check("an operator hired: the guest is told", operatorHired != null && await Until(() => crew.Aboard.Any(m => m.Actor == operatorHired.Id && m.At == CrewPost.DockingOperator), 2));

        // Lost: while it breaks up there is time to get to the pods
        string answer = null;
        _other.DocumentArrived += (topic, text) => answer = topic == Escapes.Topic ? text : answer;
        void Board(string bay) => _other.Ask(Escapes.Topic, System.Text.Json.JsonSerializer.Serialize(new { Ship = id, Bay = bay }));
        Board("pod_2");
        await Frames(30);
        Check("no pod leaves a ship that is whole", answer == null && Universe.Current.State.Pilot("ace-pilot").Ship.Escaped == "");
        big.Find<ShipHull>().Destroy(0.5f);
        Check($"its hull gives way: {big.BreakUpSeconds:0} s until it breaks up, and the guest's machine is told how long it has",
              Mathf.Abs((float)big.BreakUpSeconds - 20) < 0.1f && await Until(() => _other.Entity(id) is { } e && e.Track.Sample() is { Destroyed: true } p && Mathf.Abs(p.Heat - 0.5f) < 0.06f, 2));
        Check("the host's player still aboard, told to leave", ShipInterior.Shown == interior && interior.Alarm.Contains("ABANDON SHIP"));
        Board("pod_2");
        Check("the guest gets a pod", await Until(() => answer != null, 2) && Universe.Current.State.Pilot("ace-pilot").Ship is { Escaped.Length: > 0 } inPod && inPod.Hull.Contains("hull_pod"));
        _other.SetFitting(GuestShip, "res://assets/ship/hulls/hull_pod.tres>|");
        Check("their ship shows as one", await Until(() => puppet.Bounds.Size.Z < 4 && puppet.GetNodeOrNull<Node3D>("Shell") is { Visible: true }, 2) && !puppet.GetNode<Node3D>("Exterior").Visible);
        answer = null;
        Board("pod_2");
        await Frames(30);
        Check("that one is gone", answer == null);
        Escapes.Ask(big, "pod_1");
        await Frames(5);
        Check("the host's player leaves in another: their own ship, from the sector it waited in, is the pod",
              _main.Vessel == _main.Ship && _main.Sector.IsAncestorOf(_main.Ship) && _main.Here.Id == "b" && _main.Ship.Spec.ResourcePath.Contains("hull_pod") && _node.Session.PlaceOf(NetIds.PlayerShip(0)) == 1 &&
              await Until(() => _main.Ship.FindChildren("*", "", true, false).OfType<ShipSeat>().First().Taken, 1));
        big.BreakUp(0.5);
        await Frames(60);
        Check("the ship breaks up without them", big.BrokenUp && !_main.Ship.Wrecked);
        Check("its crew is dead for good, and the guest is told", await Until(() => !Universe.Current.State.People.ContainsKey(operatorHired.Id) && crew.Aboard.Count == 0, 2));
        Check("the ship lost: the host's player is out of it, in their own seat", await Until(() => ShipInterior.Shown == null && _main.Vessel == _main.Ship, 2));
        Check("the guest sees it blown up", await Until(() => _other.Entity(id) is { } e && e.Track.Sample().Destroyed, 2));
    }

    // ---------- the real game is a guest, aboard the host's big ship ----------

    private async Task Guest()
    {
        ShipBody fighter = _main.Ship;
        fighter.Device<RadioDevice>().Powered = true;
        var host = new CodeShip { NetId = NetIds.PlayerShip(0), IsLocal = true, Position = new SectorPoint(0, 3000, 5000) };
        _other.Add(host);
        await Until(() => _node.Session.Synced, 3);
        CodeShip carrier = Spawn(new SectorPoint(0, 3000, 0));
        string name = $"#{carrier.NetId}";
        ShipBody big = null;
        Check("the host's big ship shows here", await Until(() => (big = _node.NodeOf(carrier.NetId) as ShipBody) != null && big.Visible, 3));
        await Frames(30);
        Check($"with its speed ({big.LinearVelocity.Length():0} m/s)", Mathf.Abs(big.LinearVelocity.Length() - 100) < 1);
        var traffic = big.GetNode<StationRadio>("Traffic");
        HangarDock dock = traffic.Docks.First();
        LandingPad pad = dock.Pads[0];

        // The host's word on the hangar, as with any station
        (ushort Ship, string Station, byte What)? asked = null;
        _other.Requested += (ship, station, what) => asked = (ship, station, what);
        Vector3 rest = big.ToLocal(pad.GlobalTransform * pad.Rest(fighter).Origin);
        Basis nose = big.GlobalBasis.Inverse() * pad.GlobalBasis;
        Put(fighter, big, new Vector3(70, rest.Y + 2.8f, rest.Z), nose);
        var radio = fighter.Device<RadioDevice>();
        radio.Ask(RadioRequest.Docking, traffic);
        Check($"asking its traffic goes to the host", await Until(() => asked == (GuestShip, name, (byte)RadioRequest.Docking), 2));
        _other.Cleared(GuestShip, name, dock.Number, pad.Number);
        _other.Dock(name, dock.Number, true);
        Check("cleared by the host: the leaves open here", await Until(() => radio.Dock == dock.Number && dock.IsOpen, 2) && await Until(() => dock.Door.At >= 1, 12));
        Put(fighter, big, new Vector3(70, rest.Y + 2.8f, rest.Z), nose);
        float hull = fighter.Find<ShipHull>().Left;
        foreach (Vector3 to in new[] { new Vector3(14, rest.Y + 2.8f, rest.Z), rest + new Vector3(0, 2.6f, 0), rest })
            await Go(fighter, big, to, nose, to == rest ? 1.5f : 12, () => pad.HeldShip == fighter);
        Check($"in through the mouth of a ship the host flies, onto its pad (hull {fighter.Find<ShipHull>().Left:0} of {hull:0})",
              await Until(() => pad.Docks(fighter), 10) && fighter.Find<ShipHull>().Left >= hull);
        float drift = await Drift(big, fighter, rest);
        Check($"it rides along ({drift * 1000:0.0} mm off)", drift < 0.01f);
        Check("the host hears it is on the clamps, and where",
              await Until(() => _other.Beside(GuestShip) is { State.Held: true } b && b.State.Carrier == carrier.NetId && b.State.Position.DistanceTo(rest) < 0.01f, 1));
        _other.Dock(name, dock.Number, false);

        // Out of the seat, and up
        var seat = fighter.FindChildren("*", "", true, false).OfType<ShipSeat>().First();
        seat.Leave(pad);
        await Frames(60);
        Walker walker = Walker.Local;
        Vector3 stood = big.ToLocal(walker.GlobalPosition);
        await Frames(60);
        Check($"on foot in its hangar, still ({big.ToLocal(walker.GlobalPosition).DistanceTo(stood) * 1000:0} mm)", walker.IsOnFloor() && big.ToLocal(walker.GlobalPosition).DistanceTo(stood) < 0.02f);
        Check("the host sees them there", await Until(() => _other.WalkerOf(GuestPeer) is { Inside: false } w && w.Station == name && w.Position.DistanceTo(stood) < 0.1f, 1));

        // Its people, as the host tells them
        var wishes = new List<string>();
        _other.Asked += (peer, topic, text) => { if (topic == Crews.Topic) wishes.Add(text); };
        void Tell(params CrewMember[] people) =>
            _other.SendDocument(GuestPeer, Crews.Topic, System.Text.Json.JsonSerializer.Serialize(new Crews.View { Ship = carrier.NetId, Aboard = people.ToList() }));
        var me = new CrewMember { Actor = Universe.Current.LocalPilotId, Compartment = "hangar" };
        var hand = new CrewMember { Actor = "person-c1", At = CrewPost.DockingOperator };
        var desk = DutyPost.Of(big, DutyPost.DockingOperator);
        Check("aboard and told nothing, this machine asks who is here", await Until(() => wishes.Count > 0, 3) && !desk.Crewed);
        Tell(me, hand);
        Check("the operator the host has shows at the desk", await Until(() => desk.Crewed, 2));
        Tell(me);
        Check("and gone, no longer", await Until(() => !desk.Crewed, 2));
        wishes.Clear();
        walker.GlobalPosition = desk.GlobalPosition;
        Check("at the desk, this machine asks for the post", await Until(() => wishes.Any(w => w.Contains(CrewPost.DockingOperator)), 3));
        big.GetNode<Passage>("Hangar/Lift").Use(walker);
        await Frames(60);
        Check("up the lift, inside, and the host knows", ShipInterior.Shown?.Ship == big && walker.IsOnFloor() && await Until(() => _other.WalkerOf(GuestPeer) is { Inside: true }, 1));
        ShipSeat helm = ShipInterior.Shown.Root.FindChildren("*", "", true, false).OfType<ShipSeat>().First();
        walker.MoveTo(ShipInterior.Shown.Root, new Transform3D(Basis.Identity, helm.Exit.GlobalPosition));
        Check("the helm is its owner's", helm.Offer(walker) == null);

        // The first officer's post is anyone's
        ShipSeat post = ShipInterior.Shown.Root.FindChildren("*", "", true, false).OfType<ShipSeat>().First(s => s.Post == CrewPost.FirstOfficer);
        walker.MoveTo(ShipInterior.Shown.Root, new Transform3D(Basis.Identity, post.Exit.GlobalPosition));
        Check("the first officer's post isn't", post.Offer(walker) != null);
        wishes.Clear();
        post.Use(walker);
        Check("sat at it, this machine asks for it", await Until(() => wishes.Any(w => w.Contains(CrewPost.FirstOfficer)), 3) && post.Taken && !helm.Taken);
        (ushort Ship, ShipWork What, byte Which)? worked = null;
        _other.Worked += (peer, ship, what, which, value) => worked = (ship, what, which);
        Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = Key.C, Pressed = true });
        await Frames(2);
        Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = Key.C, Pressed = false });
        Check("the chaff key there goes to the ship's owner", await Until(() => worked == (carrier.NetId, ShipWork.Button, (byte)ShipButton.Chaff), 2));
        var card = big.Device<DisplayDevice>();
        card.PressKeyOn("SCOPE", DisplayKey.ZoomIn);
        Check("and so does a screen's key", await Until(() => worked == (carrier.NetId, ShipWork.Key, (byte)card.IndexOf("SCOPE")), 2));
        var packed = new System.IO.MemoryStream();
        using (var z = new System.IO.Compression.DeflateStream(packed, System.IO.Compression.CompressionLevel.Fastest, true))
            z.Write(new byte[] { 2, 1, 5, 4, 0, 0, 0, 0, 0, 2, 128, 1, 0 });      // a list: a box over all of it, in the fifth colour
        _other.SendScreen(GuestPeer, carrier.NetId, (byte)card.IndexOf("SCOPE"), packed.ToArray());
        Color ground = card.Spec.Lists ? card.Screens[card.IndexOf("SCOPE")].Colours[5] : default;
        Check("what the owner's screen shows is shown here", await Until(() => card.Shown > 0, 2) && card.Picture("SCOPE").GetPixel(200, 200) is Color c && new Vector3(c.R - ground.R, c.G - ground.G, c.B - ground.B).Length() < 0.02f);
        post.GetUp();
        await Frames(10);

        // The host takes it to the other sector
        carrier.Position = new SectorPoint(5000, 100, -2000);
        _other.Move(carrier.NetId, 1);
        _other.Move(1);
        Check("the big ship goes to another sector: the player and their fighter with it",
              await Until(() => _main.Here.Id == "b", 2) && _main.Sector.IsAncestorOf(big) && _main.Sector.IsAncestorOf(fighter) && ShipInterior.Shown?.Ship == big && IsInstanceValid(walker));
        Check($"where its owner has it ({_node.Sector(big.GlobalPosition, 1).To(carrier.Position).Length():0} m)", _node.Sector(big.GlobalPosition, 1).To(carrier.Position).Length() < 60);
        Check("the host knows they are there", await Until(() => _other.PlaceOfPeer(GuestPeer) == 1 && _other.PlaceOf(GuestShip) == 1, 2));
        await Frames(60);
        Check($"it goes on ({big.LinearVelocity.Length():0} m/s), the fighter on its pad", Mathf.Abs(big.LinearVelocity.Length() - 100) < 1 && await Drift(big, fighter, rest) < 0.01f);

        // Its owner gone
        _flying.Remove(carrier);
        _other.Despawn(carrier.NetId, SectorClock.Instance.Tick, false);
        Check("the big ship gone with its owner: the player is back in their own ship, free in space",
              await Until(() => !IsInstanceValid(big), 3) && ShipInterior.Shown == null && !fighter.Held && !fighter.Wrecked && _main.Vessel == fighter);
        await Frames(10);
        Check("in its seat", seat.Taken);

        // Another, that blows up with the fighter in it
        carrier = Spawn(_node.Sector(fighter.GlobalPosition, 1) + new Vector3(300, 0, 0), 1);
        await Until(() => (big = _node.NodeOf(carrier.NetId) as ShipBody) != null && big.Visible, 3);
        await Frames(30);
        big.GetNode<StationRadio>("Traffic").Docks.First().Pads[0].Berth(fighter);
        await Frames(30);
        Check("docked in another", fighter.Carrier == big && !fighter.Wrecked);
        carrier.Destroyed = true;
        Check("blown up on its owner's machine: the fighter in its hangar goes with it", await Until(() => fighter.Wrecked, 2));
    }

    private CodeShip Spawn(SectorPoint at, byte place = 0)
    {
        var ship = new CodeShip { NetId = _other.NewDynamicId(), IsLocal = true, Position = at, Velocity = new Vector3(0, 0, -100) };
        _other.Spawn(ship, 0, place);
        _flying.Add(ship);
        return ship;
    }

    // ---------- helpers ----------

    // At 100 m/s, straight, with nobody working it
    private static void Cruise(ShipBody big)
    {
        big.Holder = new Rail(new Vector3(0, 0, -100), big);
    }

    private sealed class Rail(Vector3 velocity, ShipBody big) : IShipHold
    {
        private Spot _at = Spot.At(big, big.GlobalPosition);
        public ShipState Hold(ShipBody ship, double delta)
        {
            _at = Spot.At(ship, _at.World + velocity * (float)delta);
            return new ShipState { Position = _at.World, Orientation = Quaternion.Identity, Velocity = velocity };
        }
    }

    private RemoteShip Puppet() => _node.NodeOf(GuestShip) as RemoteShip;

    private void SetBeside(Vector3 at, Quaternion turn, bool held, Vector3 velocity = default)
    {
        ushort big = _other.Entities.First(e => NetIds.IsDynamic(e.NetId)).NetId;
        _other.SetBeside(GuestShip, new BesideState { Ship = GuestShip, Carrier = big, Held = held, Position = at, Turn = turn, Velocity = velocity });
    }

    private void Walk(Vector3 at, bool inside) => _other.Walk(new WalkerState
    {
        Station = $"#{_other.Entities.First(e => NetIds.IsDynamic(e.NetId)).NetId}", Position = at, Facing = Quaternion.Identity, Grounded = true, Inside = inside,
    });

    private static void Put(ShipBody ship, ShipBody big, Vector3 at, Basis nose) => ship.State = new ShipState
    {
        Position = big.ToGlobal(at), Orientation = (big.GlobalBasis * nose).Orthonormalized().GetRotationQuaternion(), Velocity = big.LinearVelocity,
    };

    private async Task Go(ShipBody ship, ShipBody big, Vector3 to, Basis nose, float speed, Func<bool> done)
    {
        for (int i = 0; i < 60 * 12 && !done(); i++)
        {
            Vector3 way = to - big.ToLocal(ship.GlobalPosition);
            if (way.Length() < speed / 50)
                return;
            Put(ship, big, big.ToLocal(ship.GlobalPosition), nose);
            ship.LinearVelocity = big.VelocityAt(ship.GlobalPosition) + big.GlobalBasis * (way.Normalized() * Mathf.Min(speed, way.Length() * 60));
            await Frames(1);
        }
    }

    // The farthest from its place aboard, over a second
    private async Task<float> Drift(ShipBody big, Node3D ship, Vector3 at)
    {
        float worst = 0;
        for (int i = 0; i < 60; i++)
        {
            await Frames(1);
            worst = Mathf.Max(worst, (big.GlobalTransform.AffineInverse() * ship.GlobalPosition).DistanceTo(at));
        }
        return worst;
    }

    private async Task Frames(int n)
    {
        for (int i = 0; i < n; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            if (_net == null || _other == null)
                continue;
            uint tick = SectorClock.Instance.Tick;
            _net.Now = tick * Dt;
            foreach (CodeShip s in _flying)
                s.Position += s.Velocity * Dt;
            _other.Tick(tick);
        }
    }

    private async Task<bool> Until(Func<bool> done, double seconds)
    {
        for (int i = 0; i < seconds * 60 && !done(); i++)
            await Frames(1);
        return done();
    }

    private void Check(string what, bool ok)
    {
        GD.Print((ok ? "ok   " : "FAIL ") + what);
        if (!ok)
            _failures++;
    }
}
