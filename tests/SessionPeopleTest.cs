using System.Collections.Generic;
using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Xpace.Net;
using Xpace.Ship;
using Xpace.Space;
using Xpace.World;

namespace Xpace.Tests;

/// <summary>
/// Free people and cargo in a session: the game is the host and a guest runs beside it as plain code. The guest sees
/// the free people's ships and the pods that are spilt; its pilot's jettison goes to the host, which throws out what
/// its record holds; flying past a pod its pilot gets the cargo on the host; and a bounty is paid to the guest's pilot.
/// Run: Godot --headless --fixed-fps 60 --path . res://tests/session_people_test.tscn
/// Exits with 0 if every check passed.
/// </summary>
public partial class SessionPeopleTest : Node
{
    private const float Dt = 1f / 60;
    private const byte GuestPeer = 1;
    private static readonly ushort GuestShipId = NetIds.PlayerShip(GuestPeer);
    private static readonly Hitbox Box = new(Vector3.Zero, new Vector3(5, 3, 10));
    private int _failures;

    private sealed class CodeShip : INetEntity
    {
        public ushort NetId { get; init; }
        public bool IsLocal { get; init; }
        public RemoteTrack Track { get; init; }
        public Hitbox[] Hitboxes => new[] { Box };
        public SectorPoint Position;
        public Vector3 Velocity;

        public ShipSnapshot Snapshot(uint tick) => new() { Tick = tick, Position = Position, Orientation = Quaternion.Identity, Velocity = Velocity };

        public void TakeHit(HitEvent hit) { }
    }

    private SimulatedNetwork _net;
    private Session _code;
    private CodeShip _ship;

    public override async void _Ready()
    {
        Universe.Current.Forget();
        var main = GD.Load<PackedScene>("res://scenes/main.tscn").Instantiate<SectorHost>();
        AddChild(main);
        var node = main.GetNode<SessionNode>("SessionNode");
        await Frames(2);
        _net = new SimulatedNetwork { Latency = 0.05, Jitter = 0.01, Loss = 0.02 };
        node.Start(Session.HostPeer, _net.Join(Session.HostPeer));
        _code = new Session(GuestPeer, _net.Join(GuestPeer)) { TickSeconds = Dt };
        int podScene = node.Spawnables.ToList().FindIndex(s => s.ResourcePath.EndsWith("cargo_pod.tscn"));
        Check("pods are among what can appear on other machines", podScene >= 0);
        int pods = 0;
        _code.SpawnDynamic = (id, scene, _) =>
        {
            if (scene == podScene)
                pods++;
            return new CodeShip { NetId = id, IsLocal = false, Track = new RemoteTrack() };
        };
        _ship = new CodeShip { NetId = GuestShipId, IsLocal = true, Position = new SectorPoint(3000, 5000, 3000) };
        _code.Move(0);
        _code.Add(_ship);
        _code.SetRadio(GuestShipId, "ACE", true);
        _code.Introduce("ace-pilot", "Ace");
        await Run(90);
        PilotRecord ace = Universe.Current.State.Pilot("ace-pilot");
        RemoteShip puppet = main.Sector.GetNodeOrNull<RemoteShip>($"Player{GuestPeer}");
        Check("the guest's ship is here", puppet != null);
        if (puppet == null)
        {
            End();
            return;
        }

        // Posts aboard: the host says who is where; only someone aboard sits down
        Crews.View crew = null;
        int told = 0;
        _code.DocumentArrived += (topic, text) => { if (topic == Crews.Topic) { crew = Crews.Read(text); told++; } };
        string Wish(string place) => System.Text.Json.JsonSerializer.Serialize(new { Ship = GuestShipId, Place = place });
        _code.Ask(Crews.Topic, Wish("pilot"));
        Check("a guest who isn't aboard gets no seat", await Run(120, () => crew != null) && crew.Aboard.Count == 0);
        Crews.Board(ace.Ship, "ace-pilot");
        crew = null;
        _code.Ask(Crews.Topic, Wish("pilot"));
        Check("aboard, the guest sits at the controls, on the host too", await Run(120, () => crew != null) && crew.Ship == GuestShipId && crew.Aboard.Single().At == "pilot" && Crews.At(ace.Ship, CrewPost.Pilot) == "ace-pilot");
        await Run(30);
        crew = null;
        Crews.Leave(ace.Ship, "ace-pilot");
        Universe.Current.TellCrew(GuestShipId);
        Check("any change on the host, every guest hears of", await Run(120, () => crew != null) && crew.Aboard.Single().At == "");
        crew = null;
        _code.Ask(Crews.Topic, "nonsense");
        await Run(60);
        Check("nonsense is not answered", crew == null);

        ace.Ship.Cargo["iron"] = 4;
        Universe.Current.Touch(ace);

        // A guest's scanner asks the host what a hold has
        string reading = null;
        _code.DocumentArrived += (topic, text) => reading = topic == Universe.ScanTopic ? text : reading;
        _code.Ask(Universe.ScanTopic, $"{GuestShipId} 7");
        Check("the host reads a hold for a guest's scanner", await Run(120, () => reading != null));
        var read = reading == null ? null : System.Text.Json.JsonSerializer.Deserialize<ScanReading>(reading);
        Check($"and answers what it asked ({reading})", read?.Asked == 7 && read.Tonnes == 4 && read.Cargo.GetValueOrDefault("iron") == 4);

        // A guest hires through the host, once in a hangar of the station
        Universe.Current.Population = GD.Load<PopulationSpec>("res://assets/people/population.tres");
        Staff.Muster(Universe.Current.State, Universe.Current.Population, Universe.Current.Book);
        StaffView staff = null;
        _code.DocumentArrived += (topic, text) => staff = topic == StaffDesk.Topic ? System.Text.Json.JsonSerializer.Deserialize<StaffView>(text) : staff;
        ace.Credits = 50_000;
        _code.Ask(StaffDesk.Topic, System.Text.Json.JsonSerializer.Serialize(new StaffRequest { Station = "ALPHA" }));
        Check("a guest sees who looks for work at a station", await Run(180, () => staff != null) && staff.Candidates.Count > 0 && !staff.Present);
        string hand = staff.Candidates[0].Id;
        SectorPoint away = _ship.Position;
        Vector3 inside = main.Sector.GetNode<Node3D>("MiltecAlpha").FindChildren("*", "", true, false).OfType<LandingPad>().First().GlobalPosition + Vector3.Up * 5;
        _ship.Position = main.Sector.Origin + inside;
        await Run(90);
        staff = null;
        _code.Ask(StaffDesk.Topic, System.Text.Json.JsonSerializer.Serialize(new StaffRequest { Station = "ALPHA", Do = StaffRequest.Hire, Person = hand }));
        Check("and in its hangar hires one, on the host's universe", await Run(180, () => staff != null) && staff.Payroll > 0 && Universe.Current.State.People[hand].Employer == PilotRecord.OwnerPrefix + "ace-pilot");
        FleetView fleet = null;
        _code.DocumentArrived += (topic, text) => fleet = topic == FleetDesk.Topic ? System.Text.Json.JsonSerializer.Deserialize<FleetView>(text) : fleet;
        _code.Ask(FleetDesk.Topic, System.Text.Json.JsonSerializer.Serialize(new FleetRequest()));
        Check("a guest's fleet card shows their people and the map", await Run(180, () => fleet != null) && fleet.People.Any(p => p.Id == hand && p.Ashore == "ALPHA") && fleet.Places.Any(p => p.Id == "KESTREL") && fleet.Sector == "sector_01");
        Universe.Current.State.CargoShips["T-G"] = new CargoShipRecord
        {
            Id = "T-G", Model = "res://assets/ship/models/freighter.tres", Owner = PilotRecord.OwnerPrefix + "ace-pilot", Home = "KESTREL", At = "KESTREL", Orders = CargoShipRecord.Hold,
            State = CargoShipRecord.Waiting, Phase = CargoShipRecord.Parked, Fuel = 8,
        };
        fleet = null;
        _code.Ask(FleetDesk.Topic, System.Text.Json.JsonSerializer.Serialize(new FleetRequest { Do = FleetRequest.Order, Ship = "T-G", Orders = CargoShipRecord.GoTo, To = "DRYDOCK" }));
        Check($"orders to a guest's ship in another sector go by the relay ({fleet?.Message})", await Run(180, () => fleet != null) && fleet.Message.StartsWith("Sent") && Universe.Current.State.CargoShips["T-G"].Orders == CargoShipRecord.Hold);
        Universe.Current.State.Clock += 61;
        Check("and are followed once they get there", await Run(900, () => Universe.Current.State.CargoShips["T-G"].Orders == CargoShipRecord.GoTo));
        _ship.Position = away;
        await Run(90);

        _code.Ask(Universe.JettisonTopic, "");
        Check("the guest's jettison empties its pilot's hold on the host", await Run(120, () => ace.Ship.Tonnes == 0));
        Check($"the guest sees the pod ({pods})", await Run(120, () => pods == 1));

        CargoPod pod = Sectors.InGroup(puppet, CargoPod.Group).OfType<CargoPod>().FirstOrDefault();
        Check("the pod drifts on the host", pod != null);
        if (pod != null)
        {
            await Run(60 * 6);
            _ship.Position = FloatingOrigin.Of(puppet).Origin + pod.Position;
            _ship.Velocity = pod.Velocity;
            Check($"flying past it, the guest's pilot gets the cargo on the host ({ace.Ship.Tonnes} t)", await Run(240, () => { _ship.Position = FloatingOrigin.Of(puppet).Origin + pod.Position; return ace.Ship.Tonnes == 4; }));
        }

        // A price on a free person's head, paid to the guest's pilot
        var state = Universe.Current.State;
        state.People["person-9"] = new PersonRecord { Id = "person-9", First = "Test", Last = "Pirate" };
        var payer = (OrganisationRecord)Universe.Current.Account("gate_authority");
        payer.Credits = 10_000;
        payer.Bounties["person-9"] = 3000;
        var prey = GD.Load<PackedScene>("res://scenes/ships/escort_fighter.tscn").Instantiate<ShipBody>();
        prey.Actor = "person-9";
        foreach (Xpace.Computer.ShipComputer c in prey.FindChildren("*", "", true, false).OfType<Xpace.Computer.ShipComputer>())
            c.PowerOnAtStart = false;
        main.Sector.AddChild(prey);
        long before = ace.Credits;
        Combat.Struck(prey, puppet);
        Combat.Down(prey, prey.GlobalPosition);
        Check($"the bounty goes to the guest's pilot ({ace.Credits - before})", ace.Credits - before == 3000);
        End();
    }

    private void End()
    {
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private void Check(string what, bool ok)
    {
        GD.Print($"{(ok ? "ok  " : "FAIL")} {what}");
        if (!ok)
            _failures++;
    }

    private async Task Frames(int n)
    {
        for (int i = 0; i < n; i++)
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
    }

    private async Task<bool> Run(int steps, Func<bool> done = null)
    {
        for (int i = 0; i < steps; i++)
        {
            if (done?.Invoke() == true)
                return true;
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            uint tick = SectorClock.Instance?.Tick ?? 0;
            _net.Now = tick * Dt;
            _code.Tick(tick);
        }
        return done?.Invoke() ?? true;
    }
}
