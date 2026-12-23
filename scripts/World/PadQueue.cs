using System;
using System.Collections.Generic;
using System.Linq;

namespace Xpace.World;

/// <summary>
/// The ships waiting for a pad at a station, in the order they asked: one line for everyone, pilots
/// (<see cref="Xpace.Space.StationRadio"/>) and the universe's ships (<see cref="CargoShips"/>) alike. A pad that comes
/// free is for the first in line it fits; whoever asks later gets one only if there are more free pads than ships ahead
/// that could use them (<see cref="Spared"/>). A pilot takes a while to answer: meanwhile the pad is kept for them
/// (<see cref="Wait.Kept"/>). It is not saved: ships that hold ask again after a load.
/// </summary>
public sealed class PadQueue
{
    public sealed class Wait
    {
        /// <summary>A ship of the universe's, by its record's id, or a pilot's radio.</summary>
        public string Who { get; init; }
        /// <summary>That pad (dock, pad) takes the ship.</summary>
        public Func<(int Dock, int Pad), bool> Fits { get; init; }
        /// <summary>It is still there, waiting.</summary>
        public Func<bool> Waits { get; init; }
        /// <summary>The pad kept for it while it confirms, or null.</summary>
        public (int Dock, int Pad)? Kept { get; set; }
    }

    private readonly List<Wait> _line = new();

    public int Count => _line.Count;

    /// <summary>Its place, from 1 (0: not in line).</summary>
    public int PlaceOf(string who) => _line.FindIndex(w => w.Who == who) + 1;

    /// <summary>To the end of the line; one already in it keeps its place.</summary>
    public Wait Join(string who, Func<(int Dock, int Pad), bool> fits, Func<bool> waits)
    {
        if (_line.Find(w => w.Who == who) is Wait there)
            return there;
        var wait = new Wait { Who = who, Fits = fits, Waits = waits };
        _line.Add(wait);
        return wait;
    }

    public void Leave(string who) => _line.RemoveAll(w => w.Who == who);

    /// <summary>
    /// Of the free pads, those a ship may have now: not one kept for another, nor those the ships ahead of it (everyone in
    /// line, if it is not) will take, one each.
    /// </summary>
    public List<(int Dock, int Pad)> Spared(IEnumerable<(int Dock, int Pad)> free, string who)
    {
        _line.RemoveAll(w => !w.Waits());
        List<(int Dock, int Pad)> left = free.ToList();
        foreach (Wait w in _line)
            if (w.Who != who && w.Kept is (int, int) kept)
                left.Remove(kept);
        foreach (Wait w in _line)
        {
            if (w.Who == who)
                break;
            int first = w.Kept != null ? -1 : left.FindIndex(p => w.Fits(p));
            if (first >= 0)
                left.RemoveAt(first);
        }
        return left;
    }
}
