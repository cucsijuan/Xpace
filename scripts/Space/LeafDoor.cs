using System.Linq;
using Godot;
using Xpace.Ship;

namespace Xpace.Space;

/// <summary>
/// A hangar's leaves that swing out and up, as a gull wing: each first slides out of its frame along its model's +X
/// (<see cref="Out"/>), then turns about its hinge (the leaf's own origin, along its Z) until it stands out over the
/// mouth, going up a little meanwhile (<see cref="Lift"/>) so that it clears the roof. Its <see cref="MeshSlide.Open"/>
/// is a hangar's door as any other's.
///
/// On a ship the leaves are part of its hull: <see cref="Boxes"/> are their hitboxes, which go with them, so that ships
/// and rounds meet a leaf where it is, and the hull's boxes are taken again while they move.
/// </summary>
public partial class LeafDoor : MeshSlide
{
    /// <summary>How far the leaves slide out before they turn (m).</summary>
    [Export] public float Out = 1.6f;
    /// <summary>The part of the way they take to slide out.</summary>
    [Export(PropertyHint.Range, "0.01,0.9")] public float OutBy = 0.2f;
    /// <summary>How far they go up as they turn (m).</summary>
    [Export] public float Lift = 1.5f;
    [Export] public float Degrees = 90f;
    /// <summary>The leaves' hitboxes, one or more each: those whose name begins with the leaf's.</summary>
    [Export] public Node3D Boxes;

    private const int ReshapeEvery = 10;        // steps, while they move

    private (Node3D Leaf, Transform3D Shut, CollisionShape3D[] Boxes, Transform3D[] ShutBoxes)[] _leaves = [];
    private float _shaped = -1;
    private int _step;

    public override void _Ready()
    {
        base._Ready();
        var boxes = Boxes?.GetChildren().OfType<CollisionShape3D>().ToArray() ?? [];
        _leaves = Meshes.Select(name =>
        {
            var leaf = GetParent().FindChild(name, true, false) as Node3D;
            var own = boxes.Where(b => b.Name.ToString().StartsWith(name)).ToArray();
            return (leaf, leaf?.Transform ?? Transform3D.Identity, own, own.Select(b => b.Transform).ToArray());
        }).ToArray();
        Place();
    }

    /// <summary>Where a leaf is with the door open so far, in its own shut frame.</summary>
    public Transform3D Way(float open)
    {
        float slid = Mathf.Min(open / OutBy, 1) * Out;
        float t = Mathf.Max(open - OutBy, 0) / (1 - OutBy);
        float turn = Mathf.DegToRad(Degrees) * t * t * (3 - 2 * t);
        return new Transform3D(new Basis(Vector3.Back, turn), new Vector3(slid, Lift * (1 - Mathf.Cos(turn)), 0));
    }

    protected override void Place()
    {
        Transform3D way = Way(At);
        foreach (var (leaf, shut, boxes, shutBoxes) in _leaves)
        {
            if (leaf == null)
                continue;
            leaf.Transform = shut * way;
            // The boxes hang on the same model, through the frames between
            for (int i = 0; i < boxes.Length; i++)
            {
                Transform3D frame = Boxes.GlobalTransform.AffineInverse() * leaf.GetParent<Node3D>().GlobalTransform * shut;
                boxes[i].Transform = frame * way * frame.AffineInverse() * shutBoxes[i];
            }
        }
    }

    // The hull's boxes as the leaves are now: the ships' step is the physics one
    public override void _PhysicsProcess(double delta)
    {
        if (Boxes == null || At == _shaped || ++_step % ReshapeEvery != 0 && At != Open)
            return;
        _shaped = At;
        ShipBody.Of(this)?.Reshape();
    }
}
