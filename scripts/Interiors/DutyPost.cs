using System.Collections.Generic;
using System.Linq;
using Godot;
using Xpace.OnFoot;
using Xpace.Ship;
using Xpace.Space;

namespace Xpace.Interiors;

/// <summary>
/// A post of a ship that has to be worked by someone: the docking operator's desk in its hangar. It is manned while one
/// of the crew is at it (<see cref="Crewed"/>) or while somebody on foot, a player of any machine, stands at it
/// (within <see cref="Reach"/> of this node, their place at the desk).
///
/// A hangar whose ship has a docking operator's post clears nobody in or out while it isn't manned
/// (<see cref="StationRadio.Manned"/>). Any machine sees the same people at it, so nothing more goes over the network.
/// </summary>
public partial class DutyPost : Node3D
{
    /// <summary>The post it is (<c>ShipSpec.Posts</c>).</summary>
    [Export] public string Post = DockingOperator;
    /// <summary>What it is called, for whoever stands at it.</summary>
    [Export] public string Title = "docking operator's desk";
    [Export] public float Reach = 1.1f;
    /// <summary>The body of the crew member at it, facing this node's -Z (none: nobody to be seen).</summary>
    [Export] public PackedScene Body;
    /// <summary>The clip the body holds ("sit"; empty: it stands).</summary>
    [Export] public string Pose = "";

    public const string DockingOperator = "docking_operator";

    /// <summary>One of the ship's crew works it now, as the ship's list says (<see cref="ShipCrew"/> keeps it).</summary>
    public bool Crewed
    {
        get => _crewed;
        set
        {
            _crewed = value;
            if (IsInsideTree())
                Show(value);
        }
    }

    private bool _crewed;
    private Node3D _figure;

    /// <summary>Someone is at it.</summary>
    public bool Manned => ShipBody.Of(this) is not { Wrecked: true } && (Crewed || People().Any());

    /// <summary>The players standing at it.</summary>
    public IEnumerable<Node3D> People()
    {
        Vector3 here = GlobalPosition;
        foreach (Node n in Sectors.InGroup(this, AutoDoor.PeopleGroup))
            if (n is Node3D person && person.GlobalPosition.DistanceSquaredTo(here) < Reach * Reach)
                yield return person;
    }

    public override void _Ready() => Show(Crewed);

    private void Show(bool on)
    {
        if (on && _figure == null && Body != null)
        {
            _figure = Body.Instantiate<Node3D>();
            AddChild(_figure);
            if (Pose != "" && _figure is GodotCharacters.Body body)
                body.Hold = Pose;
        }
        if (_figure != null)
            _figure.Visible = on;
    }

    /// <summary>The post of that name of the ship or station <paramref name="node"/> is part of, or null.</summary>
    public static DutyPost Of(Node root, string post) =>
        root?.FindChildren("*", "", true, false).OfType<DutyPost>().FirstOrDefault(p => p.Post == post);
}
