using Godot;

namespace Xpace.Space;

/// <summary>
/// A place for a production module on a station (<see cref="Xpace.World.StationModule"/>), under its <see cref="StationModules"/>
/// node: the foot of the module's piece goes here, on the hull, and it reaches out along -Z. As many as a station's
/// scene has, so many modules it takes; they fill in the tree's order.
/// </summary>
[Tool]
[GlobalClass]
public partial class ModuleSlot : Marker3D
{
    public ModuleSlot() => GizmoExtents = 12;
}
