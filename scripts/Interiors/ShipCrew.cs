using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using Godot;
using Xpace.Net;
using Xpace.OnFoot;
using Xpace.Ship;
using Xpace.Space;
using Xpace.World;

namespace Xpace.Interiors;

/// <summary>
/// Who is aboard a ship one can walk in, joined to what is seen of it: the rules are <see cref="Crews"/>', this keeps
/// them and the ship's rooms saying the same.
///
///   - The universe's owner sees which players are aboard (on foot in it, or in a ship on its pads) and in which room,
///     and puts them on the ship's list or takes them off it.
///   - Every machine asks for the post its own player is at: the seat of the controls, a <see cref="DutyPost"/>'s desk.
///   - The crew at a post are shown at it (<see cref="DutyPost.Crewed"/>), on every machine.
///   - The ship lost, those of its crew who can get to an escape pod leave in it (<see cref="Escapes"/>); the rest are lost with it.
///
/// A ship on a record has its people there (<see cref="Universe.CrewOf(Node3D)"/>); one on none keeps them here.
/// </summary>
public partial class ShipCrew : Node, ICrewed
{
    [Export] public double LookEverySeconds = 0.25;
    /// <summary>A guest asks again after this long when nobody has told it who is aboard, or its player isn't yet where they are.</summary>
    [Export] public double AskEverySeconds = 1;
    /// <summary>The room of a post that isn't in the interior.</summary>
    [Export] public string HangarRoom = "hangar";

    public List<CrewMember> Aboard { get; } = new();
    [JsonIgnore] public ShipSpec Spec => _ship?.Spec;

    private ShipBody _ship;
    private ShipInterior _interior;
    private DutyPost[] _desks = System.Array.Empty<DutyPost>();
    private bool _insideToo;
    private double _sinceLook, _sinceAsk = 1e9;
    private bool _lost;

    public override void _Ready()
    {
        _ship = ShipBody.Of(this);
        _ship.People = this;
        _interior = _ship.Find<ShipInterior>();
        Desks();
    }

    // The posts to be seen at: the interior's once it is made
    private void Desks()
    {
        _insideToo = _interior?.Root != null;
        _desks = _ship.FindChildren("*", "", true, false).OfType<DutyPost>().ToArray();
    }

    private ushort? Id => SessionNode.Instance?.IdOf(_ship);

    /// <summary>The ship's people as this machine knows them, or null (a guest not told yet).</summary>
    public List<CrewMember> Known => Universe.Current is not Universe u ? null
        : u.IsGuest ? Id is ushort id ? u.CrewSeen(id) : null : u.CrewOf(_ship)?.Aboard;

    /// <summary>Whether that place, or any of that post, is free for this machine's player.</summary>
    public bool FreeForMe(string post) =>
        Known is not { } people || people.All(m => m.Actor == Universe.Current.LocalPilotId || !IsAt(m, post));

    private bool IsAt(CrewMember m, string post) => m.At != "" && (m.At == post || Crews.PlaceOf(Spec, m.At)?.Post?.Id == post);

    private static bool IsCrew(CrewMember m) => m.Actor.StartsWith(PersonRecord.OwnerPrefix);

    /// <summary>
    /// Someone new for a post, at it from now on (the universe's owner only): hired as the universe's people are where it
    /// has any, else somebody ordinary. Null if the post is taken, or the hull has none like it.
    /// </summary>
    public PersonRecord Enlist(string post, string employer = "")
    {
        if (Universe.Current is not { IsGuest: false } universe || universe.CrewOf(_ship) is not ICrewed crewed ||
            Crews.PlacesOf(crewed.Spec).FirstOrDefault(p => p.Post?.Id == post && Crews.At(crewed, p.Id) == null) is not CrewPlace place)
            return null;
        PersonRecord person = Crews.Hire(universe.State, universe.Population, employer);
        if (person == null)
        {
            person = new PersonRecord
            {
                Id = $"{PersonRecord.OwnerPrefix}c{++universe.State.CrewEver}", Line = -1, Livelihood = nameof(Livelihood.Crew), Employer = employer, First = "Sam", Last = "Reyes",
            };
            universe.State.People[person.Id] = person;
        }
        Crews.Board(crewed, person.Id, place.Id).Compartment = place.Post.Room;
        Crews.Take(crewed, place.Id, person.Id);
        Told();
        return person;
    }

    /// <summary>After any change to the ship's people here (the universe's owner): it shows, and the other machines are told.</summary>
    public void Told()
    {
        if (Id is ushort id && Universe.Current is { IsGuest: false } universe)
            universe.TellCrew(id);
        ShowThem();
    }

    public override void _PhysicsProcess(double delta)
    {
        _sinceAsk += delta;
        if ((_sinceLook += delta) < LookEverySeconds || Universe.Current is not Universe universe)
            return;
        _sinceLook = 0;
        bool down = _ship.Wrecked || _ship.ShownDestroyed;
        if (!universe.IsGuest && universe.CrewOf(_ship) is ICrewed crewed)
        {
            if (down && !_lost)
            {
                if (Escapes.Abandon(universe.State, crewed, Owner(universe, crewed), "", Escapes.WreckOf(_ship), universe.Book, universe.Account, _ship.PodsGone).Count > 0)
                    universe.Touch();
                Crews.Lost(universe.State, crewed);
                Told();
            }
            else if (!down && See(universe, crewed))
                Told();
        }
        _lost = down;
        if (!down)
            Mine(universe);
        ShowThem();
    }

    // ---------- the universe's owner: the players aboard ----------

    private bool See(Universe universe, ICrewed crewed)
    {
        var here = new Dictionary<string, string>();        // by player, their room
        if (MyRoom() is string mine)
            here[universe.LocalPilotId] = mine;
        if (SessionNode.Instance is { Session: { IsHost: true } session } node)
            foreach (byte peer in universe.Peers)
                if (universe.PilotOfPeer(peer) is string id)
                {
                    if (session.WalkerOf(peer) is WalkerState w && StationRadio.Called(w.Station)?.GetParent() == _ship)
                        here[id] = RoomAt(w.Inside, w.Position);
                    else if (node.NodeOf(NetIds.PlayerShip(peer)) is ISolidShip theirs && theirs.Carrier == _ship && session.WalkerOf(peer) == null)
                        here[id] = HangarRoom;
                }
        bool changed = crewed.Aboard.RemoveAll(m => !IsCrew(m) && !here.ContainsKey(m.Actor)) > 0;
        foreach ((string player, string room) in here)
        {
            changed |= Crews.Member(crewed, player) == null;
            CrewMember member = Crews.Board(crewed, player);
            changed |= member.Compartment != room;
            member.Compartment = room;
        }
        return changed;
    }

    // Whose people they are: who pays them, or their own masters
    private static string Owner(Universe universe, ICrewed crewed) =>
        crewed.Aboard.Where(IsCrew).Select(m => universe.State.People.GetValueOrDefault(m.Actor)).Where(p => p != null)
            .Select(p => p.Employer != "" ? p.Employer : p.Id).FirstOrDefault() ?? "";

    private string RoomAt(bool inside, Vector3 at) => inside ? _interior?.At(at)?.Id ?? "" : HangarRoom;

    // The room this machine's player is in, or null: not aboard
    private string MyRoom()
    {
        Walker walker = Walker.Local;
        if (_interior != null && ShipInterior.Shown == _interior)
            return walker != null && IsInstanceValid(walker) && _interior.IsAncestorOf(walker) ? RoomAt(true, walker.Position)
                : _interior.World.GetCamera3D() is Camera3D eye ? RoomAt(true, eye.GlobalPosition) : "";
        if (walker != null && IsInstanceValid(walker))
            return ShipBody.Of(walker) == _ship ? HangarRoom : null;
        return SectorHost.Current?.Ship is ShipBody own && own != _ship && own.Carrier == _ship ? HangarRoom : null;
    }

    // ---------- this machine's player ----------

    private void Mine(Universe universe)
    {
        List<CrewMember> people = Known;
        CrewMember me = people?.FirstOrDefault(m => m.Actor == universe.LocalPilotId);
        string post = people == null || me == null ? null : MyPost();
        string place = post is null or "" ? "" : Crews.PlacesOf(Spec).FirstOrDefault(p => p.Post?.Id == post && people.All(m => m == me || m.At != p.Id))?.Id ?? "";
        bool settled = people != null && (me != null ? me.At == place : MyRoom() == null);
        if (settled)
            return;
        if (!universe.IsGuest)
        {
            if (me != null && universe.CrewOf(_ship) is ICrewed crewed && (place == "" ? Crews.Leave(crewed, me.Actor) : Crews.Take(crewed, place, me.Actor)))
                Told();
        }
        else if (_sinceAsk >= AskEverySeconds && Id is ushort id)
        {
            _sinceAsk = 0;
            if (me == null)
                Crews.AskAboard(id);
            else if (place == "")
                Crews.AskLeave(id);
            else
                Crews.AskTake(id, place);
        }
    }

    /// <summary>The one of the crew at a post, or null (nobody, a player, or the universe is another machine's).</summary>
    public PersonRecord PersonAt(string post) =>
        Universe.Current is { IsGuest: false } universe && Known?.FirstOrDefault(m => IsCrew(m) && IsAt(m, post)) is CrewMember m ? universe.State.People.GetValueOrDefault(m.Actor) : null;

    /// <summary>A player is at a post with the ship's panels at hand, as the list has it (the universe's owner).</summary>
    public bool AtPanels(string player) =>
        Known?.FirstOrDefault(m => m.Actor == player) is CrewMember m && m.At != "" && Crews.PlaceOf(Spec, m.At)?.Post?.AtPanels == true;

    // The post this machine's player is at, or ""
    private string MyPost()
    {
        if (ShipInterior.Shown == _interior && _interior?.Seats.FirstOrDefault(s => s.Taken) is ShipSeat seat)
            return seat.Post;
        return _desks.FirstOrDefault(d => d.People().Any(p => p == Walker.Local))?.Post ?? "";
    }

    // ---------- shown ----------

    private void ShowThem()
    {
        if (!_insideToo && _interior?.Root != null)
            Desks();
        List<CrewMember> people = Known;
        foreach (DutyPost desk in _desks)
        {
            bool on = !_ship.Wrecked && people != null && people.Any(m => IsCrew(m) && IsAt(m, desk.Post));
            if (desk.Crewed != on)
                desk.Crewed = on;
        }
    }
}
