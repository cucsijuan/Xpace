using Godot;
using Xpace.Cockpit;
using Xpace.Interiors;
using Xpace.Menu;
using Xpace.Ship;
using Xpace.Space;

namespace Xpace.OnFoot;

/// <summary>
/// The pilot's seat in a ship: while the ship is docked on a landing pad (<see cref="LandingPad.PadState.Docked"/>),
/// Leave the seat (Backspace) stands the pilot up and out beside the ship as a <see cref="Walker"/>, in the hangar's frame,
/// with the pilot's own view and controls stopped (<see cref="Pilot.Stand"/>). Back at the ship's side, Use (E)
/// boards it again. The ship stays on the pad meanwhile, its computer running.
///
/// A seat inside a ship one can walk in (its interior has it: a bridge's captain's seat) works the same, but the pilot
/// can get up at any time, onto the deck beside it, and the ship goes on as they left it. It starts empty: whoever is
/// on foot at it sits down, their body in the seat for the others to see.
/// </summary>
public partial class ShipSeat : Node, IWalkerUse
{
    [Export] public Pilot Pilot;
    [Export] public PackedScene WalkerScene;
    /// <summary>Where the pilot steps out; none: on the pad in front of the nose, a little to its left.</summary>
    [Export] public Node3D Exit;
    /// <summary>Shown only while the pilot is in the seat (the cockpit's inside).</summary>
    [Export] public Node3D[] Inside = System.Array.Empty<Node3D>();
    /// <summary>Shown only while the pilot is out (the hull's outside, which would hide the view from the seat).</summary>
    [Export] public Node3D[] Outside = System.Array.Empty<Node3D>();
    /// <summary>How near the exit a walker must be to board (m).</summary>
    [Export] public float BoardDistance = 2.5f;
    /// <summary>In an interior: where the pilot's body sits (its origin on the floor, facing its -Z).</summary>
    [Export] public Node3D Place;
    /// <summary>The post it is (<c>ShipSpec.Posts</c>), for the crew's records: who sits here is at it.</summary>
    [Export] public string Post = "pilot";
    /// <summary>What sitting down in it is called, for whoever stands at it.</summary>
    [Export] public string Prompt = "sit at the controls";

    /// <summary>The interior it is in, or null (a cockpit).</summary>
    public ShipInterior Interior { get; private set; }

    /// <summary>The player on this machine is in it.</summary>
    public bool Taken => Pilot?.Seated == true;

    /// <summary>The pilot out of the seat (in an interior: whoever sits in it), or null.</summary>
    public Walker Walker { get; private set; }

    private ShipBody _ship;

    public override void _Ready()
    {
        OnFootInput.Register();
        AddToGroup(Walker.UsesGroup);
        _ship = ShipBody.Of(this);
        Interior = ShipInterior.Of(this);
        if (Interior != null)
        {
            Pilot.Stand();                      // nobody in it yet
            ShowSeated(false);
        }
        else
            ShowSeated(true);
    }

    private void ShowSeated(bool seated)
    {
        foreach (Node3D n in Inside)
            if (n != null)
                n.Visible = seated;
        foreach (Node3D n in Outside)
            if (n != null)
                n.Visible = !seated;
        if (Interior == null && _ship != null)
            _ship.ShellSeen = !seated;
    }

    private LandingPad DockedPad =>
        _ship?.Holder is LandingPad { State: LandingPad.PadState.Docked } pad ? pad : null;

    public override void _UnhandledInput(InputEvent e)
    {
        if (Pilot == null || !Pilot.Seated || Pilot.Typing || GameMenu.IsOpen)
            return;
        if (Interior != null)
        {
            if (e.IsActionPressed(OnFootInput.LeaveSeat, false, true))
            {
                GetViewport().SetInputAsHandled();
                GetUp();
            }
            return;
        }
        if (Walker != null)
            return;
        if (e.IsActionPressed(OnFootInput.LeaveSeat, false, true) && DockedPad is LandingPad pad)
        {
            GetViewport().SetInputAsHandled();
            Leave(pad);
        }
    }

    public override void _Process(double delta)
    {
        if (Pilot == null)
            return;
        if (Interior != null)
        {
            Pilot.Hint = Pilot.Seated ? $"{Interior.Alarm}{(Interior.Alarm != "" ? "    " : "")}{Key(OnFootInput.LeaveSeat)}: leave the seat" : "";
            return;
        }
        if (Walker == null)
        {
            Pilot.Hint = Pilot.Seated && DockedPad != null ? $"DOCKED    {Key(OnFootInput.LeaveSeat)}: leave the seat" : "";
            return;
        }
        if (!IsInstanceValid(Walker))
        {
            Walker = null;
            ShowSeated(true);
            Pilot.Sit();
        }
    }

    public string Offer(Walker walker) =>
        walker.GlobalPosition.DistanceTo(ExitPoint) >= BoardDistance ? null
        : Interior != null ? (Free ? Prompt : null)
        : walker == Walker ? "board the ship" : null;

    public void Use(Walker walker)
    {
        if (Interior == null)
            Board();
        else if (Free)
            SitDown(walker);
    }

    // The ship is flown by the machine it is on (the other posts are anyone's), and nobody else sits here
    private bool Free => Pilot != null && !Pilot.Seated && _ship?.Wrecked == false && !(Pilot.Flies && Net.NetBody.IsPuppet(_ship)) &&
                         _ship.People?.FreeForMe(Post) != false;

    /// <summary>Somebody took the seat here, or got up (the post's place, taken).</summary>
    public event System.Action<ShipSeat, bool> Changed;

    /// <summary>In an interior: sits down at the controls; none on foot, the player starts there (their walker is made when they get up).</summary>
    public void SitDown(Walker walker)
    {
        Walker = walker;
        walker?.Sit(Place ?? Exit, visible: false);         // the view is from its eyes
        ShowSeated(true);
        Pilot.Sit();
        Changed?.Invoke(this, true);
    }

    /// <summary>In an interior: gets up, onto the deck beside the seat.</summary>
    public void GetUp()
    {
        if (Interior == null || !Pilot.Seated)
            return;
        Pilot.Stand();
        ShowSeated(false);
        Transform3D at = Interior.Root.GlobalTransform.AffineInverse() * Exit.GlobalTransform;
        if (Walker != null && IsInstanceValid(Walker))
            Walker.Rise(at);
        else
        {
            Walker = WalkerScene.Instantiate<Walker>();
            Interior.Root.AddChild(Walker);
            Walker.MoveTo(Interior.Root, at);
        }
        Walker = null;
        Changed?.Invoke(this, false);
    }

    /// <summary>Where the pilot steps out, in the scene.</summary>
    public Vector3 ExitPoint
    {
        get
        {
            if (Exit != null)
                return Exit.GlobalPosition;
            Aabb bounds = _ship.Bounds;
            return _ship.ToGlobal(new Vector3(-1.5f, bounds.Position.Y + 0.2f, bounds.Position.Z - 1.5f));
        }
    }

    /// <summary>Out of the seat, onto the pad beside the ship.</summary>
    public void Leave(LandingPad pad)
    {
        if (WalkerScene == null || Walker != null)
            return;
        Node3D ground = pad.GetParentOrNull<Node3D>() ?? pad;
        Walker = WalkerScene.Instantiate<Walker>();
        ground.AddChild(Walker);
        Walker.GlobalPosition = ExitPoint;
        // Looking along the ship, as the pilot did
        Vector3 ahead = Walker.GlobalBasis.Inverse() * -_ship.GlobalBasis.Z;
        Walker.LookYaw = Mathf.Atan2(-ahead.X, -ahead.Z);
        Pilot.Stand();
        ShowSeated(false);
        Walker.TakeControl();
    }

    /// <summary>Back in the seat, from beside the ship.</summary>
    public void Board()
    {
        if (Walker == null || Walker.GlobalPosition.DistanceTo(ExitPoint) >= BoardDistance)
            return;
        Walker.QueueFree();
        Walker = null;
        ShowSeated(true);
        Pilot.Sit();
    }

    private static string Key(string action) => GameSettings.Describe(GameSettings.Binding(action));
}
