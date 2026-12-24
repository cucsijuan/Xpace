using System.Collections.Generic;
using System.Linq;
using Godot;
using Xpace.Ship;

namespace Xpace.World;

/// <summary>
/// A kind of working ship, a .tres in assets/ship/models: what it is built of, for the universe to reckon its voyages
/// by the real numbers, the scene that shows it, and how its crew works. A station's fleet is made of these
/// (<see cref="FleetLine"/>).
/// </summary>
[GlobalClass]
public partial class ShipModel : Resource
{
    [Export] public string Name = "";
    [Export] public ShipSpec Hull;
    [Export] public EngineSpec Engine;
    [Export] public GeneratorSpec Generator;
    /// <summary>The ship as it flies, when someone is there to see it.</summary>
    [Export] public PackedScene Scene;

    [ExportGroup("Building")]
    /// <summary>What a shipyard builds the hull of: its structure, plating and wiring. The rest is <see cref="Parts"/>.</summary>
    [Export] public Recipe Recipe;
    /// <summary>
    /// What else is aboard, as its scene has it: the power plant, the shield, the sensors, a jammer... The main engine, the
    /// generator and what the hull itself names (its thrusters, its dispenser, its computer) are not repeated here.
    /// </summary>
    [Export] public Xpace.Space.Outfit[] Equipment = System.Array.Empty<Xpace.Space.Outfit>();
    /// <summary>What the yard asks for its work, on top of the materials and the parts.</summary>
    [Export] public long BuildFee = 110_000;
    /// <summary>How long it takes on the slip, hours of universe time.</summary>
    [Export] public double BuildHours = 6;
    /// <summary>What one fetches used, of what a new one is worth.</summary>
    [Export(PropertyHint.Range, "0,1,0.05")] public double Resale = 0.7;

    /// <summary>
    /// The parts a yard buys from their makers to build one, those of its escape pods too. What goes on its hardpoints is
    /// the buyer's choice, and comes with the order.
    /// </summary>
    public System.Collections.Generic.IEnumerable<Xpace.Space.Outfit> Parts =>
        new Xpace.Space.Outfit[] { Engine, Generator, Hull?.Thrusters, Hull?.Dispenser, Hull?.Computer, Hull?.DisplayCard }.Concat(Equipment).Where(p => p != null)
            .Concat((Hull?.Pods ?? System.Array.Empty<Xpace.Ship.PodBay>()).Where(b => b?.Pod != null && b.Pod != this).SelectMany(b => b.Pod.Parts));

    /// <summary>The tonnes of each good a yard puts into one, its escape pods' too.</summary>
    public System.Collections.Generic.Dictionary<string, double> Materials
    {
        get
        {
            var all = new System.Collections.Generic.Dictionary<string, double>();
            foreach (Recipe recipe in (Hull?.Pods ?? System.Array.Empty<Xpace.Ship.PodBay>()).Select(b => b?.Pod?.Recipe).Prepend(Recipe).Where(r => r != null))
                foreach (RecipePart part in recipe.Inputs)
                    if (Recipe.IdOf(part?.Item) is string good)
                        all[good] = all.GetValueOrDefault(good) + part.Amount;
            return all;
        }
    }

    /// <summary>About what a new one is worth: the yard's work, its parts and its factory fitting at their makers' prices, and its materials at theirs.</summary>
    public long Worth => _worth ??= BuildFee + Parts.Sum(p => p.Price) + (Hull?.Fitting.Values.OfType<Xpace.Space.Outfit>().Sum(o => o.Price) ?? 0)
        + (long)Materials.Sum(m => m.Value * (GoodsCatalog.Find(m.Key)?.BasePrice ?? 0));
    private long? _worth;

    [ExportGroup("Crew")]
    /// <summary>The most of its owner's money a crew spends on fuel at a time: it needs the rest for what it came to do.</summary>
    [Export(PropertyHint.Range, "0,1,0.05")] public double FuelMoneyShare = 0.25;
    /// <summary>What it takes on top of what its way needs, of that.</summary>
    [Export(PropertyHint.Range, "0,1,0.05")] public double FuelMargin = 0.25;
    /// <summary>A voyage's time at the crew's hands: launch and door, spooling, approach, docking.</summary>
    [Export] public double HandlingSeconds = 240;
    /// <summary>How long it waits before looking again when nothing needs carrying.</summary>
    [Export] public double WaitSeconds = 600;
    /// <summary>It fetches a good its home uses when the stock is under this share of what the market wants.</summary>
    [Export(PropertyHint.Range, "0,1,0.05")] public double RestockBelow = 0.8;
    /// <summary>News of a market older than this is no use to its crew: they go and look (hours).</summary>
    [Export] public double NewsHours = 6;
    /// <summary>How near a way a ship lost counts as lost on that way (m).</summary>
    [Export] public float DangerMeters = 30000f;
    /// <summary>How long its crew takes to read an interdictor's frequency and set the generator to it (s): a beam that wanders faster than that gets through.</summary>
    [Export] public double CrewTuneSeconds = 2;
    /// <summary>It trades nothing: it goes with its owner's ships and fights who attacks them.</summary>
    [Export] public bool Escort;
    /// <summary>
    /// A scout: carries no cargo, goes to the stations its home trades with whose news its owner has least fresh, and brings
    /// what it saw home. Its fleet line's count is the most its owner runs; how many it does run depends on how long a round
    /// of those stations takes against how long news stays good (<see cref="NewsHours"/>).
    /// </summary>
    [Export] public bool Scout;
    /// <summary>An escape pod: it takes whoever is in it to a station, and there it is done with (<see cref="Escapes"/>).</summary>
    [Export] public bool Pod;
    /// <summary>
    /// A construction ship: its owner hires it out to whoever has something built (<see cref="Construction"/>). Too big for
    /// any pad, it lies beside the station.
    /// </summary>
    [Export] public bool Builder;
    /// <summary>What its owner asks for it an hour, on the way and at work, before their margin.</summary>
    [Export] public double HirePerHour = 2500;
    /// <summary>Its pilot fights back under attack; else it runs (see <see cref="Xpace.Space.CargoView"/>).</summary>
    [Export] public bool Fights;
    /// <summary>How far from a station it asks for a pad, and how soon it asks again one that won't have it, metres and seconds.</summary>
    [Export] public float AskAtMeters = 2000;
    [Export] public double AskEverySeconds = 30;
    /// <summary>How long after it is out of the hangar the station waits before it gives its pad to anyone, seconds.</summary>
    [Export] public double PadRestSeconds = 5;
    /// <summary>How long it waits on the pad, cleared to leave, for the door.</summary>
    [Export] public double DoorSeconds = 14;
    /// <summary>How fast it goes through a hangar, and over its pad, m/s.</summary>
    [Export] public float HangarSpeed = 15;
    [Export] public float PadSpeed = 3;
    /// <summary>The share of a seller's stock it may take in one go.</summary>
    [Export(PropertyHint.Range, "0,1,0.05")] public double TakeShare = 0.5;
}
