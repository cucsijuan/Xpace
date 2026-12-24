using System.Linq;
using Godot;

namespace Xpace.Space;

/// <summary>
/// The outside of a ship that changed hulls: a player's, whose scene is made with one, in an escape pod. The scene's own
/// outside ("Exterior", "Hitboxes" and its plumes) is hidden and its boxes meet nothing while another hull's exterior
/// (<see cref="Ship.ShipSpec.Exterior"/>) takes its place. The same for the ship and for what other machines show of it.
/// </summary>
public static class HullShell
{
    /// <summary>Takes off <paramref name="old"/>, if any, and puts on <paramref name="exterior"/> (null: the scene's own again). The new shell, or null.</summary>
    public static Node3D Wear(Node3D ship, Node3D old, PackedScene exterior, bool seen)
    {
        if (old != null)
        {
            ship.RemoveChild(old);
            old.QueueFree();
        }
        bool shell = exterior != null;
        foreach (string part in new[] { "Exterior", "Hitboxes" })
            if (ship.GetNodeOrNull<Node3D>(part) is Node3D own)
            {
                own.Visible = !shell;
                foreach (CollisionShape3D shape in own.FindChildren("*", nameof(CollisionShape3D), true, false).OfType<CollisionShape3D>())
                    shape.Disabled = shell;
            }
        foreach (EnginePlume plume in ship.FindChildren("*", "", true, false).OfType<EnginePlume>())
            plume.Visible = !shell;
        if (!shell)
            return null;
        var made = exterior.Instantiate<Node3D>();
        made.Name = "Shell";
        made.Visible = seen;
        ship.AddChild(made);
        return made;
    }
}
