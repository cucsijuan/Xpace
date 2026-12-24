using System.Collections.Generic;
using Godot;
using Xpace.World;

namespace Xpace.Ship;

/// <summary>A hardpoint of a hull, as its exterior scene has it.</summary>
public sealed record HardpointPlace(string Name, int Size, MountKinds Accepts);

/// <summary>What is mounted on a ship's hardpoints: the hull's factory fitting, and what its pilot's record changed.</summary>
public static class Fittings
{
    /// <summary>The two sockets inside every ship: its computer's and its display card's. They are never empty.</summary>
    public const string Computer = "Computer", Display = "Display";
    public static readonly HardpointPlace[] Sockets = { new(Computer, 0, MountKinds.Computer), new(Display, 0, MountKinds.Display) };

    public static bool IsSocket(string place) => place is Computer or Display;

    private static readonly Dictionary<string, HardpointPlace[]> _places = new();

    /// <summary>
    /// A fitting from its key (<see cref="ShipBody.Fitted"/>: hardpoint=model path pairs), as another machine sends
    /// it: only models of pieces that ships are fitted with are taken (an empty key: nothing fitted).
    /// </summary>
    public static Dictionary<string, Resource> Parse(string key)
    {
        var fitted = new Dictionary<string, Resource>();
        foreach (string pair in (key ?? "").Split(';', System.StringSplitOptions.RemoveEmptyEntries))
        {
            int at = pair.IndexOf('=');
            if (at <= 0)
                continue;
            string path = pair[(at + 1)..];
            if ((path.StartsWith("res://assets/weapons/") || path.StartsWith("res://assets/ship/")) && ResourceLoader.Exists(path) && Xpace.World.ResourceCache.Load<Resource>(path) is Resource model && IsPiece(model))
                fitted[pair[..at]] = model;
        }
        return fitted;
    }

    /// <summary>A model that goes on a hardpoint (a laser, a turret, a pylon) or in a socket (a computer, a display card), not into a rack.</summary>
    public static bool IsPiece(Resource model) => model is LaserSpec or TurretSpec or PylonSpec or Xpace.Computer.ComputerSpec or DisplayCardSpec;

    /// <summary>
    /// A part a yard builds into a ship (an engine, a power plant, a radar), sold by its maker to yards: nobody buys one
    /// over a counter and carries it off. Fitting another afterwards is a yard's work too.
    /// </summary>
    public static bool IsBuiltIn(Resource model) => model is EngineSpec or ThrusterSpec or GeneratorSpec or PowerPlantSpec or ShieldSpec
        or SensorSpec or JammerSpec or ScannerSpec or InterdictorSpec or DispenserSpec;

    /// <summary>The hardpoints of <paramref name="hull"/>, read from its exterior scene (<see cref="ShipSpec.Exterior"/>; none without one).</summary>
    public static HardpointPlace[] Places(ShipSpec hull)
    {
        string key = hull?.Exterior?.ResourcePath ?? "";
        if (_places.TryGetValue(key, out HardpointPlace[] known))
            return known;
        var places = new List<HardpointPlace>();
        if (hull?.Exterior?.Instantiate() is Node outside)
        {
            foreach (Node n in outside.FindChildren("*", "", true, false))
                if (n is Hardpoint h)
                    places.Add(new HardpointPlace(h.Name, h.Size, h.Accepts));
            outside.Free();
        }
        return _places[key] = places.ToArray();
    }

    /// <summary>
    /// The model on each hardpoint (by its name) of a ship with <paramref name="hull"/>, as <paramref name="record"/>
    /// has it (null: as it came from the factory), and what is in its sockets. An empty hardpoint is not listed.
    /// </summary>
    public static Dictionary<string, Resource> Of(ShipSpec hull, ShipRecord record = null)
    {
        var fitted = new Dictionary<string, Resource>();
        if (hull?.Computer != null)
            fitted[Computer] = hull.Computer;
        if (hull?.DisplayCard != null)
            fitted[Display] = hull.DisplayCard;
        if (hull?.Fitting != null)
            foreach ((string place, Resource model) in hull.Fitting)
                if (model != null)
                    fitted[place] = model;
        if (record?.Fittings != null)
            foreach ((string place, string path) in record.Fittings)
            {
                fitted.Remove(place);
                if (!string.IsNullOrEmpty(path) && ResourceLoader.Exists(path) && Xpace.World.ResourceCache.Load<Resource>(path) is Resource model)
                    fitted[place] = model;
            }
        return fitted;
    }
}
