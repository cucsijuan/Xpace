using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Xpace.Computer;
using Xpace.Ship;
using Xpace.Space;
using Xpace.World;

namespace Xpace.Tests;

/// <summary>
/// Waiting for a pad at a full station (the small one on a keel, four pads), from COMMS.COM:
///
///   - the line by itself: a free pad is for the first it fits, one kept for a ship is no one else's, whoever asks later
///     gets one only when there are more than the ships ahead can use;
///   - with every pad given, the ship is put in line behind one that asked before, and COMMS shows its place;
///   - a pad comes free: the first in line is called; it doesn't answer, and the turn passes to the ship: COMMS says
///     CONFIRM, with the seconds left, and the station's first option CONFIRM DOCKING;
///   - a third ship that asks meanwhile doesn't get the pad kept for it;
///   - confirmed from the screen's keys, it is cleared to that pad;
///   - a ship whose radio goes off loses its place.
///
/// Run: Godot --headless --fixed-fps 60 --path . res://tests/docking_queue_test.tscn
/// Exits with 0 if every check passed.
/// </summary>
public partial class DockingQueueTest : Node3D
{
    private ShipBody _ship;
    private DisplayDevice _display;
    private int _failures;

    public override async void _Ready()
    {
        Universe.Current?.Forget();
        Line();

        var scene = GD.Load<PackedScene>("res://scenes/stations/keel_station.tscn").Instantiate<Node3D>();
        scene.Name = "Works";
        AddChild(scene);
        StationRadio station = scene.GetNode<StationRadio>("Radio");
        station.ConfirmSeconds = 8;

        _display = new DisplayDevice { Screens = new Godot.Collections.Array<DisplayScreen> { GD.Load<DisplayScreen>("res://assets/ship/displays/comms.tres") } };
        RadioDevice mine = Ship("TESTER", new Vector3(0, 0, 1500), true);
        Check("COMMS.COM is resident", await Until(() => _ship.Computer.ScreenText().Contains("Radio resident"), 60));
        await Desk.OpenComms(this, _display);

        RadioDevice[] four = Enumerable.Range(1, 4).Select(i => Ship($"FIRST{i}", new Vector3(200 * i, 0, -2500), false)).ToArray();
        RadioDevice early = Ship("EARLY", new Vector3(-200, 0, -2500), false), later = Ship("LATER", new Vector3(-400, 0, -2500), false);
        await Seconds(0.2);
        foreach (RadioDevice r in four)
            r.Ask(RadioRequest.Docking, station);
        await Seconds(1);
        Check("four ships have the four pads", four.Select(r => (r.Dock, r.Pad)).Distinct().Count() == 4 && four.All(r => r.Dock != 0));

        early.Ask(RadioRequest.Docking, station);
        await Seconds(1);
        // The contacts are listed nearest first: the station's radio is the nearest
        await Key(DisplayKey.Select);
        await Key(DisplayKey.Select);
        await Seconds(1);
        Check($"with none left, in line: {mine.Heard.LastOrDefault().Text}", early.Place == 1 && mine.Place == 2 && mine.Dock == 0);
        Check($"COMMS shows its place\n{Comms()}", Comms().Contains("QUEUE 2"));

        (int dock, int pad) = (four[0].Dock, four[0].Pad);
        four[0].GetParent().QueueFree();
        Check($"a pad free: the first in line is called ({early.Heard.LastOrDefault().Text})", await Until(() => early.ConfirmIn > 0, 3) && mine.ConfirmIn == 0);
        Check("a ship gone leaves nothing behind: its pad is nobody's", station.Docks.First(d => d.Number == dock).PadNumbered(pad).AssignedTo == null);
        later.Ask(RadioRequest.Docking, station);
        await Seconds(1);
        Check("one who asks now goes behind, the pad kept", later.Place == 3 && later.Dock == 0);
        Check("it doesn't answer: its turn passes", await Until(() => early.Place == 0 && mine.ConfirmIn > 0, 10) && early.Heard[^1].Text.Contains("next ship"));
        await Seconds(0.5);
        Check($"it is the ship's turn: {mine.Heard.LastOrDefault().Text}\n{Comms()}", Comms().Contains("CONFIRM ") && mine.Dock == 0);
        await Key(DisplayKey.Select);
        await Seconds(0.3);
        Check($"the option says so\n{Comms()}", Comms().Contains("CONFIRM DOCKING") && Comms().Contains("REQUEST LAWS"));
        await Key(DisplayKey.Select);
        Check("confirmed: cleared to that pad", await Until(() => mine.Dock == dock && mine.Pad == pad, 3) && mine.Place == 0);
        Check("the one behind moves up", await Until(() => later.Place == 1, 1));
        await Seconds(0.5);
        Check($"COMMS shows the hangar\n{Comms()}", Comms().Contains($"HANGAR {dock}") && !Comms().Contains("QUEUE"));

        // The police use a door without taking the hangar's pads from whoever waits
        later.Ask(RadioRequest.Docking, station);
        await Seconds(1);
        HangarDock other = station.Docks.First(d => d.Number != dock);
        station.Hold(other, scene, 30);
        RadioDevice inside = four.First(r => IsInstanceValid(r) && r.Dock == other.Number);
        int left = inside.Pad;
        inside.GetParent().QueueFree();
        Check("a pad free in a hangar the police are passing through is given all the same", await Until(() => later.ConfirmIn > 0, 3) && later.Heard[^1].Text.Contains($"hangar {other.Number}, pad {left}"));

        later.Powered = false;
        await Seconds(1);
        Check("its radio off, a ship is out of the line", later.Place == 0 && station.Line.Count == 0);

        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private void Line()
    {
        var line = new PadQueue();
        bool there = true;
        (int, int) small = (1, 1), big = (1, 2);
        line.Join("big", p => p == big, () => there);
        PadQueue.Wait any = line.Join("any", _ => true, () => true);
        Check("a pad the first doesn't fit is the next one's", line.Spared(new[] { small }, "any").SequenceEqual(new[] { small }));
        Check("the one it fits is not", line.Spared(new[] { big }, "any").Count == 0 && line.Spared(new[] { big }, "big").Count == 1);
        Check("one who isn't in line gets what all of them leave", line.Spared(new[] { small, big }, "new").Count == 0 && line.Spared(new[] { small, big, (2, 1) }, "new").Count == 1);
        any.Kept = small;
        Check("a pad kept is nobody else's, ahead or behind", line.Spared(new[] { small }, "big").Count == 0 && line.Spared(new[] { small }, "new").Count == 0 && line.Spared(new[] { small }, "any").Count == 1);
        there = false;
        Check("one that is gone is passed over", line.Spared(new[] { big }, "any").Count == 1 && line.PlaceOf("any") == 1);
    }

    // The ship under test has the computer on and the screen; the others only a radio
    private RadioDevice Ship(string sign, Vector3 at, bool tested)
    {
        var ship = new ShipBody { Name = sign, Spec = GD.Load<ShipSpec>("res://assets/ship/hulls/hull_fighter.tres"), Position = at };
        ship.AddChild(new ShipComputer { Name = "ShipComputer", PowerOnAtStart = tested });
        ship.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(5, 3, 10) } });
        if (tested)
        {
            ship.AddChild(_display);
            _ship = ship;
        }
        var radio = new RadioDevice { Name = "Radio", Callsign = sign };
        ship.AddChild(radio);
        AddChild(ship);
        return radio;
    }

    private string Comms() => _display.Text("COMMS");

    private async Task Key(DisplayKey key)
    {
        _display.PressKeyOn("COMMS", key);
        await Seconds(0.2);
    }

    private async Task Seconds(double seconds)
    {
        for (int i = 0; i < Math.Max(1, (int)Math.Round(seconds * Engine.PhysicsTicksPerSecond)); i++)
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
    }

    private async Task<bool> Until(Func<bool> done, double seconds)
    {
        for (int i = 0; i < seconds * Engine.PhysicsTicksPerSecond; i++)
        {
            if (done())
                return true;
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        }
        GD.Print(_ship.Computer.ScreenText());
        return false;
    }

    private void Check(string what, bool ok)
    {
        GD.Print((ok ? "ok   " : "FAIL ") + what);
        if (!ok)
            _failures++;
    }
}
