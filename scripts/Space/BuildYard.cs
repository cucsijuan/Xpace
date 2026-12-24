using System.Linq;
using Godot;

namespace Xpace.Space;

/// <summary>
/// The yard at a station's place while a module is built there (scenes/stations/pieces/yard.tscn): its cage, and under
/// "Loads" what has come in of the materials, shown in order as they pile up.
/// </summary>
public partial class BuildYard : Node3D
{
    /// <summary>How many loads lie there now.</summary>
    public int Loads { get; private set; }

    public void Show(float share)
    {
        var loads = GetNode("Loads").GetChildren().OfType<Node3D>().ToList();
        Loads = share <= 0 ? 0 : Mathf.CeilToInt(share * loads.Count);
        for (int i = 0; i < loads.Count; i++)
            loads[i].Visible = i < Loads;
    }
}
