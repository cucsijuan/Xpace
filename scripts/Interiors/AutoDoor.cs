using Godot;
using Xpace.Space;

namespace Xpace.Interiors;

/// <summary>
/// A door that opens by itself for whoever comes near (anyone on foot, of any machine: the group
/// <see cref="PeopleGroup"/>) and shuts behind them. It slides the leaves of the model it is under, as any
/// <see cref="MeshSlide"/>. A <see cref="Locked"/> one stays shut.
/// </summary>
public partial class AutoDoor : MeshSlide
{
    public const string PeopleGroup = "people";

    /// <summary>How near someone has to be to open it (m, from the middle of its leaves).</summary>
    [Export] public float Range = 2.6f;
    [Export] public bool Locked;

    private const int LookEvery = 6;            // steps between looks
    private Node3D _model;
    private Vector3 _middle;
    private int _step;

    public override void _Ready()
    {
        base._Ready();
        _model = GetParent() as Node3D;
        int leaves = 0;
        foreach (string name in Meshes)
            if (_model?.FindChild(name, true, false) is MeshInstance3D { Mesh: not null } leaf)
            {
                _middle += InModel(leaf) * leaf.Mesh.GetAabb().GetCenter();
                leaves++;
            }
        if (leaves > 0)
            _middle /= leaves;
        _middle -= Travels.Length == 0 ? Travel * Open : Vector3.Zero;
        _step = (int)(GetInstanceId() % LookEvery);
    }

    private Transform3D InModel(Node3D node)
    {
        Transform3D at = node.Transform;
        for (Node3D p = node.GetParent() as Node3D; p != null && p != _model; p = p.GetParent() as Node3D)
            at = p.Transform * at;
        return at;
    }

    public override void _PhysicsProcess(double delta)
    {
        if (++_step % LookEvery != 0 || _model == null)
            return;
        Open = !Locked && Near() ? 1 : 0;
    }

    private bool Near()
    {
        Vector3 at = _model.GlobalTransform * _middle;
        foreach (Node n in Sectors.InGroup(this, PeopleGroup))
            if (n is Node3D person && person.GlobalPosition.DistanceSquaredTo(at) < Range * Range + 1.5f)
                return true;
        return false;
    }
}
