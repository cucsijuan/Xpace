using System;
using System.Collections.Generic;

namespace Xpace.World;

/// <summary>
/// A pilot's money as the crew of one of their ships has it: all but what the pilot keeps back
/// (<see cref="PilotRecord.KeepBack"/>), and what they spend and earn is counted on the ship
/// (<see cref="CargoShipRecord.Earned"/>). What it knows of markets is what that crew has seen or heard.
/// </summary>
public sealed class ShipPurse : IAccount
{
    private readonly PilotRecord _pilot;
    private readonly CargoShipRecord _ship;

    public ShipPurse(PilotRecord pilot, CargoShipRecord ship) => (_pilot, _ship) = (pilot, ship);

    public string Name => _pilot.Name;
    public double Margin => _pilot.Margin;
    public Dictionary<string, StationNews> Known => _ship.News;

    public long Credits
    {
        get => Math.Max(0, _pilot.Credits - _pilot.KeepBack);
        set
        {
            long change = value - Credits;
            _pilot.Credits += change;
            _ship.Earned += change;
        }
    }

    /// <summary>Everyone's accounts as this ship's crew deals with them: its owner's is the purse.</summary>
    public static Func<string, IAccount> For(CargoShipRecord ship, Func<string, IAccount> account)
    {
        if (ship.Orders == "" || account(ship.Owner) is not PilotRecord pilot)
            return account;
        var purse = new ShipPurse(pilot, ship);
        return id => id == ship.Owner ? purse : account(id);
    }
}
