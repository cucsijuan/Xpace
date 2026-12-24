using System.Linq;

namespace Xpace.World;

/// <summary>Something that happened to what a pilot owns while they were elsewhere.</summary>
public sealed class NoticeRecord
{
    public double Clock { get; set; }
    public string Text { get; set; } = "";
    /// <summary>Where it happened (a station, or a sector; neither: nowhere in particular), and when word of it gets to the pilot (below 0: not worked out yet).</summary>
    public string Station { get; set; } = "";
    public string Sector { get; set; } = "";
    public double Arrives { get; set; }
}

/// <summary>What pilots are told of their people and ships (<see cref="PilotRecord.Notices"/>): who walked out, a ship lost, one ready.</summary>
public static class Notices
{
    /// <summary>How many a pilot keeps, the oldest going first.</summary>
    public const int Kept = 20;

    /// <summary>Tells an owner, if it is a pilot. In the text {0} is the station's name. Word takes its time to come from another sector (<see cref="FleetNet"/>).</summary>
    public static void Tell(UniverseState state, string owner, string text, string station = "", string sector = "")
    {
        if (!Staff.IsPilot(owner) || !state.Pilots.TryGetValue(Staff.ActorOf(owner), out PilotRecord pilot))
            return;
        string name = station == "" ? "" : Universe.Current?.NameOf(station) ?? station;
        pilot.Notices.Add(new NoticeRecord { Clock = state.Clock, Text = text.Replace("{0}", name), Station = station, Sector = sector, Arrives = station != "" || sector != "" ? -1 : state.Clock });
        if (pilot.Notices.Count > Kept)
            pilot.Notices.RemoveRange(0, pilot.Notices.Count - Kept);
        Changed(owner);
    }

    /// <summary>A pilot's money or notices changed out of their sight: their machine gets the record again.</summary>
    public static void Changed(string owner)
    {
        if (Staff.IsPilot(owner))
            Contracts.Touched.Add(Staff.ActorOf(owner));
    }
}
