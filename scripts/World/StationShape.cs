using System;
using System.Linq;
using Godot;
using Xpace.Space;

namespace Xpace.World;

/// <summary>
/// A shape stations come in, a .tres in assets/stations/shapes: the same hangars, places for modules and services in a hull
/// of its own, once for each size. Any owner can have any of them in any colours: a company builds in its own
/// (<see cref="Organisation.Shape"/>, <see cref="Organisation.Hull"/>), a pilot picks both.
/// </summary>
[GlobalClass]
public partial class StationShape : Resource
{
    [Export] public string Name = "";
    [Export(PropertyHint.MultilineText)] public string About = "";
    /// <summary>The small station in this shape, the one designers place (a scene).</summary>
    [Export(PropertyHint.File, "*.tscn")] public string Small = "";
    /// <summary>The scene of each <see cref="StationPlan"/> in this shape, by the plan's id. A plan that isn't here comes in one shape only, its own.</summary>
    [Export] public Godot.Collections.Dictionary<string, string> Plans = new();

    public string Id => _id ??= string.IsNullOrEmpty(ResourcePath) ? "" : ResourcePath.GetFile().GetBaseName();
    private string _id;

    public bool Has(StationPlan plan) => plan != null && Plans.TryGetValue(plan.Id, out string scene) && ResourceLoader.Exists(scene);

    /// <summary>The scene of a plan in this shape, or the plan's own.</summary>
    public static PackedScene SceneOf(StationPlan plan, string shape) =>
        Find(shape) is StationShape s && s.Has(plan) ? ResourceCache.Load<PackedScene>(s.Plans[plan.Id]) : plan?.Scene;

    public static StationShape Find(string id) => string.IsNullOrEmpty(id) ? null : BuildCatalog.Current.Shapes.FirstOrDefault(s => s?.Id == id);

    /// <summary>The shape a station's scene is (empty: none of them).</summary>
    public static string Of(Node station) =>
        BuildCatalog.Current.Shapes.FirstOrDefault(s => s != null && (s.Small == station.SceneFilePath || s.Plans.Values.Contains(station.SceneFilePath)))?.Id ?? "";

    /// <summary>
    /// The shape and the hull paint an owner builds in: a company's own; one born in play has one of each by its id, the
    /// same every time; a pilot goes on with what the station has until they pick (<paramref name="shape"/>, <paramref name="paint"/>).
    /// </summary>
    public static (string Shape, string Paint) StyleOf(string owner, StationBook.Station old, string shape = "", string paint = "")
    {
        BuildCatalog catalog = BuildCatalog.Current;
        if (Find(shape) == null)
            shape = "";
        if (!catalog.Hulls.Values.Any(h => h?.ResourcePath == paint))
            paint = "";
        if (Staff.IsPilot(owner))
            return (shape != "" ? shape : old?.Shape ?? "", paint != "" ? paint : old?.Paint ?? "");
        if (OrganisationCatalog.Find(owner) is Organisation company)
            return (company.Shape?.Id ?? old?.Shape ?? "", company.Hull?.ResourcePath ?? old?.Paint ?? "");
        uint hash = 2166136261;
        foreach (char c in owner ?? "")
            hash = (hash ^ c) * 16777619;
        return (catalog.Shapes.Length == 0 ? "" : catalog.Shapes[hash % (uint)catalog.Shapes.Length].Id,
            catalog.Hulls.Count == 0 ? "" : catalog.Hulls.Values.ElementAt((int)(hash / 97 % (uint)catalog.Hulls.Count)).ResourcePath);
    }
}
