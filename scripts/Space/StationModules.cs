using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Xpace.World;

namespace Xpace.Space;

/// <summary>
/// The outside of a station's production modules: a piece (<see cref="StationModule.Piece"/>) at each
/// <see cref="ModuleSlot"/> below it, for the modules the station has now. It follows the station's record on the
/// universe's owner, and what the owner sent on a guest.
/// </summary>
public partial class StationModules : Node3D
{
    /// <summary>How many pieces are up now.</summary>
    public int Shown => _shown.Count(s => s.Value.Piece != null);

    private readonly Dictionary<ModuleSlot, (string Module, Node3D Piece)> _shown = new();
    private StationRadio _radio;
    private BuildYard _yard;

    /// <summary>What stands at a place while something is built there.</summary>
    [Export(PropertyHint.File, "*.tscn")] public string YardScene = "res://scenes/stations/pieces/yard.tscn";
    /// <summary>The yard there is now (null: none).</summary>
    public BuildYard Yard => _yard;

    public IEnumerable<ModuleSlot> Slots => GetChildren().OfType<ModuleSlot>();

    public override void _EnterTree()
    {
        if (Universe.Current is Universe universe)
            universe.Fitted += OnFitted;
    }

    public override void _ExitTree()
    {
        if (Universe.Current is Universe universe)
            universe.Fitted -= OnFitted;
    }

    public override void _Ready()
    {
        _radio = GetParent().GetChildren().OfType<StationRadio>().FirstOrDefault();
        Refresh();
    }

    private void OnFitted(string station)
    {
        if (station == "" || station == _radio?.Id)
            Refresh();
    }

    private void Refresh()
    {
        IEnumerable<string> modules = Universe.Current?.ModulesOf(_radio?.Id)
            ?? GetParent().GetNodeOrNull<StationMarket>("Market")?.Modules.Where(m => m != null).Select(m => m.Id) ?? Array.Empty<string>();
        List<string> now = modules.ToList();
        Show(now);
        ShowYard(now.Count);
    }

    // What is being built, at the next place there is; a base goes up beside this one, and its materials lie there too
    private void ShowYard(int place)
    {
        WorksView works = Universe.Current?.WorksOf(_radio?.Id);
        ModuleSlot slot = works?.Yard == true ? Slots.ElementAtOrDefault(place) ?? Slots.LastOrDefault() : null;
        if (_yard != null && _yard.GetParent() != slot)
        {
            _yard.QueueFree();
            _yard = null;
        }
        if (slot == null)
            return;
        if (_yard == null)
            slot.AddChild(_yard = ResourceLoader.Load<PackedScene>(YardScene).Instantiate<BuildYard>());
        _yard.Show((float)works.Share);
    }

    /// <summary>Puts up the pieces of those modules, in the order of the places, and takes down any other.</summary>
    public void Show(IReadOnlyList<string> modules)
    {
        int n = 0;
        foreach (ModuleSlot slot in Slots)
        {
            string id = n < modules.Count ? modules[n] : "";
            n++;
            if (_shown.TryGetValue(slot, out (string Module, Node3D Piece) was))
            {
                if (was.Module == id)
                    continue;
                was.Piece?.QueueFree();
                _shown.Remove(slot);
            }
            if (id == "")
                continue;
            var piece = StationModule.Find(id)?.Piece?.Instantiate<Node3D>();
            if (piece != null)
                slot.AddChild(piece);
            _shown[slot] = (id, piece);
        }
    }
}
