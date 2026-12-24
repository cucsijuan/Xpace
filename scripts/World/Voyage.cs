using System;
using System.Linq;
using System.Collections.Generic;
using Godot;
using Xpace.Ship;

namespace Xpace.World;

/// <summary>
/// How long a ship takes on a straight way through a sector, from its real numbers: at each point it flies at the top
/// its hull and generator give there, thinned by the medium near masses, with a station's speed limit near it.
/// </summary>
public static class Voyage
{
    private const float Step = 200, CruiseCap = 4096;

    /// <summary>A sector's masses (place and reach) and speed limits (place, radius and limit).</summary>
    public sealed class Space
    {
        public List<(Vector3 At, float Reach)> Masses = new();
        public List<(Vector3 At, float Radius, float Limit)> Limits = new();
        /// <summary>Protected zones: nobody starts a fight in one, nor reaches into one from outside.</summary>
        public List<(Vector3 At, float Radius)> Zones = new();

        public bool Protected(Vector3 point) => Zones.Any(z => z.At.DistanceTo(point) <= z.Radius);
        /// <summary>Fixed interdictors: they aren't in a way's times, they work on the ships as they pass (<see cref="Interdiction"/>).</summary>
        public List<(Vector3 At, InterdictorSpec Spec)> Beams = new();
    }

    /// <summary>
    /// A straight way reckoned once, step by step, to be asked over and over where a ship on it is
    /// (<see cref="Along"/>): the time each step begins and how fast it goes in it.
    /// </summary>
    public sealed class Chart
    {
        public readonly float Mass;
        private readonly Vector3 _a, _b;
        private readonly float _length;
        private readonly double[] _begins;
        private readonly float[] _tops;

        public Chart(Space space, Vector3 a, Vector3 b, ShipSpec hull, float mass, GeneratorSpec generator, float engineThrust, float cap = 0)
        {
            (Mass, _a, _b, _length) = (mass, a, b, a.DistanceTo(b));
            int steps = Mathf.CeilToInt(_length / Step);
            _begins = new double[steps + 1];
            _tops = new float[steps];
            for (int i = 0; i < steps; i++)
            {
                float d = i * Step;
                _tops[i] = Top(space, a.Lerp(b, d / _length), hull, mass, generator, engineThrust, cap);
                _begins[i + 1] = _begins[i] + Mathf.Min(Step, _length - d) / _tops[i];
            }
        }

        /// <summary>Where a ship on that way is so many seconds out, and how fast it goes there.</summary>
        public (Vector3 At, float Speed) Along(double after)
        {
            if (after >= _begins[^1])
                return (_b, _tops.Length > 0 ? _tops[^1] : 0);
            int i = Array.BinarySearch(_begins, after);
            i = i < 0 ? ~i - 1 : i;
            float d = i * Step, stretch = Mathf.Min(Step, _length - d);
            double share = (after - _begins[i]) / (_begins[i + 1] - _begins[i]);
            return (_a.Lerp(_b, Mathf.Min(1, (d + stretch * (float)share) / _length)), _tops[i]);
        }
    }

    public static double Seconds(Space space, Vector3 a, Vector3 b, ShipSpec hull, float mass, GeneratorSpec generator, float engineThrust, float cap = 0)
    {
        double seconds = 0;
        float length = a.DistanceTo(b);
        for (float d = 0; d < length; d += Step)
            seconds += Mathf.Min(Step, length - d) / Top(space, a.Lerp(b, d / length), hull, mass, generator, engineThrust, cap);
        return seconds;
    }

    /// <summary>The medium's density at a point of a sector.</summary>
    public static float Density(Space space, Vector3 at)
    {
        float density = 1;
        foreach ((Vector3 massAt, float reach) in space.Masses)
            density += Xpace.Space.MediumMass.Adds(reach, massAt.DistanceSquaredTo(at));
        return density;
    }

    /// <summary>The top speed a ship can hold in a medium of that density: its generator's while it can thin it, else its engine's.</summary>
    public static float TopAt(float density, ShipSpec hull, float mass, GeneratorSpec generator, float engineThrust) =>
        density < generator.Thinning
            ? Mathf.Min(hull.TopSpeed(generator.Push * hull.Mass / mass, hull.VeilDrag * density / generator.Thinning), CruiseCap)
            : hull.TopSpeed(engineThrust * hull.Mass / mass);

    private static float Top(Space space, Vector3 at, ShipSpec hull, float mass, GeneratorSpec generator, float engineThrust, float cap)
    {
        float top = TopAt(Density(space, at), hull, mass, generator, engineThrust);
        foreach ((Vector3 limitAt, float radius, float limit) in space.Limits)
            if (limitAt.DistanceTo(at) < radius)
                top = Mathf.Min(top, limit);
        return cap > 0 ? Mathf.Min(top, cap) : top;
    }
}
