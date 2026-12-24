using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Xpace.Space;

namespace Xpace.Ship;

/// <summary>
/// Whoever minds a ship's defences: what its warning receiver says, weighed (a launch at it, a plume coming its way),
/// and the buttons it takes: the jammer, flares, chaff. A pilot alone does it while flying (<see cref="FighterAi"/>);
/// aboard a bigger ship it is a post of its own (<see cref="DefenceOfficer"/>). It presses the buttons a player has.
/// </summary>
public sealed class ThreatWatch
{
    public double BreakSeconds = 4;
    public double CountermeasureInterval = 1;
    public double JamSeconds = 6;               // the jammer stays on this long after the last lock on the ship
    public float PlumeThreatRange = 4000f;
    public float BearingRateThreat = 3f;        // degrees a second: a plume turning slower than this is coming at the ship
    public float SightRange = 2000f;            // near enough to see where a missile points
    public float SightCone = 15f;               // pointing within this of the ship: at it
    public float FlareRange = 2500f;            // flares go only once a heat seeker is this near (they burn 2 s)

    private readonly ShipBody _ship;
    private readonly RwrDevice _rwr;
    private readonly JammerDevice _jammer;
    private readonly Datalink _link;
    private readonly Action<ShipButton> _press;
    private readonly RandomNumberGenerator _rng;
    private readonly Dictionary<RwrDevice.Contact, Queue<(double At, Vector3 Way, float Range)>> _plumes = new();
    private double _clock, _jamFor, _left, _sinceCountermeasure;
    private float _range;
    private bool _jamming;

    public ThreatWatch(ShipBody ship, RwrDevice rwr, JammerDevice jammer, Datalink link, RandomNumberGenerator rng, Action<ShipButton> press) =>
        (_ship, _rwr, _jammer, _link, _rng, _press) = (ship, rwr, jammer, link, rng, press);

    /// <summary>A missile is coming, or was a moment ago.</summary>
    public bool Breaking => _left > 0;
    /// <summary>It is a heat seeker (flares), not one a radar guides (chaff).</summary>
    public bool Flares { get; private set; }
    /// <summary>The side to turn to, away from it: -1 or 1.</summary>
    public float Side { get; private set; } = 1;

    /// <summary>With a crew this good (by skill): once, before it starts.</summary>
    public void WorkedBy(IReadOnlyDictionary<string, double> levels)
    {
        CountermeasureInterval *= World.SkillCatalog.Factor(levels, "countermeasure_interval");
        BearingRateThreat *= (float)World.SkillCatalog.Factor(levels, "bearing_rate_threat");
    }

    public void Forget() => _left = 0;

    /// <summary>A step: what threatens the ship now, and the jammer. Then <see cref="Counter"/> while <see cref="Breaking"/>.</summary>
    public void Look(double delta)
    {
        _clock += delta;
        _sinceCountermeasure += delta;
        if (_rwr == null)
            return;
        Threats();
        Jam(delta);
    }

    /// <summary>Flares against a heat seeker, chaff against a radar's, one every so often.</summary>
    public void Counter(double delta)
    {
        _left -= delta;
        if (_sinceCountermeasure < CountermeasureInterval || Flares && _range >= FlareRange)
            return;
        _sinceCountermeasure = 0;
        _press(Flares ? ShipButton.Flare : ShipButton.Chaff);
    }

    private void Threats()
    {
        if (_rwr.LaunchWarning)
            Threatened(flares: false, _rwr.Contacts.FirstOrDefault(x => x.Launch));
        foreach (RwrDevice.Contact m in _rwr.Contacts.Where(x => x.IsMissile))
        {
            if (GodotObject.IsInstanceValid(m.Missile) && _link?.Knows(m.Missile.Shooter) == true)
                continue;                               // a friend said it fired that one
            Vector3 way = _ship.GlobalBasis * new Vector3(MathF.Sin(m.Bearing), 0, -MathF.Cos(m.Bearing));
            if (!_plumes.TryGetValue(m, out var seen))
                _plumes[m] = seen = new Queue<(double, Vector3, float)>();
            seen.Enqueue((_clock, way, m.Range));
            while (seen.Count > 1 && _clock - seen.Peek().At > 1)
                seen.Dequeue();
            (double at, Vector3 thenWay, float thenRange) = seen.Peek();
            double span = _clock - at;
            // Near enough, it sees where the missile points; further out it only has the plume's bearing and how bright it grows
            bool coming = m.Range < SightRange
                ? GodotObject.IsInstanceValid(m.Missile) &&
                  Mathf.RadToDeg((m.Missile.Velocity - _ship.LinearVelocity).AngleTo(_ship.GlobalPosition - m.Missile.GlobalPosition)) < SightCone
                : span > 0.5 && m.Range < PlumeThreatRange && m.Range < thenRange &&
                  Mathf.RadToDeg(thenWay.AngleTo(way)) / span < BearingRateThreat;
            if (coming)
                Threatened(flares: true, m);
        }
        foreach (RwrDevice.Contact gone in _plumes.Keys.Where(k => !_rwr.Contacts.Contains(k)).ToList())
            _plumes.Remove(gone);
    }

    /// <summary>
    /// The jammer, by its button (the warning receiver's program works it): on while a radar has the ship locked, and
    /// for a while after; deceiving if it can, else noise. Off the rest of the time: it would tell everyone where the
    /// ship is. One somebody else turned on is theirs to turn off.
    /// </summary>
    private void Jam(double delta)
    {
        if (_jammer == null)
            return;
        JamMode want = JamMode.Off;
        if (_rwr.LockWarning || _rwr.LaunchWarning)
            _jamFor = JamSeconds;
        else
            _jamFor -= delta;
        if (_jamFor > 0)
        {
            want = _jammer.Spec?.Deception == true ? JamMode.Deception : JamMode.Noise;
            _jamming = true;
        }
        if (_jammer.Mode == want)
            _jamming &= want != JamMode.Off;
        else if (_jamming)
            _press(ShipButton.Jammer);
    }

    private void Threatened(bool flares, RwrDevice.Contact from)
    {
        if (_left <= 0)
            Side = from == null ? (_rng.Randf() < 0.5f ? -1 : 1) : from.Bearing >= 0 ? 1 : -1;
        _left = BreakSeconds;
        Flares = flares;
        _range = from?.Range ?? 0;
    }
}
