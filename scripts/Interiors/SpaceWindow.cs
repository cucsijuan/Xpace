using System.Collections.Generic;
using Godot;

namespace Xpace.Interiors;

/// <summary>
/// Marks a glass of a ship's interior that looks out into space: a child of the model with the glass, which
/// <see cref="Mesh"/> names. While nobody can see one the sector outside is not drawn (<see cref="ShipInterior"/>).
/// Glass between rooms is not one.
/// </summary>
public partial class SpaceWindow : Node3D
{
    public const string Group = "space_windows";

    [Export] public string Mesh = "";
    /// <summary>How many points of the glass are looked for (more: a sliver of window round a corner is not missed).</summary>
    [Export] public int Points = 32;

    private Vector3[] _points = System.Array.Empty<Vector3>();

    public override void _Ready()
    {
        AddToGroup(Group);
        if (GetParent()?.FindChild(Mesh, true, false) is not MeshInstance3D { Mesh: not null } glass)
        {
            GD.PushWarning($"{GetPath()}: no glass '{Mesh}'");
            return;
        }
        Vector3[] faces = glass.Mesh.GetFaces();
        var points = new List<Vector3>();
        int step = Mathf.Max(faces.Length / 3 / Mathf.Max(Points, 1), 1);
        for (int i = 0; i + 2 < faces.Length; i += 3 * step)
        {
            points.Add(glass.GlobalTransform * ((faces[i] + faces[i + 1] + faces[i + 2]) / 3));
            points.Add(glass.GlobalTransform * faces[i]);
        }
        _points = points.ToArray();             // the interior stands still in its own world
    }

    /// <summary>An eye sees some of it, with nothing solid in the way.</summary>
    public bool Seen(Camera3D eye, PhysicsDirectSpaceState3D space)
    {
        Vector3 from = eye.GlobalPosition;
        foreach (Vector3 p in _points)
        {
            if (!eye.IsPositionInFrustum(p))
                continue;
            Vector3 way = p - from;
            float far = way.Length();
            if (far < 0.5f)
                return true;
            // Stop short: the glass itself is solid to walkers
            var ray = PhysicsRayQueryParameters3D.Create(from, p - way / far * Mathf.Min(0.35f, far / 2), OnFoot.WalkSurface.Layer);
            if (space.IntersectRay(ray).Count == 0)
                return true;
        }
        return false;
    }
}
