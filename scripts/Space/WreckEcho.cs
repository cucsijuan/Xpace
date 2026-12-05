using Godot;

namespace Xpace.Space;

/// <summary>
/// What a dead hull is to a radar: an echo as big as the hull's (m²), and nothing else: no motor, no heat, no wake.
/// A story's wreck carries one (<see cref="StorySites"/>); a ship that blows up leaves one behind while its wreck lasts
/// (<see cref="Keep"/>), on every machine.
/// </summary>
public partial class WreckEcho : Node3D, IRadarTarget
{
    /// <summary>The hull's echo, m² (the same as the ship's when it flew).</summary>
    [Export] public float RadarCrossSection { get; set; } = 20f;

    public ushort RadarId { get; private set; }
    public Vector3 Velocity => Vector3.Zero;
    public bool Alive => true;
    public void Paint() { }

    public override void _Ready()
    {
        RadarId = RadarIds.Next();
        AddToGroup("radar_targets");
    }

    /// <summary>A dead hull under <paramref name="hull"/> while <paramref name="dead"/>, as big as it was; none while it lives.</summary>
    public static void Keep(Node3D hull, ref WreckEcho echo, bool dead, float crossSection)
    {
        if (dead && (echo == null || !IsInstanceValid(echo)))
        {
            echo = new WreckEcho { Name = "WreckEcho", RadarCrossSection = crossSection };
            hull.AddChild(echo);
        }
        else if (!dead && echo != null)
        {
            if (IsInstanceValid(echo))
                echo.QueueFree();
            echo = null;
        }
    }
}
