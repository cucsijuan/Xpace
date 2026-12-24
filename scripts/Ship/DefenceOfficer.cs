using System.Collections.Generic;
using System.Linq;
using Godot;
using Xpace.Interiors;
using Xpace.Space;
using Xpace.World;

namespace Xpace.Ship;

/// <summary>
/// One of the crew at the first officer's post minds the ship's defences (<see cref="ThreatWatch"/>), as good as they
/// are at it, on the panel's buttons (<see cref="ShipBody.PressButton"/>). With nobody of the crew there it does
/// nothing: a player at the post, or whoever flies the ship, presses them. Under the ship; runs where the ship does.
/// </summary>
public partial class DefenceOfficer : Node
{
    /// <summary>The post it is (<c>ShipSpec.Posts</c>).</summary>
    [Export] public string Post = CrewPost.FirstOfficer;

    /// <summary>Who is at it now, or null.</summary>
    public PersonRecord Working { get; private set; }

    /// <summary>What they watch, or null: nobody there.</summary>
    public ThreatWatch Watch { get; private set; }

    private const int RestSteps = 10;                   // a button comes up before it is pressed again

    private readonly Dictionary<ShipButton, int> _rests = new();
    private readonly RandomNumberGenerator _rng = new() { Seed = 9001 };
    private ShipBody _ship;
    private double _sinceLook = 1;

    public override void _Ready()
    {
        _ship = ShipBody.Of(this);
        ProcessPhysicsPriority = -10;                   // the hands move before the ship's step
    }

    public override void _PhysicsProcess(double delta)
    {
        if ((_sinceLook += delta) > 0.5)
        {
            _sinceLook = 0;
            PersonRecord now = Net.NetBody.IsPuppet(_ship) ? null : _ship.People?.PersonAt(Post);
            if (now != Working)
            {
                Working = now;
                Watch = null;
            }
            if (Working != null && Watch == null)
            {
                Watch = new ThreatWatch(_ship, _ship.Device<RwrDevice>(), _ship.Device<JammerDevice>(), _ship.GetChildren().OfType<Datalink>().FirstOrDefault(), _rng, Press);
                Watch.WorkedBy(Crews.LevelsAt(Working, Crews.PlacesOf(_ship.Spec).FirstOrDefault(p => p.Post?.Id == Post)?.Post));
            }
        }
        if (Watch == null || _ship.Wrecked || _ship.Dormant)
            return;
        foreach (ShipButton b in _rests.Keys.ToList())
            if (--_rests[b] <= 0)
                _rests.Remove(b);
        Watch.Look(delta);
        if (Watch.Breaking)
            Watch.Counter(delta);
    }

    private void Press(ShipButton button)
    {
        if (_rests.TryAdd(button, RestSteps))
            _ship.PressButton(button);
    }
}
