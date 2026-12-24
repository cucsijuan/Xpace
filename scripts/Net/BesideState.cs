using System;
using System.Collections.Generic;
using Godot;

namespace Xpace.Net;

/// <summary>
/// Where a ship is beside a big one with a hangar, in the big one's frame: coming in, on a pad's clamps, or leaving.
/// Every machine shows other machines' ships a moment late, and a moment is many metres for two ships under way: by
/// their snapshots alone, a fighter docked in a flying hangar would hang behind it. By this it is where its owner has
/// it, whatever the big ship does here. It goes with the snapshots, which still say everything else.
/// </summary>
public struct BesideState
{
    public ushort Ship;
    /// <summary>The big ship.</summary>
    public ushort Carrier;
    /// <summary>The sender's tick when it was so.</summary>
    public uint Tick;
    /// <summary>On one of its pads' clamps.</summary>
    public bool Held;
    public Vector3 Position;
    public Quaternion Turn;
    /// <summary>Metres a second, in the big ship's frame.</summary>
    public Vector3 Velocity;

    public const int Bytes = 2 + 2 + 4 + 1 + 12 + 16 + 12;

    public byte[] ToBytes()
    {
        var body = new List<byte>(Bytes);
        body.AddRange(BitConverter.GetBytes(Ship));
        body.AddRange(BitConverter.GetBytes(Carrier));
        body.AddRange(BitConverter.GetBytes(Tick));
        body.Add((byte)(Held ? 1 : 0));
        foreach (float f in new[] { Position.X, Position.Y, Position.Z, Turn.X, Turn.Y, Turn.Z, Turn.W, Velocity.X, Velocity.Y, Velocity.Z })
            body.AddRange(BitConverter.GetBytes(f));
        return body.ToArray();
    }

    /// <summary>A state from its bytes, or null if they aren't one.</summary>
    public static BesideState? Read(byte[] bytes)
    {
        if (bytes.Length != Bytes)
            return null;
        float F(int i) => BitConverter.ToSingle(bytes, 9 + i * 4);
        var s = new BesideState
        {
            Ship = BitConverter.ToUInt16(bytes, 0), Carrier = BitConverter.ToUInt16(bytes, 2), Tick = BitConverter.ToUInt32(bytes, 4),
            Held = bytes[8] != 0, Position = new Vector3(F(0), F(1), F(2)), Turn = new Quaternion(F(3), F(4), F(5), F(6)),
            Velocity = new Vector3(F(7), F(8), F(9)),
        };
        if (s.Ship == s.Carrier || !s.Position.IsFinite() || !s.Velocity.IsFinite() || !s.Turn.IsFinite() || s.Turn.LengthSquared() < 0.5f)
            return null;
        s.Turn = s.Turn.Normalized();
        return s;
    }
}
