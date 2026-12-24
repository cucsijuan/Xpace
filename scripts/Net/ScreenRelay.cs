using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using Godot;
using Xpace.Interiors;
using Xpace.Ship;
using Xpace.Space;

namespace Xpace.Net;

/// <summary>
/// The screens of a ship several players can be in, on every machine that has one of them inside: the ship's computer
/// runs on its owner's, which sends what each screen shows (<see cref="DisplayDevice.Contents"/>: what the program
/// wrote, not the picture) when it changes, packed. A guest's ship sends to the host, which passes it on. Under the
/// ship. The computer's own monitor isn't sent: only its owner's machine shows it.
/// </summary>
public partial class ScreenRelay : Node
{
    [Export] public double EverySeconds = 0.2;

    private ShipBody _ship;
    private DisplayDevice _display;
    private readonly Dictionary<byte, byte[][]> _sent = new();     // by machine, what each screen last sent showed
    private readonly List<byte> _aboard = new();
    private byte[][] _passing = Array.Empty<byte[]>();              // the host: what a guest's ship shows, packed
    private double _since;
    private bool _seen;
    private const int MostBytes = 0x10000;

    /// <summary>Bytes sent from here (for tests).</summary>
    public long BytesSent { get; private set; }

    public override void _Ready()
    {
        _ship = ShipBody.Of(this);
        _display = _ship.Find<DisplayDevice>();
    }

    public override void _PhysicsProcess(double delta)
    {
        if ((_since += delta) < EverySeconds)
            return;
        _since = 0;
        if (SessionNode.Instance is not { Active: true, Session: Session session } node || node.IdOf(_ship) is not ushort id)
            return;
        bool passing = NetBody.IsPuppet(_ship);
        bool seen = passing && ShipInterior.Shown is ShipInterior shown && shown.Ship == _ship;
        if (seen && !_seen)
            for (byte i = 0; i < _passing.Length; i++)
                Draw(i);                        // what came before this machine's player was looking
        _seen = seen;
        if (passing && !session.IsHost)
            return;
        Aboard(session, passing ? NetIds.Owner(id) : session.LocalPeer);
        foreach (byte gone in new List<byte>(_sent.Keys))
            if (!_aboard.Contains(gone))
                _sent.Remove(gone);
        if (_aboard.Count == 0)
            return;
        for (int screen = 0; screen < _display.Count; screen++)
        {
            byte[] shows = passing ? screen < _passing.Length ? _passing[screen] : null : _display.Contents(screen);
            byte[] packed = passing ? shows : null;
            foreach (byte peer in _aboard)
            {
                if (!_sent.TryGetValue(peer, out byte[][] had))
                    _sent[peer] = had = new byte[_display.Count][];
                if (shows == null || shows.Length == 0 || had[screen] != null && had[screen].AsSpan().SequenceEqual(shows))
                    continue;
                had[screen] = shows;
                packed ??= Pack(shows);
                session.SendScreen(peer, id, (byte)screen, packed);
                BytesSent += packed.Length;
            }
        }
    }

    // The machines with a player inside the ship: a guest sends once, to the host, if there is anyone
    private void Aboard(Session session, byte owner)
    {
        _aboard.Clear();
        for (byte peer = 0; peer < 16; peer++)
            if (peer != owner && peer != session.LocalPeer && session.WalkerOf(peer) is { Inside: true } w && StationRadio.Called(w.Station)?.GetParent() == _ship)
            {
                if (session.IsHost)
                    _aboard.Add(peer);
                else if (!_aboard.Contains(Session.HostPeer))
                    _aboard.Add(Session.HostPeer);
            }
    }

    /// <summary>What a screen shows, from the ship's owner (or the host, for it).</summary>
    public void Arrived(byte screen, byte[] packed)
    {
        if (screen >= _display.Count || !NetBody.IsPuppet(_ship))
            return;
        if (_passing.Length == 0)
            _passing = new byte[_display.Count][];
        _passing[screen] = packed;
        if (_seen)
            Draw(screen);
    }

    private void Draw(byte screen)
    {
        if (_passing[screen] is byte[] packed && Unpack(packed, MostBytes) is byte[] shows)
            _display.Show(screen, shows);
    }

    private static byte[] Pack(byte[] bytes)
    {
        var to = new MemoryStream();
        using (var z = new DeflateStream(to, CompressionLevel.Fastest, leaveOpen: true))
            z.Write(bytes);
        return to.ToArray();
    }

    // Null: damaged, or more than a screen can hold
    private static byte[] Unpack(byte[] packed, int most)
    {
        try
        {
            using var z = new DeflateStream(new MemoryStream(packed), CompressionMode.Decompress);
            var to = new MemoryStream();
            var part = new byte[4096];
            for (int n; (n = z.Read(part)) > 0;)
            {
                to.Write(part, 0, n);
                if (to.Length > most)
                    return null;
            }
            return to.ToArray();
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }
}
