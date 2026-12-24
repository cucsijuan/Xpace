using Godot;

namespace Xpace.Interiors;

/// <summary>
/// One piece of the interior kit (a wall, a floor, a door; scenes/interiors/kit, made by tools/interiors/make_kit.py):
/// what it is for, and the grid it sits on. Its origin is the middle of its cell's floor, so it turns in place.
/// Dragged about in the editor it snaps to that grid (half cells, quarter turns) unless <see cref="Snap"/> is off.
/// </summary>
[Tool]
public partial class KitModule : Node3D
{
    /// <summary>The Synty pack it comes from: space (clean decks, 5 m cells), horror and generic (service areas, 2.5 m).</summary>
    [Export] public string Kit = "";

    /// <summary>What it is for: wall, floor, ceiling, door, window, corner, pillar, arch, pipes, furniture, bridge, lift...</summary>
    [Export] public string Function = "";

    /// <summary>The side of its cell (m); 0: it goes anywhere.</summary>
    [Export] public float Cell = 5;

    /// <summary>In the editor, keep it on the grid of its parent.</summary>
    [Export] public bool Snap = true;

    private bool _snapping;

    public override void _Ready() => SetNotifyLocalTransform(Engine.IsEditorHint());

    public override void _Notification(int what)
    {
        if (what != NotificationLocalTransformChanged || !Engine.IsEditorHint() || !Snap || Cell <= 0 || _snapping)
            return;
        // The root of its own scene stays where it is
        if (GetTree()?.EditedSceneRoot == this)
            return;
        Transform3D to = Snapped(Transform, Cell);
        if (to.IsEqualApprox(Transform))
            return;
        _snapping = true;
        Transform = to;
        _snapping = false;
    }

    /// <summary>A pose on the grid: half cells across, a storey's fifths up, quarter turns.</summary>
    public static Transform3D Snapped(Transform3D pose, float cell)
    {
        float half = cell / 2, turn = Mathf.Snapped(pose.Basis.GetEuler().Y, Mathf.Pi / 2);
        Vector3 at = pose.Origin;
        return new Transform3D(new Basis(Vector3.Up, turn),
                               new Vector3(Mathf.Snapped(at.X, half), Mathf.Snapped(at.Y, 0.5f), Mathf.Snapped(at.Z, half)));
    }
}
