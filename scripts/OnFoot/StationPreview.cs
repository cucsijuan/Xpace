using System.Linq;
using Godot;
using Xpace.Space;

namespace Xpace.OnFoot;

/// <summary>
/// A picture of a station's scene, turning slowly, for a terminal: a world of its own with the scene's hull in it, painted,
/// and none of what makes it a station (radio, market, solids, lights).
/// </summary>
public partial class StationPreview : SubViewportContainer
{
    /// <summary>How fast it turns, degrees a second.</summary>
    [Export] public float TurnSpeed = 12;

    private SubViewport _view;
    private Node3D _hull;
    private Camera3D _camera;
    private (PackedScene Scene, Material Paint) _shown;

    public override void _Ready()
    {
        _view = GetNode<SubViewport>("View");
        _camera = GetNode<Camera3D>("View/Camera");
    }

    /// <summary>What is seen of it (null: nothing yet).</summary>
    public Node3D Hull => _hull;

    public void Show(PackedScene scene, Material paint)
    {
        if (_shown == (scene, paint))
            return;
        _shown = (scene, paint);
        float turn = _hull?.Rotation.Y ?? 0.4f;
        _hull?.QueueFree();
        _hull = null;
        if (scene?.Instantiate() is not Node3D station)
            return;
        Strip(station);
        PaintTheme.Repaint(station, paint);
        _hull = station;
        _view.AddChild(station);
        // As near as the whole of it can be seen from
        Aabb box = Bounds(station, Transform3D.Identity) ?? new Aabb(Vector3.Zero, Vector3.One * 100);
        float reach = new Vector2(Mathf.Max(Mathf.Abs(box.Position.X), Mathf.Abs(box.End.X)), Mathf.Max(Mathf.Abs(box.Position.Z), Mathf.Abs(box.End.Z))).Length();
        float half = Mathf.Max(box.Size.Y / 2, reach * 0.75f), away = half / Mathf.Tan(Mathf.DegToRad(_camera.Fov / 2)) + reach * 0.4f;
        Vector3 middle = Vector3.Up * (box.Position.Y + box.Size.Y / 2);
        _camera.LookAtFromPosition(middle + new Vector3(0, away * 0.28f, away), middle);
        station.Rotation = new Vector3(0, turn, 0);
    }

    public override void _Process(double delta)
    {
        if (_hull != null && IsVisibleInTree())
            _hull.RotateY(Mathf.DegToRad(TurnSpeed) * (float)delta);
    }

    // Only its shapes and their paint stay. Before it goes into the tree, so nothing of it starts
    private static void Strip(Node node)
    {
        foreach (Node child in node.GetChildren())
        {
            bool paint = child is PaintTheme or ModelPaint or SmoothNormals or ModelMeshes;
            if (!paint && (child.GetScript().VariantType != Variant.Type.Nil || child is not Node3D || child is Light3D or GpuParticles3D or CollisionShape3D))
            {
                node.RemoveChild(child);
                child.Free();
            }
            else
                Strip(child);
        }
    }

    private static Aabb? Bounds(Node3D node, Transform3D at)
    {
        Aabb? all = node is MeshInstance3D { Mesh: Mesh mesh } ? at * mesh.GetAabb() : null;
        foreach (Node3D child in node.GetChildren().OfType<Node3D>())
            if (Bounds(child, at * child.Transform) is Aabb box)
                all = all?.Merge(box) ?? box;
        return all;
    }
}
