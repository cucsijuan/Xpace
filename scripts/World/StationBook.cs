using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Xpace.Space;

namespace Xpace.World;

/// <summary>
/// What every station and gate of the universe is, read from the sectors' scenes once, so that the universe can work
/// without them loaded: markets, factories, fleets, owners, and the sectors' ways. Plain data after that.
/// </summary>
public sealed class StationBook
{
    public sealed class Station
    {
        public string Id, Title, Sector, Owner;
        public Vector3 At;
        /// <summary>How far round it a passing ship keeps clear, metres.</summary>
        public float Radius;
        /// <summary>The material its hull is painted with, when it isn't the usual one (a path).</summary>
        public string Paint = "";
        /// <summary>The <see cref="StationShape"/> it is, by id (empty: none of them).</summary>
        public string Shape = "";
        public List<Pad> Pads = new();
        /// <summary>What it is with the modules it has now (<see cref="Fit"/>).</summary>
        public StationPlant Plant { get; private set; }
        public MarketGood[] Goods => Plant.Goods;
        public OutfitLine[] Outfits => Plant.Outfits;
        public FactoryLine[] Factories => Plant.Factories;
        public ShipModel[] Shipyard => Plant.Shipyard;
        public double Upkeep => Plant.Upkeep;
        public long Worth => Plant.Worth;
        public FleetLine[] Fleet;
        /// <summary>The modules it is set up with, and what it is without any.</summary>
        public StationModule[] Modules = Array.Empty<StationModule>();
        public StationPlant Bare;
        /// <summary>How many modules it has room for.</summary>
        public int Slots;
        private string _fitted;

        /// <summary>Reckons what it makes with those modules, and deals in with the materials of what is being built there, if they aren't the ones it has.</summary>
        public void Fit(IReadOnlyCollection<string> modules, MarketGood[] sites = null)
        {
            string fitted = string.Join(",", modules) + "|" + string.Join(",", (sites ?? Array.Empty<MarketGood>()).Select(g => $"{g.Good.Id}{g.Stock}"));
            if (fitted == _fitted)
                return;
            _fitted = fitted;
            Plant = Bare.With(modules.Select(StationModule.Find), sites);
        }
        /// <summary>Its registry (<see cref="Xpace.Space.StationRegistry"/>): the tonnes a copy gives, the bounty for being logged, how long until it is new again (none: max 0).</summary>
        public int RegistryMin, RegistryMax;
        public long RegistryBounty;
        public double RegistryFreshHours;
        /// <summary>How likely a crew working its terminal is traced (<see cref="Xpace.Space.StationRegistry.CrewTraceChance"/>), and what a false callsign found out costs.</summary>
        public double RegistryTraceChance;
        public long ForgeryBounty;
        /// <summary>The eyes at its hangars' mouths (<see cref="Xpace.Space.HangarWatch"/>).</summary>
        public List<Watch> Watches = new();
    }

    /// <summary>A hangar's watch: where it looks from and along (its -Z), how wide and how far it sees.</summary>
    public sealed class Watch
    {
        public Vector3 At, Look;
        public float Cos, Range;

        /// <summary>A ship there is in front of it, near enough to be seen.</summary>
        public bool Sees(Vector3 point)
        {
            Vector3 to = point - At;
            float range = to.Length();
            return range >= 1 && range <= Range && to.Dot(Look) >= Cos * range;
        }
    }

    /// <summary>A landing pad of a station, with the way to it from outside its hangar's door.</summary>
    public sealed class Pad
    {
        public int Dock, Number;
        public Transform3D Pose;
        public Vector3 Door, Inside;
        /// <summary>Its hangar's mouth (the dock's own place) and the dock's sideways and up.</summary>
        public Vector3 Mouth, Side, Up;
        public Vector2 Footprint;
        public float Height, Clearance, Lift;
    }

    public sealed class Gate
    {
        public string Id, Name, Sector, Leads, Exit, Owner;
        public Vector3 At;
        public long Toll;
        /// <summary>What its owner adds to the price on the head of someone who goes through without clearance.</summary>
        public long Unpaid;
        public double TransitSeconds;
    }

    /// <summary>A commercial beacon.</summary>
    public sealed class Beacon
    {
        public string Id, Sector;
        public Vector3 At;
        public int Reach;
        public float Heard;
        public double Relay;
    }

    public readonly List<Station> Stations = new();
    public readonly List<Gate> Gates = new();
    public readonly List<Beacon> Beacons = new();
    public readonly Dictionary<string, Voyage.Space> Space = new();

    public Station Find(string id) => Stations.FirstOrDefault(s => s.Id == id);

    private readonly Dictionary<string, HashSet<string>> _ores = new();

    /// <summary>A module can work in that sector: anywhere, or for a mine where the rocks hold what it digs.</summary>
    public bool Suits(StationModule module, string sector) =>
        !module.Mined || module.Lines.All(l => _ores.GetValueOrDefault(sector)?.Contains(Recipe.IdOf(l.Recipe?.Output)) == true);

    private readonly Dictionary<string, string> _sectorTitles = new();

    /// <summary>A sector's name as the map gives it.</summary>
    public string SectorTitle(string sector) => _sectorTitles.GetValueOrDefault(sector ?? "") is { Length: > 0 } title ? title : sector;

    public static StationBook Read(SectorMap map)
    {
        var book = new StationBook { CourierSeconds = map?.CourierSeconds ?? 0 };
        foreach (Sector sector in map?.Sectors ?? new Godot.Collections.Array<Sector>())
            if (sector != null)
            {
                book._sectorTitles[sector.Id] = sector.Title;
                book._ores[sector.Id] = sector.Ores.Where(g => g != null).Select(g => g.Id).ToHashSet();
            }
        foreach (Sector sector in map?.Sectors ?? new Godot.Collections.Array<Sector>())
            if (!string.IsNullOrEmpty(sector?.Scene) && Xpace.World.ResourceCache.Load<PackedScene>(sector.Scene)?.Instantiate() is Node root)
            {
                book.Add(sector.Id, root);
                root.Free();
            }
        return book;
    }

    /// <summary>What a sector's scene has, or a base built there in play.</summary>
    public void Add(string sector, Node root)
    {
        if (!Space.TryGetValue(sector, out Voyage.Space space))
            Space[sector] = space = new Voyage.Space();
        foreach (Node node in root.FindChildren("*", "", true, false))
        {
            if (node is MediumMass mass)
                space.Masses.Add((At(mass), mass.Reach));
            if (node is InterdictorBuoy interdictor)
                space.Beams.Add((At(interdictor), interdictor.Model));
            if (node is not StationRadio radio)
                continue;
            Node parent = radio.GetParent();
            Vector3 at = parent is Node3D place ? At(place) : At(radio);
            if (parent is CommercialBeacon beacon)
                Beacons.Add(new Beacon { Id = radio.Id, Sector = sector, At = at, Reach = beacon.ReachJumps, Heard = beacon.HeardMeters, Relay = beacon.RelaySeconds });
            if (radio.Laws is StationLaws laws && parent is not JumpGate)
                space.Limits.Add((at, laws.SpeedRadius, laws.SpeedLimit));
            if (radio.Laws != null)
                space.Zones.Add((at, radio.Laws.ZoneRadius));
            if (parent is JumpGate gate)
                Gates.Add(new Gate
                {
                    Id = radio.Id, Name = gate.Name, Sector = sector, Leads = gate.Destination, Exit = gate.ExitGate, At = at, Owner = radio.OwnedBy?.Id ?? "",
                    Toll = radio.Laws?.Toll ?? 0, TransitSeconds = gate.TransitSeconds, Unpaid = gate.GetNodeOrNull<Xpace.Space.StationSecurity>("Security")?.UnpaidTransitBounty ?? 0,
                });
            else if (parent.GetNodeOrNull<StationMarket>("Market") is StationMarket market)
            {
                Stations.Add(new Station
                {
                    Pads = PadsOf(parent), Radius = RadiusOf(parent, at), Paint = PaintTheme.HullPaint(parent), Shape = StationShape.Of(parent),
                    Id = radio.Id, Title = radio.ShownName, Sector = sector, At = at, Owner = radio.OwnedBy?.Id ?? "",
                    Fleet = market.Fleet, Modules = market.Modules.Where(m => m != null).ToArray(), Bare = StationPlant.Bare(market), Slots = parent.FindChildren("*", "", true, false).OfType<ModuleSlot>().Count(),
                    RegistryMin = parent.GetNodeOrNull<Xpace.Space.StationRegistry>("Registry")?.MinTonnes ?? 0,
                    RegistryMax = parent.GetNodeOrNull<Xpace.Space.StationRegistry>("Registry")?.MaxTonnes ?? 0,
                    RegistryBounty = parent.GetNodeOrNull<Xpace.Space.StationRegistry>("Registry")?.TheftBounty ?? 0,
                    RegistryFreshHours = parent.GetNodeOrNull<Xpace.Space.StationRegistry>("Registry")?.FreshHours ?? 0,
                    RegistryTraceChance = parent.GetNodeOrNull<Xpace.Space.StationRegistry>("Registry")?.CrewTraceChance ?? 0,
                    ForgeryBounty = parent.GetNodeOrNull<Xpace.Space.StationSecurity>("Security")?.ForgeryBounty ?? 0,
                    Watches = WatchesOf(parent),
                });
                Stations[^1].Fit(Stations[^1].Modules.Select(m => m.Id).ToList());
            }
        }
    }

    /// <summary>Every station as its record has it: the modules it was set up with, the first time.</summary>
    public void Fit(UniverseState state)
    {
        Bases.Add(state, this);
        foreach (Station station in Stations)
        {
            StationRecord record = state.Station(station.Id);
            record.Modules ??= station.Modules.Select(m => m.Id).ToList();
            station.Fit(record.Modules, Construction.Demand(state, station.Id));
        }
    }

    // Numbered as the station and its hangars number them when they start
    private static List<Pad> PadsOf(Node station)
    {
        var pads = new List<Pad>();
        List<HangarDock> docks = station.FindChildren("*", "", true, false).OfType<HangarDock>().ToList();
        for (int d = 0; d < docks.Count; d++)
        {
            HangarDock dock = docks[d];
            Transform3D pose = Pose(dock);
            List<LandingPad> here = (dock.GetParent() ?? dock).FindChildren("*", "", true, false).OfType<LandingPad>().ToList();
            int[] numbers = LandingPad.Numbers(here);
            for (int p = 0; p < here.Count; p++)
                pads.Add(new Pad
                {
                    Dock = dock.Number != 0 ? dock.Number : d + 1, Number = numbers[p], Pose = Pose(here[p]),
                    Door = pose * dock.Approach, Inside = pose * dock.Inside, Footprint = here[p].MaxFootprint, Height = here[p].MaxHeight,
                    Mouth = pose.Origin, Side = pose.Basis.X.Normalized(), Up = pose.Basis.Y.Normalized(),
                    Clearance = here[p].Clearance, Lift = here[p].LaunchHeight,
                });
        }
        return pads;
    }

    private static List<Watch> WatchesOf(Node station) =>
        station.FindChildren("*", "", true, false).OfType<Xpace.Space.HangarWatch>().Select(w =>
        {
            Transform3D pose = Pose(w);
            float reach = w.GetChildren().OfType<RadarEmitter>().FirstOrDefault()?.DetectRange ?? w.WatchRange;
            return new Watch { At = pose.Origin, Look = -pose.Basis.Z.Normalized(), Cos = Mathf.Cos(Mathf.DegToRad(w.ConeDegrees)), Range = Mathf.Min(w.WatchRange, reach) };
        }).ToList();

    public static float RadiusOf(Node station, Vector3 at)
    {
        float radius = 0;
        foreach (AvoidCapsule capsule in station.FindChildren("*", "", true, false).OfType<AvoidCapsule>())
            radius = Mathf.Max(radius, Pose(capsule).Origin.DistanceTo(at) + capsule.Radius + capsule.Height / 2);
        return radius;
    }

    // Out of the tree a node has no global position: its transforms up to the scene's root
    private static Vector3 At(Node3D node) => Pose(node).Origin;

    private static Transform3D Pose(Node3D node)
    {
        Transform3D t = node.Transform;
        for (Node up = node.GetParent(); up != null; up = up.GetParent())
            if (up is Node3D n)
                t = n.Transform * t;
        return t;
    }

    /// <summary>
    /// The gates a ship goes through between two sectors, in order (none: the same sector; null: no way): the shortest way
    /// across the sectors between, or with <paramref name="via"/> the shortest that goes through that sector ("!" before it: that doesn't).
    /// </summary>
    public List<Gate> Way(string from, string to, string via = "") =>
        string.IsNullOrEmpty(via) ? Ways(from, to).FirstOrDefault()
            : Ways(from, to).FirstOrDefault(w => via[0] == '!' ? w.All(g => g.Leads != via[1..]) : w.Any(g => g.Leads == via));

    /// <summary>Every way between two sectors that goes through none twice, the shortest across space first.</summary>
    public List<List<Gate>> Ways(string from, string to)
    {
        if (_gateWays.TryGetValue((from, to), out List<List<Gate>> known))
            return known;
        var found = new List<(List<Gate> Way, float Length)>();
        void Go(string here, Vector3? at, List<Gate> way, float length)
        {
            if (here == to)
            {
                found.Add((way, length));
                return;
            }
            foreach (Gate gate in Gates.Where(g => g.Sector == here && g.Leads != from && way.All(w => w.Leads != g.Leads)))
                Go(gate.Leads, Gates.FirstOrDefault(g => g.Sector == gate.Leads && g.Name == gate.Exit)?.At, way.Append(gate).ToList(), length + (at?.DistanceTo(gate.At) ?? 0));
        }
        Go(from ?? "", null, new List<Gate>(), 0);
        return _gateWays[(from, to)] = found.OrderBy(f => f.Length).ThenBy(f => f.Way.Count).Select(f => f.Way).ToList();
    }

    private readonly Dictionary<(string, string), List<List<Gate>>> _gateWays = new();

    /// <summary>
    /// The ways between two stations for a ship, the quickest first, by what <see cref="Way(string, string, string)"/> calls
    /// them: which gate is nearer to where it is and to where it goes counts, not only what lies between the gates.
    /// </summary>
    public IReadOnlyList<string> Choices(Station from, Station to, ShipModel model)
    {
        if (_choices.TryGetValue((from.Id, to.Id, model), out string[] known))
            return known;
        var named = new List<string>();
        var past = new HashSet<string>();
        foreach (List<Gate> way in Ways(from.Sector, to.Sector))
        {
            // One that only leaves sectors out has no sector to call it by: it is the one that goes round one of them
            named.Add(named.Count == 0 ? "" : way.Select(g => g.Leads).FirstOrDefault(s => !past.Contains(s)) ?? $"!{past.First(s => way.All(g => g.Leads != s))}");
            past.UnionWith(way.Select(g => g.Leads));
        }
        if (named.Count == 0)
            named.Add("");
        return _choices[(from.Id, to.Id, model)] = named.Count < 2 ? named.ToArray() : named.OrderBy(v => Seconds(from, to, model, 0, v)).ToArray();
    }

    private readonly Dictionary<(string, string, ShipModel), string[]> _choices = new();

    /// <summary>How long a message takes through a gate no beacon stands by (<see cref="SectorMap.CourierSeconds"/>).</summary>
    public double CourierSeconds { get; private set; }

    /// <summary>The time a radio message takes between two sectors: none within one, through each gate on the way what a beacon beside it (at either end) takes, or a courier. Below 0: there is no way.</summary>
    public double MailSeconds(string from, string to)
    {
        if (from == to || string.IsNullOrEmpty(from) || string.IsNullOrEmpty(to))
            return 0;
        if (_mail.TryGetValue((from, to), out double known))
            return known;
        return _mail[(from, to)] = Ways(from, to).Select(w => (double?)w.Sum(g => Relays(g).Select(b => b.Relay).DefaultIfEmpty(CourierSeconds).Min())).Min() ?? -1;
    }

    private readonly Dictionary<(string, string), double> _mail = new();

    /// <summary>The beacons that relay through a gate: those by it, or by the one it comes out at.</summary>
    public IEnumerable<Beacon> Relays(Gate gate) => Beacons.Where(b =>
        b.Sector == gate.Sector && b.At.DistanceTo(gate.At) <= b.Heard ||
        b.Sector == gate.Leads && Gates.Any(g => g.Sector == gate.Leads && g.Name == gate.Exit && b.At.DistanceTo(g.At) <= b.Heard));

    /// <summary>Those legs pass within reach of a fixed interdictor.</summary>
    public bool Beset(List<Leg> legs) => legs.Any(l => Space[l.Sector].Beams.Any(b =>
        b.Spec.Density(Geometry3D.GetClosestPointToSegment(b.At, l.From, l.To).DistanceSquaredTo(b.At)) > 0));

    /// <summary>The stations a beacon reports.</summary>
    public IEnumerable<Station> ReportedBy(Beacon beacon) => Stations.Where(s => Ways(beacon.Sector, s.Sector).Any(w => w.Count <= beacon.Reach));

    /// <summary>The beacons a ship on those legs flies past.</summary>
    public IEnumerable<Beacon> BeaconsOn(List<Leg> legs) =>
        Beacons.Where(b => legs.Any(l => l.Sector == b.Sector && Geometry3D.GetClosestPointToSegment(b.At, l.From, l.To).DistanceTo(b.At) <= b.Heard));

    /// <summary>One straight stretch of a voyage, inside a sector.</summary>
    public sealed class Leg
    {
        public string Sector;
        public Vector3 From, To;
        public double Seconds;
        /// <summary>In a gate's tunnel after it.</summary>
        public double Transit;
        /// <summary>The most it goes here (0: as fast as it can), and which way it faces (none: where it goes).</summary>
        public float Cap;
        public Vector3 Facing;
        /// <summary>Out in the open: it keeps clear of any station but this one.</summary>
        public bool Open;
        public string Own;

        private Voyage.Chart _chart;

        /// <summary>The leg reckoned step by step, once for as long as the ship weighs the same.</summary>
        internal Voyage.Chart ChartFor(float mass, Func<Voyage.Chart> make) => _chart?.Mass == mass ? _chart : _chart = make();
    }

    /// <summary>The pad of that dock and number, or null.</summary>
    public static Pad PadOf(Station station, int dock, int number) => station.Pads.FirstOrDefault(p => p.Dock == dock && p.Number == number);

    private readonly Dictionary<ShipModel, Aabb> _bounds = new();

    private Aabb BoundsOf(ShipModel model)
    {
        if (!_bounds.TryGetValue(model, out Aabb bounds))
        {
            // The same boxes the ship itself goes by, whatever its hull is made of
            if (model.Scene?.Instantiate() is Node3D ship)
            {
                bounds = Xpace.Net.Hitbox.Bounds(Xpace.Net.Hitbox.FromShapes(ship));
                ship.Free();
            }
            _bounds[model] = bounds;
        }
        return bounds;
    }

    /// <summary>The ship fits on the pad.</summary>
    public bool Fits(Pad pad, ShipModel model)
    {
        Vector3 size = BoundsOf(model).Size;
        return size.X <= pad.Footprint.X && size.Z <= pad.Footprint.Y && size.Y <= pad.Height;
    }

    /// <summary>Where the ship stands on the pad.</summary>
    public Vector3 Rest(Pad pad, ShipModel model) => pad.Pose * new Vector3(0, pad.Clearance - BoundsOf(model).Position.Y, 0);

    private static Vector3 Nose(Pad pad) => -pad.Pose.Basis.Z.Normalized();

    private Leg Stretch(string sector, Vector3 a, Vector3 b, ShipModel model, int tonnes, float cap = 0, double transit = 0, Vector3 facing = default)
    {
        float mass = model.Hull.Mass + tonnes * Xpace.Ship.CargoHold.KilogramsPerTonne;
        float thrust = model.Engine?.RatedThrust ?? model.Hull.MainThrust;
        return new Leg
        {
            Sector = sector, From = a, To = b, Transit = transit, Cap = cap, Facing = facing,
            Seconds = Voyage.Seconds(Space[sector], a, b, model.Hull, mass, model.Generator, thrust, cap),
        };
    }

    /// <summary>Where a ship coming from <paramref name="from"/> asks a station for a pad.</summary>
    public static Vector3 Contact(Station station, Vector3 from, ShipModel model) => station.At + (from - station.At).Normalized() * model.AskAtMeters;

    /// <summary>Where the ship with that berth lies beside a station: under it and out of the way of its hangars.</summary>
    public static Vector3 BerthOf(Station station, int berth)
    {
        float turn = berth * Mathf.Tau / BerthsInRing;
        int ring = Math.Max(0, berth - 1) / BerthsInRing;
        return station.At + new Vector3(Mathf.Cos(turn) * 0.7f, -0.7f, Mathf.Sin(turn) * 0.7f).Normalized() * (station.Radius * 1.5f + 250 + ring * RingMeters);
    }

    /// <summary>Berths round a station, and how much further out each ring of them is, metres.</summary>
    public const int BerthsInRing = 5;
    private const float RingMeters = 350;

    /// <summary>How long a ship leaving a pad takes to be out of the hangar and clear of its door, of its <see cref="Departure"/>: the wait for the door, up, across the hangar, and out.</summary>
    public static double OutSeconds(List<Leg> departure) => departure.Take(4).Sum(l => l.Seconds);

    /// <summary>
    /// From a pad to where it asks the next station for one: it waits for the door, lifts off, goes out of the hangar and
    /// across the gates on the way. With no pad (none was free where it started) it sets out from the station.
    /// </summary>
    public List<Leg> Departure(Station from, Pad pad, Station to, ShipModel model, int tonnes, out Vector3 contact, bool slipOut = false, int slipIn = 0, string via = "", int berth = 0)
    {
        var legs = new List<Leg>();
        Vector3 at = from.At;
        List<Gate> gates = Way(from.Sector, to.Sector, via) ?? new List<Gate>();
        if (pad != null)
        {
            Vector3 rest = Rest(pad, model), hover = rest + pad.Pose.Basis.Y.Normalized() * pad.Lift;
            // One that slipped in goes when the door is open already: it doesn't ask for it
            legs.Add(new Leg { Sector = from.Sector, From = rest, To = rest, Seconds = slipOut ? 0 : model.DoorSeconds, Facing = Nose(pad) });
            legs.Add(Stretch(from.Sector, rest, hover, model, tonnes, model.PadSpeed, 0, Nose(pad)));
            legs.Add(Stretch(from.Sector, hover, pad.Inside, model, tonnes, model.HangarSpeed));
            if (slipOut && (Slip(from, pad, gates.Count > 0 ? gates[0].At : to.At) ?? Slip(from, pad, null)) is Slipway way)
            {
                legs.Add(Stretch(from.Sector, pad.Inside, pad.Mouth, model, tonnes, model.HangarSpeed));
                legs.Add(Stretch(from.Sector, pad.Mouth, way.Front, model, tonnes, model.HangarSpeed));
                legs.Add(Stretch(from.Sector, way.Front, way.Hug, model, tonnes, model.HangarSpeed));
                legs.Add(Stretch(from.Sector, way.Hug, way.Lurk, model, tonnes, model.HangarSpeed * HugPace));
                at = way.Lurk;
            }
            else
            {
                legs.Add(Stretch(from.Sector, pad.Inside, pad.Door, model, tonnes, model.HangarSpeed));
                at = pad.Door;
                if (berth > 0 && to == from)            // to lie beside the same station: straight out first, clear of its hull
                {
                    at += (pad.Door - pad.Inside).Normalized() * from.Radius;
                    legs.Add(Stretch(from.Sector, pad.Door, at, model, tonnes));
                }
            }
        }
        string sector = from.Sector;
        foreach (Gate gate in gates)
        {
            legs.Add(Stretch(sector, at, gate.At, model, tonnes, 0, gate.TransitSeconds));
            legs[^1].Open = true;
            legs[^1].Own = from.Id;
            sector = gate.Leads;
            at = Gates.FirstOrDefault(g => g.Sector == sector && g.Name == gate.Exit)?.At ?? Vector3.Zero;
        }
        // Unseen if it can be; if no way from here is, by the way that is unseen near the hangar (the watches may see it come)
        if (slipIn > 0 && to.Pads.FirstOrDefault(p => p.Dock == slipIn) is Pad door && (Slip(to, door, at) ?? Slip(to, door, null)) is Slipway into)
        {
            // Unseen, from beyond its watches' reach to beside the mouth, where it waits for the door
            legs.Add(Stretch(sector, at, into.Lurk, model, tonnes));
            legs[^1].Open = true;
            legs[^1].Own = to.Id;
            legs.Add(Stretch(sector, into.Lurk, into.Hug, model, tonnes, model.HangarSpeed * HugPace));
            contact = into.Hug;
            return legs;
        }
        contact = berth > 0 ? BerthOf(to, berth) : Contact(to, at, model);
        legs.Add(Stretch(sector, at, contact, model, tonnes));
        legs[^1].Open = true;
        legs[^1].Own = from.Id;
        return legs;
    }

    /// <summary>From beside a hangar's mouth, where it waited for the door, to its pad: across the mouth and down, unseen.</summary>
    public List<Leg> SlipLanding(Station to, Pad pad, Vector3 hug, ShipModel model, int tonnes)
    {
        Vector3 rest = Rest(pad, model), hover = rest + pad.Pose.Basis.Y.Normalized() * pad.Lift;
        Vector3 front = pad.Mouth + (pad.Door - pad.Inside).Normalized() * HullClearance;
        return new List<Leg>
        {
            Stretch(to.Sector, hug, front, model, tonnes, model.HangarSpeed),
            Stretch(to.Sector, front, pad.Mouth, model, tonnes, model.HangarSpeed),
            Stretch(to.Sector, pad.Mouth, pad.Inside, model, tonnes, model.HangarSpeed),
            Stretch(to.Sector, pad.Inside, hover, model, tonnes, model.HangarSpeed),
            Stretch(to.Sector, hover, rest, model, tonnes, model.PadSpeed, 0, Nose(pad)),
        };
    }

    // ---------- unseen ----------

    /// <summary>
    /// A way past a hangar's watches, in or out (<see cref="Slip"/>): out beyond every watch's reach (<see cref="Lurk"/>)
    /// and beside the mouth along the hull (<see cref="Hug"/>).
    /// </summary>
    public readonly record struct Slipway(Vector3 Lurk, Vector3 Hug, Vector3 Front);

    /// <summary>How far beside the mouth a ship waits for the door, metres, and how much faster than in the hangar it goes along the hull.</summary>
    public const float HugMeters = 60, HugPace = 3;

    /// <summary>How far out from the hull it keeps going along it, metres.</summary>
    public const float HullClearance = 10;

    /// <summary>Every so many metres the watches are asked about a line.</summary>
    public const float LookStep = 10;

    /// <summary>
    /// The way into (or out of) the hangar of that pad that none of the station's watches sees, between it and
    /// <paramref name="outside"/>: along the hull (<see cref="HullClearance"/> out from it) from beside the mouth to
    /// just in front of it and in, where its own watch, above the mouth, doesn't look; the rest goes sideways or up and
    /// down along the hull far enough to be beyond every watch, and from there in a straight line. Null: every such way passes in front of a watch. What a watch sees is what <see cref="Watch.Sees"/>
    /// says, nothing in between (a ship may yet be hidden by the station itself, or too small or cold to be seen).
    /// </summary>
    public static Slipway? Slip(Station station, Pad pad, Vector3? outside)
    {
        float far = station.Watches.Count == 0 ? HugMeters * 2 : station.Watches.Max(w => w.Range + w.At.DistanceTo(pad.Mouth)) + 300;
        foreach (float tilt in new[] { 0f, 30f, -30f, 60f, -60f })
            foreach (float side in new[] { 1f, -1f })
            {
                float angle = Mathf.DegToRad(tilt);
                Vector3 along = (pad.Side * side * Mathf.Cos(angle) + pad.Up * Mathf.Sin(angle)).Normalized();
                Vector3 off = (pad.Door - pad.Inside).Normalized() * HullClearance;
                Vector3 front = pad.Mouth + off, hug = front + along * HugMeters, lurk = front + along * far;
                if (Unseen(station, (outside ?? lurk, lurk), (lurk, hug), (hug, front), (front, pad.Mouth), (pad.Mouth, pad.Inside)))
                    return new Slipway(lurk, hug, front);
            }
        return null;
    }

    /// <summary>None of the station's watches sees any point of those lines.</summary>
    public static bool Unseen(Station station, params (Vector3 A, Vector3 B)[] lines)
    {
        foreach (Watch watch in station.Watches)
            foreach ((Vector3 a, Vector3 b) in lines)
            {
                // Only the part of the line within the watch's reach
                Vector3 d = b - a;
                float length2 = d.LengthSquared(), t0 = length2 > 0 ? Mathf.Clamp((watch.At - a).Dot(d) / length2, 0, 1) : 0;
                float off2 = (a + d * t0).DistanceSquaredTo(watch.At);
                if (off2 > watch.Range * watch.Range)
                    continue;
                float half = length2 > 0 ? Mathf.Sqrt(watch.Range * watch.Range - off2) / Mathf.Sqrt(length2) : 0;
                float from = Mathf.Max(0, t0 - half), to = Mathf.Min(1, t0 + half);
                int steps = Math.Max(1, (int)((to - from) * Mathf.Sqrt(length2) / LookStep));
                for (int i = 0; i <= steps; i++)
                    if (watch.Sees(a + d * Mathf.Lerp(from, to, i / (float)steps)))
                        return false;
            }
        return true;
    }

    /// <summary>From where it asked to its pad: to the door, into the hangar, over the pad, and down.</summary>
    public List<Leg> Landing(Station to, Pad pad, Vector3 contact, ShipModel model, int tonnes)
    {
        Vector3 rest = Rest(pad, model), hover = rest + pad.Pose.Basis.Y.Normalized() * pad.Lift;
        return new List<Leg>
        {
            Stretch(to.Sector, contact, pad.Door, model, tonnes),
            Stretch(to.Sector, pad.Door, pad.Inside, model, tonnes, model.HangarSpeed),
            Stretch(to.Sector, pad.Inside, hover, model, tonnes, model.HangarSpeed),
            Stretch(to.Sector, hover, rest, model, tonnes, model.PadSpeed, 0, Nose(pad)),
        };
    }

    /// <summary>
    /// How long a voyage between two stations takes this ship with so many tonnes aboard, pad to pad, with the crew's
    /// handling: by the quickest way, or by the one asked for (<see cref="Choices"/>).
    /// </summary>
    public double Seconds(Station from, Station to, ShipModel model, int tonnes, string via = null) => Took(from, to, model, tonnes, via ?? Choices(from, to, model)[0]);

    private double Took(Station from, Station to, ShipModel model, int tonnes, string via) =>
        _seconds.TryGetValue((from.Id, to.Id, model, tonnes, via), out double known) ? known : _seconds[(from.Id, to.Id, model, tonnes, via)] = Reckon(from, to, model, tonnes, via);

    // The map doesn't move: owners and pilots ask for the same voyages again and again as they plan
    private readonly Dictionary<(string, string, ShipModel, int, string), double> _seconds = new();

    private double Reckon(Station from, Station to, ShipModel model, int tonnes, string via)
    {
        Pad start = from.Pads.FirstOrDefault(), end = to.Pads.FirstOrDefault();
        double seconds = model.HandlingSeconds + Departure(from, start, to, model, tonnes, out Vector3 contact, via: via).Sum(l => l.Seconds + l.Transit);
        return end != null ? seconds + Landing(to, end, contact, model, tonnes).Sum(l => l.Seconds) : seconds;
    }

    /// <summary>Where a ship is, seen from outside.</summary>
    public readonly record struct Fix(string Sector, Vector3 At, Vector3 Heading, float Speed);

    /// <summary>Where a ship on those legs is so long after it set out; null while it is in a gate's tunnel.</summary>
    public Fix? Where(List<Leg> legs, ShipModel model, int tonnes, double since)
    {
        float mass = model.Hull.Mass + tonnes * Xpace.Ship.CargoHold.KilogramsPerTonne;
        float thrust = model.Engine?.RatedThrust ?? model.Hull.MainThrust;
        double t = since;
        foreach (Leg leg in legs)
        {
            if (t < leg.Seconds)
            {
                Vector3 way = leg.To == leg.From ? leg.Facing : (leg.To - leg.From).Normalized();
                (Vector3 at, float speed) = leg.To == leg.From ? (leg.To, 0f) : leg.ChartFor(mass, () => new Voyage.Chart(Space[leg.Sector], leg.From, leg.To, model.Hull, mass, model.Generator, thrust, leg.Cap)).Along(Math.Max(0, t));
                return new Fix(leg.Sector, leg.Open ? Clear(leg, at) : at, leg.Facing != default ? leg.Facing : way, speed);
            }
            t -= leg.Seconds;
            if (t < leg.Transit)
                return null;
            t -= leg.Transit;
        }
        Leg last = legs[^1];
        return new Fix(last.Sector, last.To, last.Facing != default ? last.Facing : (last.To - last.From).Normalized(), 0);
    }

    // Out in the open a line can cross a station: the ship goes over it instead
    private Vector3 Clear(Leg leg, Vector3 at)
    {
        foreach (Station station in Stations.Where(s => s.Sector == leg.Sector && s.Id != leg.Own))
        {
            float off = station.At.DistanceTo(at), reach = station.Radius * 1.5f;
            if (off < reach)
                at += Vector3.Up * reach * Mathf.Cos(off / reach * Mathf.Pi / 2);
        }
        return at;
    }

    /// <summary>Where a ship's voyage started: a station, or a point in space (a station of no id).</summary>
    public Station Origin(CargoShipRecord ship) => Find(ship.From) ??
        (string.IsNullOrEmpty(ship.FromSector) ? null : new Station { Id = "", Sector = ship.FromSector, At = new Vector3((float)ship.FromX, (float)ship.FromY, (float)ship.FromZ) });

    /// <summary>
    /// The way of a ship's voyage, at its pace: that of the ship it goes with, if any. Worked out again only when what it
    /// depends on changes (a ship shown asks for it every step); the legs are shared, so nobody changes them.
    /// </summary>
    public List<Leg> Way(CargoShipRecord ship, ShipModel model, out Vector3 contact)
    {
        (ShipModel pace, int tonnes) = Pace(ship, model);
        var key = new WayKey(ship.From, ship.FromSector, ship.FromX, ship.FromY, ship.FromZ, ship.Going, ship.LeftDock, ship.LeftPad, pace, tonnes, ship.SlipOut, ship.SlipDock, ship.Via, ship.Berth);
        if (_ways.TryGetValue(ship, out WayKnown known) && known.Key == key)
        {
            contact = known.Contact;
            return known.Legs;
        }
        contact = default;
        List<Leg> legs = Origin(ship) is Station from && Find(ship.Going) is Station to
            ? Departure(from, PadOf(from, ship.LeftDock, ship.LeftPad), to, pace, tonnes, out contact, ship.SlipOut, ship.SlipDock, ship.Via, ship.Berth) : null;
        _ways.AddOrUpdate(ship, new WayKnown { Key = key, Legs = legs, Contact = contact });
        return legs;
    }

    private readonly record struct WayKey(string From, string FromSector, double FromX, double FromY, double FromZ, string Going, int LeftDock, int LeftPad, ShipModel Pace, int Tonnes, bool SlipOut, int SlipDock, string Via, int Berth);

    private sealed class WayKnown
    {
        public WayKey Key;
        public List<Leg> Legs;
        public Vector3 Contact;
    }

    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<CargoShipRecord, WayKnown> _ways = new();

    /// <summary>The model and load a ship flies its way at.</summary>
    public static (ShipModel Model, int Tonnes) Pace(CargoShipRecord ship, ShipModel model)
    {
        (ShipModel by, int tonnes) = !string.IsNullOrEmpty(ship.PaceModel) && ResourceLoader.Exists(ship.PaceModel) && Xpace.World.ResourceCache.Load<ShipModel>(ship.PaceModel) is ShipModel pace ? (pace, ship.PaceTonnes) : (model, ship.Tonnes);
        return (ship.Dry ? OnEngine(by) : by, tonnes);
    }

    // The same ship with its generator doing nothing: a dry tank leaves it the engine's speed, all the way
    private static ShipModel OnEngine(ShipModel model)
    {
        if (OnEngines.TryGetValue(model, out ShipModel dry))
            return dry;
        dry = (ShipModel)model.Duplicate();
        dry.Generator = (Xpace.Ship.GeneratorSpec)model.Generator.Duplicate();
        dry.Generator.Thinning = 0;
        return OnEngines[model] = dry;
    }

    private static readonly Dictionary<ShipModel, ShipModel> OnEngines = new();

    /// <summary>Where a cargo ship is now, whatever it is doing (null: in a tunnel, or nowhere known).</summary>
    public Fix? FixOf(CargoShipRecord ship, ShipModel model, double clock)
    {
        switch (ship.Phase)
        {
            case CargoShipRecord.Flying:
                (ShipModel pace, int load) = Pace(ship, model);
                return Way(ship, model, out _) is List<Leg> legs ? Where(legs, pace, load, clock - ship.Left) : null;
            case CargoShipRecord.Landing:
                return Find(ship.Going) is Station there && PadOf(there, ship.Dock, ship.Pad) is Pad pad
                    ? Where(ship.SlipDock > 0 ? SlipLanding(there, pad, ship.ContactPoint, model, ship.Tonnes) : Landing(there, pad, ship.ContactPoint, model, ship.Tonnes), model, ship.Tonnes, clock - ship.Left) : null;
            case CargoShipRecord.Moored:
                // Across the way to the station, at its feet
                return Find(ship.At) is Station by ? new Fix(by.Sector, ship.ContactPoint, (by.At - ship.ContactPoint).Cross(Vector3.Up).Normalized(), 0) : null;
            case CargoShipRecord.Holding:
                return Find(ship.Going) is Station waits ? new Fix(waits.Sector, ship.ContactPoint, (waits.At - ship.ContactPoint).Normalized(), 0) : null;
            default:
                if (Find(ship.At) is not Station here)
                    return null;
                if (PadOf(here, ship.Dock, ship.Pad) is Pad parked)
                    return new Fix(here.Sector, Rest(parked, model), Nose(parked), 0);
                return null;
        }
    }
}
