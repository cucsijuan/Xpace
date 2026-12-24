using System.Linq;
using Godot;
using Xpace.Interiors;
using Xpace.Ship;
using Xpace.Space;

namespace Xpace.Debug;

/// <summary>
/// To try a ship one can walk in: the game as it is, with a transport off the station and the player's fighter docked
/// in its hangar, an operator at the desk. Not in the game's own universe: big ships aren't sold anywhere yet. Run
/// scenes/debug/big_ship_trial.tscn (F6 in the editor). Nothing of it is saved.
/// </summary>
public partial class BigShipTrial : Node
{
    [Export] public PackedScene Game;
    [Export] public PackedScene BigShip;
    /// <summary>Where it is, from where the player starts (m).</summary>
    [Export] public Vector3 Away = new(0, 600, 1500);
    /// <summary>Somebody at the operator's desk; off, the hangar opens to nobody until the player stands at it.</summary>
    [Export] public bool Operator = true;
    /// <summary>One of the crew at the first officer's post, minding the defences; off, the post is free.</summary>
    [Export] public bool Officer = true;
    /// <summary>The player starts docked in it (else in their ship where the game starts it).</summary>
    [Export] public bool Aboard = true;

    public ShipBody Ship { get; private set; }

    public override void _Ready()
    {
        var game = Game.Instantiate<SectorHost>();
        AddChild(game);
        CallDeferred(MethodName.Bring, game);
    }

    private async void Bring(SectorHost game)
    {
        for (int i = 0; i < 10; i++)
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        ShipBody mine = game.Ship;
        Ship = BigShip.Instantiate<ShipBody>();
        Ship.Position = mine.GlobalPosition + Away;
        game.Sector.AddChild(Ship);
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        if (Operator)
            Ship.People.Enlist(DutyPost.DockingOperator, World.PilotRecord.OwnerPrefix + World.Universe.Current.LocalPilotId);
        if (Officer)
            Ship.People.Enlist(World.CrewPost.FirstOfficer, World.PilotRecord.OwnerPrefix + World.Universe.Current.LocalPilotId);
        if (Aboard)
        {
            mine.Holder = null;
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            Ship.GetChildren().OfType<StationRadio>().First().Berth(mine.Device<RadioDevice>());
        }
    }
}
