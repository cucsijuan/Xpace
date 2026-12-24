using Godot;

namespace Xpace.Ship;

/// <summary>
/// What a hull is: its mass and inertia, how its veil drags, what its
/// structure takes, and the manoeuvring thrusters fitted to it
/// (<see cref="Thrusters"/>; without them, the plain set written here).
/// The main engine is its own device (<see cref="EngineDevice"/>; without
/// one, <see cref="MainThrust"/>). Its top speeds and top turn rates are not
/// written anywhere: they are where the thrust meets the veil's drag.
/// </summary>
[GlobalClass]
public partial class ShipSpec : Resource
{
    [Export] public float Mass = 20_000f;                       // kg

    /// <summary>The manoeuvring thrusters fitted (a tier); none: the plain set below.</summary>
    [Export] public ThrusterSpec Thrusters;

    [ExportGroup("Thrust (newtons): with no engine device, and no thrusters set")]
    [Export] public float MainThrust = 1_000_000f;              // forward
    [Export] public float ReverseThrust = 700_000f;
    [Export] public float LateralThrust = 700_000f;             // right and left
    [Export] public float VerticalThrust = 700_000f;            // up and down

    [ExportGroup("The veil (GDD 6.5)")]
    /// <summary>
    /// The veil's drag, per metre: a deceleration of k v² through the
    /// sector's medium. With the main thrust it sets the top speed,
    /// sqrt(thrust / mass / k): 3.1e-4 and 50 m/s² give about 400 m/s.
    /// </summary>
    [Export] public float VeilDrag = 3.1e-4f;
    /// <summary>
    /// The veil's drag across the hull, per metre: sideways (X) and up and
    /// down (Y). Harder than along the nose, it bleeds off the slide and
    /// bends the path after the nose (more the faster it goes), at a cost in
    /// speed; and it keeps strafing slow.
    /// </summary>
    [Export] public Vector2 VeilCross = new(6e-3f, 6e-3f);
    /// <summary>
    /// The veil against turning, per radian, about the ship's X (pitch), Y
    /// (yaw) and Z (roll): a deceleration of k w². With the thrusters' turn
    /// it sets the top turn rate, sqrt(torque / inertia / k).
    /// </summary>
    [Export] public Vector3 VeilSpin = new(0.93f, 1.75f, 0.47f);

    [ExportGroup("Structure")]
    /// <summary>The most the hull is rated to take along its nose (m/s²): an engine that pushes harder breaks it (the engine's controller does not know).</summary>
    [Export] public float RatedAcceleration = 75f;
    /// <summary>What thrust beyond the rating does to the hull: points a second at twice the rated acceleration (past the shields).</summary>
    [Export] public float StressDamagePerSecond = 40f;

    /// <summary>The hits the hull takes, for a player's ship that changes hulls (0: as its scene's <see cref="ShipHull"/> says).</summary>
    [Export] public float Integrity;
    /// <summary>Its echo on a radar, for the same (m²; 0: as its scene's <see cref="ShipSignature"/> says).</summary>
    [Export] public float Echo;
    /// <summary>It can hold a shield round it, if there is a <see cref="ShieldDevice"/> aboard.</summary>
    [Export] public bool Shielded = true;

    [ExportGroup("Its own machinery: for a player's ship that changes hulls (none: as its scene has it)")]
    [Export] public EngineSpec Engine;
    [Export] public GeneratorSpec Generator;
    /// <summary>What its plant gives, MW (0: as the scene's <see cref="PowerDevice"/> says).</summary>
    [Export] public float PlantMegawatts;

    [ExportGroup("Power")]
    /// <summary>What the main motor draws at full thrust from the engines capacitor, if the ship has a power plant (MW).</summary>
    [Export] public float ThrustMegawatts = 4f;

    [ExportGroup("Crew")]
    /// <summary>The places its crew works from (none listed: the pilot's, <see cref="Xpace.World.Crews.PlacesOf"/>).</summary>
    [Export] public Xpace.World.CrewPlace[] Posts = System.Array.Empty<Xpace.World.CrewPlace>();

    /// <summary>
    /// Its escape pods (none: whoever is aboard goes down with it), and how long the hull holds together once it has
    /// given way, if the last blow was no more than it took (0: it blows up at once). See <see cref="Xpace.World.Escapes"/>.
    /// </summary>
    [Export] public PodBay[] Pods = System.Array.Empty<PodBay>();
    [Export] public double BreakUpSeconds;

    [ExportGroup("Interior")]
    /// <summary>The scene of its inside, for ships one can walk in (<see cref="Xpace.Interiors.ShipInterior"/>); empty: none. A path: it is read when someone goes in.</summary>
    [Export(PropertyHint.File, "*.tscn")] public string Interior = "";

    [ExportGroup("Compartments")]
    /// <summary>
    /// The hull's internal compartments, by the largest size of module each takes. A module of size n is twice one of
    /// size n - 1: a cargo rack of size n holds 2^n tonnes.
    /// </summary>
    [Export] public int[] Compartments = System.Array.Empty<int>();
    /// <summary>The cargo racks the hull comes with from the factory: a size for each compartment (0 or less: none).</summary>
    [Export] public int[] CargoRacks = System.Array.Empty<int>();

    /// <summary>
    /// A pilot's new ship comes with this many missiles of each model in <see cref="FactoryMissiles"/>, on its pylons'
    /// rails (<see cref="PylonSpec"/>): how many it can carry in all is how many rails its pylons have.
    /// </summary>
    [Export] public int MissileRack = 4;
    /// <summary>What mending a hull from nothing takes, tonnes: a yard's price is what these cost at its market.</summary>
    [Export] public int RepairMetals = 10;
    [Export] public int RepairElectronics = 3;
    /// <summary>Hydrogen its tank holds for the cruise generator, tonnes (none: a ship that needs no fuel).</summary>
    [Export] public float FuelTank;
    /// <summary>The missile models a new ship comes loaded with (<see cref="MissileRack"/> of each).</summary>
    [Export] public Xpace.Space.MissileSpec[] FactoryMissiles = System.Array.Empty<Xpace.Space.MissileSpec>();
    /// <summary>The countermeasures dispenser it comes with: how much chaff and how many flares it holds.</summary>
    [Export] public DispenserSpec Dispenser;
    /// <summary>
    /// What its hardpoints come with from the factory, by the hardpoint's node name (<see cref="Hardpoint"/>): a
    /// <see cref="LaserSpec"/> or a <see cref="TurretSpec"/>. A hardpoint not listed is empty.
    /// </summary>
    [Export] public Godot.Collections.Dictionary<string, Resource> Fitting = new();

    /// <summary>The computer and the display card it comes with (none: whatever its scene has, and not a pilot's to change).</summary>
    [Export] public Xpace.Computer.ComputerSpec Computer;
    [Export] public DisplayCardSpec DisplayCard;

    /// <summary>
    /// Its outside with its hardpoints (scenes/ships/*_exterior.tscn): what other players see, and where a fitting
    /// screen reads which hardpoints the hull has.
    /// </summary>
    [Export] public PackedScene Exterior;

    /// <summary>Tonnes the racks hold (a rack too big for its compartment isn't fitted, and holds nothing).</summary>
    public int CargoCapacity
    {
        get
        {
            int tonnes = 0;
            for (int i = 0; i < CargoRacks.Length && i < Compartments.Length; i++)
                if (CargoRacks[i] > 0 && CargoRacks[i] <= Compartments[i])
                    tonnes += 1 << CargoRacks[i];
            return tonnes;
        }
    }

    [ExportGroup("Cockpit")]
    /// <summary>The picture tubes the hull's screens come with; none: each screen's own (<see cref="Cockpit.CockpitScreen.Monitor"/>).</summary>
    [Export] public Cockpit.CrtMonitor Screens;

    [ExportGroup("Turning (rad/s², at full torque): with no thrusters set")]
    [Export] public float PitchAcceleration = 2.1f;
    [Export] public float RollAcceleration = 4.2f;
    [Export] public float YawAcceleration = 1.12f;

    /// <summary>Moments of inertia about the ship's own X, Y, Z (kg m²); with the accelerations they give the torques.</summary>
    [Export] public Vector3 Inertia = new(80_000f, 100_000f, 40_000f);

    // What the thrusters fitted give (or the plain set)
    public float Reverse => Thrusters?.ReverseThrust ?? ReverseThrust;
    public float Lateral => Thrusters?.LateralThrust ?? LateralThrust;
    public float Vertical => Thrusters?.VerticalThrust ?? VerticalThrust;

    /// <summary>Turning torques at full, about X (pitch), Y (yaw), Z (roll), N m.</summary>
    public Vector3 TurnTorque => Thrusters?.Torque ??
        new Vector3(PitchAcceleration * Inertia.X, YawAcceleration * Inertia.Y, RollAcceleration * Inertia.Z);

    /// <summary>Turning accelerations at full, rad/s².</summary>
    public Vector3 TurnAcceleration => TurnTorque / Inertia;

    /// <summary>The veil's drag along the ship's X (across), Y (up and down), Z (the nose), per metre.</summary>
    public Vector3 VeilAxes => new(VeilCross.X, VeilCross.Y, VeilDrag);

    /// <summary>Where a push (N) along the nose meets the veil's drag (m/s); no veil: no top.</summary>
    public float TopSpeed(float force) => TopSpeed(force, VeilDrag);

    /// <summary>Where a push (N) meets a drag of k per metre (m/s); none: no top.</summary>
    public float TopSpeed(float force, float k) => k > 0 ? Mathf.Sqrt(force / Mass / k) : float.PositiveInfinity;

    /// <summary>Where the full turn meets the veil, per axis (rad/s); no veil about an axis: no top.</summary>
    public Vector3 TopTurnRate()
    {
        Vector3 a = TurnAcceleration;
        float Top(float acc, float k) => k > 0 ? Mathf.Sqrt(acc / k) : float.PositiveInfinity;
        return new Vector3(Top(a.X, VeilSpin.X), Top(a.Y, VeilSpin.Y), Top(a.Z, VeilSpin.Z));
    }

    [ExportGroup("Hitting things")]
    /// <summary>How much of the speed into a rock comes back out of it: 0 none (all of it crushes the hull), 1 all.</summary>
    [Export(PropertyHint.Range, "0,1")] public float Restitution = 0.2f;
    /// <summary>Sliding along a rock: how hard it holds back, against how hard the ship is pressed into it.</summary>
    [Export] public float Friction = 0.4f;
}
