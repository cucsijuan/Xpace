using Godot;
using Xpace.Space;

namespace Xpace.Ship;

/// <summary>Something a new ship comes with full again: missiles, chaff and flares.</summary>
public interface IRearmable
{
    void Rearm();
}

/// <summary>
/// The ship's structure: what the hits it takes wear away (its signature
/// passes on every round and blast), and crashes into rocks
/// (<see cref="CrashJoulesPerPoint"/>). With <see cref="Integrity"/> gone the
/// ship blows up: what is left is a wreck, its systems dead (no computer,
/// no thrusters, nothing on its sensors), drifting as it was going. With
/// insurance a new ship is ready after <see cref="RespawnSeconds"/> where
/// this one started (<see cref="Spawn"/>), full: hull, missiles, chaff and
/// flares. A <see cref="ShieldDevice"/> on the ship takes the hits and
/// the crashes first; heat (<see cref="Burn"/>) gets past it.
/// Put it under a <see cref="ShipBody"/>.
/// </summary>
public partial class ShipHull : Node, IDamageable
{
    [Export] public float Integrity = 300f;
    [Export] public bool Insured = true;
    [Export] public double RespawnSeconds = 6;
    /// <summary>Kinetic energy a crash must take to wear one point of integrity (joules).</summary>
    [Export] public float CrashJoulesPerPoint = 80_000f;

    [Signal] public delegate void DestroyedEventHandler();
    [Signal] public delegate void RestoredEventHandler();

    public float Left { get; private set; }
    public bool Wrecked { get; private set; }
    /// <summary>Seconds until the insurer's new ship (while wrecked and insured).</summary>
    public double RespawnIn { get; private set; }
    public int Losses { get; private set; }
    /// <summary>All the integrity crashes have taken.</summary>
    public float CrashDamage { get; private set; }
    public float Fraction => Left / Integrity;

    /// <summary>Where a new ship appears: where this one was when the game put it there (world, if its sector is running).</summary>
    public Transform3D Spawn
    {
        get => new(_spawnBasis, _spawn.World);
        set
        {
            _spawn = Spot.At(this, value.Origin);
            _spawnBasis = value.Basis;
            _spawnSector = SectorHost.Current?.SectorIdOf(this);
        }
    }

    /// <summary>The sector <see cref="Spawn"/> is in (null: no sectors, the one it is in).</summary>
    public string SpawnSector => _spawnSector;

    private Spot _spawn;
    private string _spawnSector;
    private Basis _spawnBasis = Basis.Identity;

    private ShipBody _ship;
    private ShieldDevice _shield;

    public override void _Ready()
    {
        _ship = GetParent<ShipBody>();
        _own = Integrity;
        Integrity = _ship.Spec?.Integrity is > 0 and float given ? given : _own;
        Left = Integrity;
        _ship.SpecChanged += Rehulled;
        Spawn = _ship.GlobalTransform;
        _ship.Impact += Crash;
        _subscribed = true;
        _shield = ShipBody.Part<ShieldDevice>(this);
    }

    private bool _subscribed;
    private float _own;

    // Another hull (a player's: a courtesy ship, a pod): a new one, if it takes more or less than the last
    private void Rehulled()
    {
        float integrity = _ship.Spec?.Integrity is > 0 and float given ? given : _own;
        if (integrity == Integrity)
            return;
        Integrity = integrity;
        if (!Wrecked)
            Left = Integrity;
    }

    // Moved to another sector: it leaves the tree and enters again
    public override void _EnterTree()
    {
        if (_ship != null && !_subscribed)
        {
            _ship.Impact += Crash;
            _subscribed = true;
        }
    }

    public override void _ExitTree()
    {
        _ship.Impact -= Crash;
        _subscribed = false;
    }

    /// <summary>A crash into a rock: what the ship's motion lost is what crushed it.</summary>
    private void Crash(float joules)
    {
        CrashDamage += joules / CrashJoulesPerPoint;
        Hit(joules / CrashJoulesPerPoint);
    }

    /// <summary>The hull as it should be now: mended at a station, or as a record says it was left.</summary>
    public void Mend(float fraction = 1)
    {
        if (!Wrecked)
            Left = Integrity * Mathf.Clamp(fraction, 0, 1);
    }

    public void Hit(float damage)
    {
        if (Wrecked || damage <= 0)
            return;
        Burn(_shield?.Absorb(damage) ?? damage);
    }

    /// <summary>Damage from inside (the ship's own heat): no shield stops it.</summary>
    public void Burn(float damage)
    {
        if (Wrecked || damage <= 0)
            return;
        Left -= damage;
        if (Left <= 0)
            Destroy(-Left / Integrity);
    }

    /// <summary>
    /// The hull gave way: a wreck from now on, its systems dead. A small one blows up at once; a big one holds together for
    /// a while (<see cref="ShipSpec.BreakUpSeconds"/>), the less the further the last blow went past what was left
    /// of it (<paramref name="beyond"/>, of its integrity), and whoever is aboard has that long to get to a pod.
    /// </summary>
    public void Destroy(float beyond = 0)
    {
        if (Wrecked)
            return;
        Left = 0;
        Wrecked = true;
        Losses++;
        _ship.Wrecked = true;
        _ship.BreakUp((_ship.Spec?.BreakUpSeconds ?? 0) * Mathf.Clamp(1 - beyond, 0, 1));
        RespawnIn = System.Math.Max(RespawnSeconds, _ship.BreakUpSeconds + 1);
        foreach (Node n in _ship.FindChildren("*", "", true, false))
            (n as RadarDevice)?.Silence();
        EmitSignal(SignalName.Destroyed);
        Combat.Down(_ship, _ship.GlobalPosition);
    }

    /// <summary>
    /// The insurer's new ship, where the first one started, full: in the sector it started in, wherever the wreck went.
    /// The player's ship goes there as through a jump (the sector is loaded if it has to be); another ship is moved
    /// there if that sector is running, else it comes back where it is.
    /// </summary>
    public void Restore()
    {
        Transform3D spawn = Spawn;
        if (SectorHost.Current is SectorHost host && _spawnSector != null && host.SectorIdOf(_ship) is string here && here != _spawnSector)
        {
            FloatingOrigin root = host.Root(_spawnSector);
            spawn = new Transform3D(_spawnBasis, (root?.Origin ?? default).To(_spawn.Place));
            if (_ship == host.Ship)
                host.Jump(_spawnSector, spawn, _ship);
            else if (root != null)
                Sectors.Move(_ship, root, spawn);
            else
                spawn = _ship.GlobalTransform;
        }
        _ship.State = new ShipState { Position = spawn.Origin, Orientation = spawn.Basis.GetRotationQuaternion() };
        Left = Integrity;
        Wrecked = false;
        _ship.Wrecked = false;
        foreach (Node n in _ship.FindChildren("*", "", true, false))
            (n as IRearmable)?.Rearm();
        EmitSignal(SignalName.Restored);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!Wrecked || !Insured)
            return;
        RespawnIn -= delta;
        if (RespawnIn <= 0)
            Restore();
    }
}
