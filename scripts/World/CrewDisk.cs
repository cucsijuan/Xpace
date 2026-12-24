using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using Xpace.Computer;

namespace Xpace.World;

/// <summary>
/// The software pilots give the crews of their ships: a copy of the diskette of the ship they fly, kept as the files on
/// it that aren't the factory's (<see cref="UniverseState.CrewDisks"/>). A ship of theirs boots the factory's diskette
/// with those files on it (<see cref="Boot"/>), so what they programmed flies and shoots for whoever is at the controls.
/// From a guest's machine it goes to the host in parts.
/// </summary>
public static class CrewDisk
{
    public const string Topic = "crew_disk";

    /// <summary>The most a diskette's own files may take, compressed: more than that isn't taken.</summary>
    public const int MostBytes = 256 * 1024;

    private const int PartCharacters = 700;

    private sealed class Part
    {
        public int Index { get; set; }
        public int Count { get; set; }
        public string Data { get; set; } = "";
    }

    private static readonly Dictionary<string, string[]> Arriving = new();

    /// <summary>The files in the root of a diskette that another hasn't, or has different.</summary>
    public static Dictionary<string, byte[]> Changes(byte[] disk, byte[] factory)
    {
        var changed = new Dictionary<string, byte[]>();
        foreach (string name in FatDisk.Names(disk))
            if (FatDisk.Read(disk, name) is byte[] bytes && !(FatDisk.Read(factory, name) is byte[] old && old.AsSpan().SequenceEqual(bytes)))
                changed[name] = bytes;
        return changed;
    }

    /// <summary>The diskette a ship of an owner's boots: null, the factory's, for anyone who gave their crews nothing.</summary>
    public static byte[] Boot(string owner, UniverseState state, byte[] factory)
    {
        if (!Staff.IsPilot(owner) || !state.CrewDisks.TryGetValue(Staff.ActorOf(owner), out Dictionary<string, byte[]> files) || files.Count == 0)
            return null;
        var disk = (byte[])factory.Clone();
        foreach ((string name, byte[] bytes) in files)
            if (!FatDisk.Write(disk, name, bytes))
                return null;
        return disk;
    }

    /// <summary>This machine's pilot gives their crews a copy of a diskette. False: there is too much on it.</summary>
    public static bool Give(byte[] disk, byte[] factory)
    {
        if (Universe.Current is not Universe universe || Parts(disk, factory) is not List<string> parts)
            return false;
        foreach (string part in parts)
            universe.Ask(Topic, part);
        return true;
    }

    /// <summary>What goes to the universe's owner, each part one request (null: too much).</summary>
    public static List<string> Parts(byte[] disk, byte[] factory)
    {
        string text = Pack(Changes(disk, factory));
        if (text.Length > MostBytes)
            return null;
        int count = Math.Max(1, (text.Length + PartCharacters - 1) / PartCharacters);
        return Enumerable.Range(0, count).Select(i => JsonSerializer.Serialize(new Part { Index = i, Count = count, Data = text[(i * PartCharacters)..Math.Min(text.Length, (i + 1) * PartCharacters)] })).ToList();
    }

    /// <summary>The universe's owner takes in a pilot's diskette, a part at a time.</summary>
    public static string Desk(string pilot, string text)
    {
        Part part;
        try
        {
            part = JsonSerializer.Deserialize<Part>(text);
        }
        catch (JsonException)
        {
            return null;
        }
        if (part?.Data == null || part.Count < 1 || part.Count > MostBytes / PartCharacters + 1 || part.Index < 0 || part.Index >= part.Count)
            return null;
        if (part.Index == 0 || !Arriving.TryGetValue(pilot, out string[] parts) || parts.Length != part.Count)
            Arriving[pilot] = parts = new string[part.Count];
        parts[part.Index] = part.Data;
        if (parts.Any(p => p == null))
            return null;
        Arriving.Remove(pilot);
        if (Unpack(string.Concat(parts)) is not Dictionary<string, byte[]> files)
            return null;
        Universe.Current.State.CrewDisks[pilot] = files;
        Universe.Current.Touch();
        return files.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    private static string Pack(Dictionary<string, byte[]> files)
    {
        using var packed = new MemoryStream();
        using (var zip = new BrotliStream(packed, CompressionLevel.Optimal, leaveOpen: true))
            JsonSerializer.Serialize(zip, files);
        // '+' would be written as six characters in the request
        return Convert.ToBase64String(packed.ToArray()).Replace('+', '-');
    }

    // Never more than a diskette holds, whatever a guest sends
    private static Dictionary<string, byte[]> Unpack(string text)
    {
        try
        {
            using var zip = new BrotliStream(new MemoryStream(Convert.FromBase64String(text.Replace('-', '+'))), CompressionMode.Decompress);
            var all = new MemoryStream();
            var buffer = new byte[8192];
            for (int n; (n = zip.Read(buffer)) > 0;)
            {
                all.Write(buffer, 0, n);
                if (all.Length > 3 * 1024 * 1024)
                    return null;
            }
            return JsonSerializer.Deserialize<Dictionary<string, byte[]>>(all.ToArray());
        }
        catch (Exception e) when (e is FormatException or InvalidDataException or JsonException or InvalidOperationException)
        {
            return null;
        }
    }
}
