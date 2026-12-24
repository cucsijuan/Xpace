using System;
using Godot;

namespace Xpace.Interiors;

/// <summary>
/// A room of a ship's interior: which one it is (<see cref="Id"/>), what it is for (<see cref="Kind"/>), and the box it
/// fills (<see cref="Box"/>, its own frame). Its modules go below it, and so will its equipment, at the markers below
/// its child named <see cref="PlacesNode"/>. The crew's records know people by it (who is in which room).
/// </summary>
public partial class Compartment : Node3D
{
    public const string PlacesNode = "Places";

    [Export] public string Id = "";
    [Export] public string Title = "";
    /// <summary>What it is for: bridge, corridor, engineering, quarters, galley, mess, pods, medbay, lift, computer, hangar.</summary>
    [Export] public string Kind = "";
    [Export] public Aabb Box = new(new Vector3(-2.5f, -0.5f, -2.5f), new Vector3(5, 4.5f, 5));

    /// <summary>Where equipment can go in it.</summary>
    public Marker3D[] Places => GetNodeOrNull(PlacesNode) is Node places
        ? System.Linq.Enumerable.ToArray(System.Linq.Enumerable.OfType<Marker3D>(places.GetChildren())) : Array.Empty<Marker3D>();

    /// <summary>A point of the interior (its frame) is in this room.</summary>
    public bool Holds(Vector3 point) => Box.HasPoint(Transform.AffineInverse() * point);
}
