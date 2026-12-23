using Godot;

namespace Xpace.World;

/// <summary>A place aboard a hull (<see cref="Xpace.Ship.ShipSpec.Posts"/>): its own id, and the post worked from it. Several may be of the same post.</summary>
[GlobalClass]
public partial class CrewPlace : Resource
{
    [Export] public string Id = "";
    [Export] public CrewPost Post;
}
