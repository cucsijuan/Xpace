using Godot;
using Xpace.World;

namespace Xpace.Ship;

/// <summary>
/// An escape pod's bay in a hull (<see cref="ShipSpec.Pods"/>): which pod is in it, how many it takes, how long the crew
/// needs to get there and where it leaves the hull. A pod is a ship like any other (<see cref="ShipModel.Pod"/>).
/// </summary>
[GlobalClass]
public partial class PodBay : Resource
{
    /// <summary>Its id in the hull: its hatch inside has the same one (<see cref="Interiors.PodHatch"/>).</summary>
    [Export] public string Id = "pod";
    [Export] public ShipModel Pod;
    [Export] public int Seats = 2;
    /// <summary>The room it is in, for ships with an inside (empty: none in particular, the crew is by it).</summary>
    [Export] public string Room = "";
    /// <summary>From the hull giving way to the pod leaving, for someone at a post by it or in its room (s).</summary>
    [Export] public double ReachSeconds = 4;
    /// <summary>The same for someone in another room.</summary>
    [Export] public double FarSeconds = 14;
    /// <summary>Where the pod is when it is clear of the hull, in the ship's frame, and how fast its charge throws it that way (m/s).</summary>
    [Export] public Vector3 Launch = new(0, 8, 0);
    [Export] public float LaunchSpeed = 12;

    /// <summary>How long someone in <paramref name="room"/> takes to get away in it.</summary>
    public double SecondsFrom(string room) => string.IsNullOrEmpty(Room) || room == Room ? ReachSeconds : FarSeconds;
}
