using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Xpace.Computer;
using Xpace.Net;
using Xpace.Ship;

namespace Xpace.Space;

/// <summary>
/// A guided missile: a motor, a proximity fuse and a warhead, steered by
/// its own small computer (a bare 8086, <see cref="Microcontroller"/>)
/// running the firmware in software/missile/missile.asm.
///
/// The physics is a point with a fuel budget: the motor gives the
/// acceleration the firmware asks for, up to <see cref="MaxAcceleration"/>,
/// and every m/s it gives comes out of <see cref="DeltaV"/>. The firmware
/// knows the target only from what the launching ship sends over the
/// datalink (<see cref="Uplink"/>): the ship's radar measurement, noise and
/// all. Once armed, the fuse goes off at the closest approach to anything
/// a radar can see if that is within <see cref="FuseRadius"/>. The warhead
/// throws fragments: within <see cref="LethalRadius"/> they do
/// <see cref="Damage"/>, further out they thin with the square of the
/// distance (none beyond <see cref="BlastRadius"/>), so a near miss hurts
/// and only a close one kills.
///
/// A heat seeker (<see cref="HeatSeeker"/>) has no datalink: its head
/// (<see cref="SeekerHead"/>) follows the centre of the heat in its cone,
/// and the firmware is told where the head points. It leaves the rail
/// looking where the launcher's head looked; if that saw nothing, it looks
/// ahead and follows the first heat that comes into view. A flare in the
/// cone beside the target pulls the centre to itself; the sun in the cone
/// outshines everything.
///
/// In a network session it flies on the machine that fired it (a
/// <see cref="NetBody"/> below it makes it known to the others, who show
/// a puppet). Its fuse goes off against what that machine shows; the host
/// works out what the fragments reached, rewinding each ship to where that
/// machine showed it.
///
/// The firmware's ports (base 100h): +0 type 9  +1 datalink counter (a
/// heat seeker: counts up while the head sees heat)  +2 +4 +6 the target
/// from the missile (m), or for a heat seeker the way its head points
/// (1/16384, always)  +8 +10 +12 acceleration wanted
/// (1/16 m/s²)  +14 status  +16 fuel (m/s)  +18 time to go (1/8 s)
/// +20 +22 +24 accelerometers (1/16 m/s²). The axes are the world's.
/// </summary>
public partial class Missile : Node3D, INetShip
{
    public const byte Type = 9;
    public const byte StatusGuiding = 1, StatusNoWord = 2, StatusLost = 4;
    public const int DirectionScale = 16384;

    public enum Outcome { Flying, Hit, Missed }

    /// <summary>The model.</summary>
    [Export] public MissileSpec Spec;
    private MissileSpec S => Spec ??= new MissileSpec();

    /// <summary>The model's id, for a pilot's magazine (null: a model with no file).</summary>
    public string Model => string.IsNullOrEmpty(Spec?.ResourcePath) ? null : Spec.ResourcePath.GetFile().GetBaseName();

    public float MaxAcceleration => S.MaxAcceleration;
    public float DeltaV => S.DeltaV;
    public float ArmSeconds => S.ArmSeconds;
    public float LifeSeconds => S.LifeSeconds;
    public float FuseRadius => S.FuseRadius;
    public float LethalRadius => S.LethalRadius;
    public float BlastRadius => S.BlastRadius;
    public float Damage => S.Damage;
    public uint InstructionsPerSecond => S.InstructionsPerSecond;
    public string FirmwarePath => S.FirmwarePath;

    public bool HeatSeeker => S.HeatSeeker;
    public float SeekerFieldDegrees => S.SeekerFieldDegrees;
    public float SeekerSensitivity => S.SeekerSensitivity;
    public float SeekerSlewDegrees => S.SeekerSlewDegrees;
    public float GimbalLimitDegrees => S.GimbalLimitDegrees;

    public Vector3 Velocity { get; set; }
    /// <summary>Where a heat seeker's head points, world axes (the launcher aims it first).</summary>
    public Vector3 SeekerLook { get => _head.Look; set => _head.Look = value; }
    /// <summary>The brightest thing in the head's view this step (null: nothing it notices).</summary>
    public IHeatSource SeekerSees => _head.Sees;
    /// <summary>What the datalink speaks of (set by the launcher).</summary>
    public IRadarTarget Target { get; set; }
    /// <summary>Who fired it: its own warning receiver knows its plume.</summary>
    public Node Shooter { get; set; }
    public float FuelLeft { get; private set; }
    public Outcome Result { get; private set; } = Outcome.Flying;
    /// <summary>What the firmware reports: guiding, no word from the ship, lost.</summary>
    public byte Status { get; private set; }
    /// <summary>The firmware's time to go, seconds (negative: it does not know).</summary>
    public float TimeToGo { get; private set; } = -1;
    public float Age { get; private set; }
    /// <summary>The motor is pushing: its plume is what a missile warner sees.</summary>
    public bool Burning => _applied.LengthSquared() > 1;
    /// <summary>The radar track it was fired on (<see cref="Ship.RadarDevice.TrackNumber"/>).</summary>
    public int TrackNumber { get; set; }
    /// <summary>The closest it came to its target.</summary>
    public float ClosestApproach { get; private set; } = float.MaxValue;
    /// <summary>What the warhead did to its target.</summary>
    public float DamageDealt { get; private set; }
    public bool FirmwareFailed => _mcu?.Failed ?? false;

    private Microcontroller _mcu;
    private Vector3? _uplink;
    private byte _linkCounter;
    private Vector3 _applied;
    private MeshInstance3D _flame;
    private MissilePlume _plume;
    private OmniLight3D _glow;
    private readonly SeekerHead _head = new();

    private static readonly System.Collections.Generic.Dictionary<string, byte[]> _firmware = new();

    public override void _Ready()
    {
        FuelLeft = DeltaV;
        AddToGroup("missiles");
        if (!_firmware.TryGetValue(FirmwarePath, out byte[] firmware))
        {
            firmware = Godot.FileAccess.GetFileAsBytes(FirmwarePath);
            _firmware[FirmwarePath] = firmware;
            if (firmware.Length == 0)
                GD.PushError($"Missile: cannot read {FirmwarePath} (build it: see native/CMakeLists.txt)");
        }
        _mcu = new Microcontroller(Calibrated(firmware, S)) { InstructionsPerSecond = InstructionsPerSecond };
        _mcu[0] = Type;
        SetUpHead(_head);
        BuildModel();
    }

    public override void _ExitTree() => _mcu?.Dispose();

    private static readonly System.Collections.Generic.Dictionary<string, byte[]> _calibrated = new();

    /// <summary>
    /// The ROM as the factory burns it for this model: the program, with the spec's numbers in its calibration block
    /// ('XCAL' near the start, then N, boost, close speed or fuel reserve, lost ticks, in the program's units).
    /// A program with no such block is left as it is.
    /// </summary>
    public static byte[] Calibrated(byte[] firmware, MissileSpec spec)
    {
        int at = -1;
        for (int i = 0; firmware != null && i + 12 <= firmware.Length && i < 8; i++)
            if (firmware[i] == 'X' && firmware[i + 1] == 'C' && firmware[i + 2] == 'A' && firmware[i + 3] == 'L')
            {
                at = i + 4;
                break;
            }
        if (at < 0)
            return firmware;
        float ticks = Engine.PhysicsTicksPerSecond;
        int nav = spec.HeatSeeker
            ? Math.Min((int)MathF.Round(spec.NavigationGain * spec.AssumedClosing * ticks / 16384f * 16f), 218)    // per 1/16384 rad a tick, 1/16 m/s²
            : (int)MathF.Round(spec.NavigationGain * 256f);                                                           // 1/256
        int third = spec.HeatSeeker ? (int)MathF.Round(spec.FuelReserve) : (int)MathF.Round(spec.CloseSpeed * 4f);  // m/s; 1/4 m/s
        int[] words = { nav, (int)MathF.Round(spec.BoostAcceleration * 16f), third, (int)MathF.Round(spec.LostSeconds * ticks) };
        string key = $"{firmware.Length}:{firmware.GetHashCode()}:{string.Join(",", words)}";
        if (_calibrated.TryGetValue(key, out byte[] done))
            return done;
        byte[] rom = (byte[])firmware.Clone();
        for (int w = 0; w < words.Length; w++)
        {
            int v = Math.Clamp(words[w], 0, 32767);
            rom[at + w * 2] = (byte)v;
            rom[at + w * 2 + 1] = (byte)(v >> 8);
        }
        return _calibrated[key] = rom;
    }

    /// <summary>
    /// The scene's own body (a "Model" child) and motor (a <see cref="MissilePlume"/>
    /// child); a missile with none gets a plain body and flame.
    /// </summary>
    private void BuildModel()
    {
        _plume = FindChildren("*", "", true, false).OfType<MissilePlume>().FirstOrDefault();
        _glow = new OmniLight3D { LightColor = new Color(1f, 0.6f, 0.3f), LightEnergy = 0, OmniRange = 30f };
        AddChild(_glow);
        if (GetNodeOrNull("Model") != null && _plume != null)
            return;
        var hull = new StandardMaterial3D { AlbedoColor = new Color(0.8f, 0.8f, 0.78f), Roughness = 0.5f };
        var fire = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color(1f, 0.75f, 0.4f),
        };
        AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.12f, BottomRadius = 0.12f, Height = 2.6f }, MaterialOverride = hull, RotationDegrees = new Vector3(90, 0, 0) });
        AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0f, BottomRadius = 0.12f, Height = 0.4f }, MaterialOverride = hull, RotationDegrees = new Vector3(-90, 0, 0), Position = new Vector3(0, 0, -1.5f) });
        AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.7f, 0.03f, 0.4f) }, MaterialOverride = hull, Position = new Vector3(0, 0, 1.1f) });
        AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.03f, 0.7f, 0.4f) }, MaterialOverride = hull, Position = new Vector3(0, 0, 1.1f) });
        _flame = new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.25f, Height = 1.5f }, MaterialOverride = fire, Position = new Vector3(0, 0, 1.7f), Visible = false };
        AddChild(_flame);
    }

    /// <summary>A datalink message: where the ship's radar puts the target, from this missile.</summary>
    public void Uplink(Vector3 targetFromMissile)
    {
        if (!HeatSeeker)
            _uplink = targetFromMissile;
    }

    public override void _PhysicsProcess(double delta)
    {
        if (Result != Outcome.Flying)
            return;
        float dt = (float)delta;
        if (Age == 0 && Shooter != null && !NetBody.IsPuppet(this))
            Combat.Fire(Shooter, GlobalPosition);   // it leaves its rail: seen as a weapon going off
        Age += dt;

        if (HeatSeeker)
            Seek(dt);
        if (_uplink is Vector3 r)
        {
            _mcu.SetWord(2, (int)MathF.Round(r.X));
            _mcu.SetWord(4, (int)MathF.Round(r.Y));
            _mcu.SetWord(6, (int)MathF.Round(r.Z));
            _mcu[1] = ++_linkCounter;
            _uplink = null;
        }
        _mcu.SetWord(16, (int)FuelLeft);
        _mcu.SetWord(20, (int)MathF.Round(_applied.X * 16));
        _mcu.SetWord(22, (int)MathF.Round(_applied.Y * 16));
        _mcu.SetWord(24, (int)MathF.Round(_applied.Z * 16));
        _mcu.Tick(delta);

        Status = _mcu[14];
        ushort tgo = (ushort)_mcu.Word(18);
        TimeToGo = tgo == 0xFFFF ? -1 : tgo / 8f;

        // The motor: what is asked, up to its top acceleration, while the fuel lasts
        Vector3 wanted = new Vector3(_mcu.Word(8), _mcu.Word(10), _mcu.Word(12)) / 16f;
        if (wanted.Length() > MaxAcceleration)
            wanted = wanted.Normalized() * MaxAcceleration;
        float spend = wanted.Length() * dt;
        if (spend > FuelLeft)
            wanted *= spend > 0 ? FuelLeft / spend : 0;
        FuelLeft = MathF.Max(0, FuelLeft - wanted.Length() * dt);
        _applied = wanted;
        Velocity += _applied * dt;

        if (Age >= ArmSeconds && Fuse(dt))
            return;
        GlobalPosition += Velocity * dt;
        Point(dt);

        if (Age >= LifeSeconds)
        {
            Result = Outcome.Missed;            // out of battery: it blows itself up
            Explosion.Spawn(GetParent(), GlobalPosition, 6f, 0.6, 4f);
            QueueFree();
        }
    }

    /// <summary>
    /// The proximity fuse, over this step: for everything a radar can see,
    /// the closest it comes while both fly straight. Goes off if that falls
    /// inside the step and within the fuse's reach. Only solid things set it
    /// off: chaff is foil, it does not. Flying into rock sets it off too.
    /// </summary>
    private bool _clearOfShooter;
    private static readonly List<Node> Near = new();

    private bool Fuse(float dt)
    {
        float best = float.MaxValue, bestT = 0;
        foreach (Node node in Sectors.InGroup(this, "radar_targets"))
        {
            if (node is not IRadarTarget t || !t.Alive || t.RadarCrossSection <= 0 || node is not IDamageable)
                continue;
            // The ship that fired it doesn't set it off until it has flown clear of it; after that it is a ship like any other
            if (!_clearOfShooter && Shooter != null && Combat.ShipOf(node) == Shooter)
            {
                _clearOfShooter = t.GlobalPosition.DistanceTo(GlobalPosition) > MathF.Max(FuseRadius, (Shooter as ISolidShip)?.SolidReach ?? 0);
                if (!_clearOfShooter)
                    continue;
            }
            (float d, float at) = Closest(t, dt);
            if (t == Target)
                ClosestApproach = MathF.Min(ClosestApproach, d);
            if (at < dt && d < best)
            {
                best = d;
                bestT = at;
            }
        }
        // A hull in the way, whatever its size: against its skin
        Near.Clear();
        Spatial.Grid(this, Spatial.Ships).Within(GlobalPosition, ShipCollision.MostReach + Velocity.Length() * dt + 100f, Near);
        foreach (Node node in Near)
            if (node is ISolidShip { Solid: true } hull && IsInstanceValid(node) && (_clearOfShooter || node != Shooter))
            {
                Basis toShip = hull.GlobalBasis.Orthonormalized().Inverse();
                Vector3 from = GlobalPosition - hull.GlobalPosition, to = from + (Velocity - hull.SolidVelocity) * dt;
                if (Hitbox.Enters(hull.SolidBoxes, toShip * from, toShip * to, out float enter) && enter * dt < (best <= FuseRadius ? bestT : dt))
                {
                    best = 0;
                    bestT = enter * dt;
                }
            }
        // Rock or solid in the way: it goes off against it, before anything farther on
        if (Obstacles.Segment(GetWorld3D(), GlobalPosition, GlobalPosition + Velocity * dt, out float rock, out _) && rock * dt < (best <= FuseRadius ? bestT : dt))
        {
            Burst(GlobalPosition + Velocity * (rock * dt), rock, Outcome.Missed);
            return true;
        }
        if (best > FuseRadius)
            return false;
        Burst(GlobalPosition + Velocity * bestT, bestT / dt, Outcome.Hit);
        return true;
    }

    /// <summary>The warhead goes off at <paramref name="burst"/>, a share <paramref name="fraction"/> into the step (a hit if the fuse set it off, a miss against rock).</summary>
    private void Burst(Vector3 burst, float fraction, Outcome result)
    {
        float bestT = fraction * (float)GetPhysicsProcessDeltaTime();
        // In a session the host works out what the fragments reached; a missile
        // outside it (no NetBody) hurts only what this machine owns
        bool session = SessionNode.Instance?.Active == true;
        bool judged = session && NetBody.Of(this) is NetBody { Joined: true };
        if (judged)
            SessionNode.Instance.Blast(this, burst, fraction, Damage, LethalRadius, BlastRadius);
        foreach (Node node in Sectors.InGroup(this, "radar_targets"))
        {
            if (node is not IRadarTarget t || !t.Alive || node is not IDamageable victim)
                continue;
            Vector3 at = t.GlobalPosition + t.Velocity * bestT;
            var ship = Combat.ShipOf(node) as ISolidShip;
            float d = ship == null ? at.DistanceTo(burst)
                : Hitbox.BlastDistance(ship.SolidBoxes, ship.GlobalBasis.Orthonormalized().Inverse() * (burst - at));
            if (d >= BlastRadius || Covered(ship, at, burst, bestT))
                continue;
            float r = MathF.Max(d, LethalRadius) / LethalRadius;
            float damage = Damage / (r * r);
            if (t == Target)
                DamageDealt = damage;
            if (!judged && !(session && NetBody.IsPuppet(node)))
                Combat.Strike(victim, damage, Shooter, burst);
        }
        Result = result;
        Explosion.Spawn(GetParent(), burst, 14f, 0.8, 10f);
        QueueFree();
    }

    // Another ship's hull is between them (that of the one whose hangar it is in): it takes the fragments
    private bool Covered(ISolidShip ship, Vector3 at, Vector3 burst, float after)
    {
        Near.Clear();
        Spatial.Grid(this, Spatial.Ships).Within(burst, ShipCollision.MostReach + BlastRadius, Near);
        foreach (Node node in Near)
            if (node is ISolidShip { Solid: true } hull && hull != ship && IsInstanceValid(node) && hull.Carrier == null)
            {
                Basis toShip = hull.GlobalBasis.Orthonormalized().Inverse();
                Vector3 there = hull.GlobalPosition + hull.SolidVelocity * after;
                if (Hitbox.Enters(hull.SolidBoxes, toShip * (at - there), toShip * (burst - there), out _))
                    return true;
            }
        return false;
    }

    /// <summary>Gives a head this missile's seeker (the launcher builds the one on its rail with it).</summary>
    public void SetUpHead(SeekerHead head)
    {
        head.FieldDegrees = SeekerFieldDegrees;
        head.Sensitivity = SeekerSensitivity;
        head.SlewDegrees = SeekerSlewDegrees;
        head.GimbalLimitDegrees = GimbalLimitDegrees;
        head.Kind = S.SeekerKind;
        head.ColourTolerance = S.ColourTolerance;
        head.ResolutionDegrees = S.ResolutionDegrees;
    }

    /// <summary>The head follows the heat; the firmware reads where it points, and a new word when it sees something.</summary>
    private void Seek(float dt)
    {
        bool tracking = _head.Track(this, GlobalPosition, -GlobalBasis.Z, dt);
        Vector3 look = _head.Look * DirectionScale;     // the gimbal's angles, always there
        _mcu.SetWord(2, (int)MathF.Round(look.X));
        _mcu.SetWord(4, (int)MathF.Round(look.Y));
        _mcu.SetWord(6, (int)MathF.Round(look.Z));
        if (tracking)
            _mcu[1] = ++_linkCounter;
    }

    /// <summary>The closest distance to t over the next dt seconds, and when.</summary>
    private (float, float) Closest(IRadarTarget t, float dt)
    {
        Vector3 p = t.GlobalPosition - GlobalPosition;
        Vector3 v = t.Velocity - Velocity;
        float vv = v.LengthSquared();
        float at = vv < 1e-6f ? 0 : Math.Clamp(-p.Dot(v) / vv, 0, dt);
        return ((p + v * at).Length(), at);
    }

    float INetShip.Thrust => _applied.Length() / MaxAcceleration;

    bool INetShip.Exploded => Result != Outcome.Flying;

    /// <summary>A puppet: the owner's velocity, and its motor pushing along the nose.</summary>
    void INetShip.Follow(RemoteTrack.Pose pose)
    {
        Velocity = pose.Velocity;
        _applied = -GlobalBasis.Z * (pose.Thrust * MaxAcceleration);
        Plume();
    }

    void INetShip.End(bool exploded)
    {
        Result = exploded ? Outcome.Hit : Outcome.Missed;
        if (exploded)
            Explosion.Spawn(GetParent(), GlobalPosition, 14f, 0.8, 10f);
    }

    /// <summary>The flame and its glow, as hard as the motor pushes.</summary>
    private void Plume()
    {
        float push = _applied.Length();
        if (_plume != null)
            _plume.Thrust = Mathf.Min(push / (MaxAcceleration * 0.4f), 1);    // cruising on its boost, it burns in full
        else
        {
            _flame.Visible = push > 1;
            _flame.Scale = Vector3.One * Math.Clamp(push / MaxAcceleration, 0.3f, 1f);
        }
        _glow.LightEnergy = push > 1 ? 3f * push / MaxAcceleration : 0;
    }

    /// <summary>The nose along the push while the motor burns, along the flight when it does not.</summary>
    private void Point(float dt)
    {
        Plume();
        float push = _applied.Length();
        Vector3 nose = push > 1 ? _applied : Velocity;
        if (nose.LengthSquared() < 1e-4f)
            return;
        Vector3 forward = -GlobalBasis.Z;
        Vector3 to = forward.Slerp(nose.Normalized(), Math.Clamp(dt * 10, 0, 1));
        Vector3 up = MathF.Abs(to.Dot(Vector3.Up)) > 0.99f ? Vector3.Right : Vector3.Up;
        LookAt(GlobalPosition + to, up);
    }
}
