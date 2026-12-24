namespace Xpace.Ship;

/// <summary>
/// The pilot's stick, throttle and buttons, wherever they come from (mouse,
/// keyboard, joystick). Axes go from -1 to 1. Pitch up, roll right, yaw
/// right, right and up are positive; a negative throttle is reverse.
/// </summary>
public struct PilotControls
{
    public float Pitch, Roll, Yaw;
    public float Right, Up, Throttle;
    public bool AssistButton;
    public bool BoostButton;
    public bool Trigger;            // primary fire
    public bool TargetAhead;
    public bool NextTarget;
    public bool NextWeapon;         // cycles the weapons (Elite's next fire group)
    public bool Chaff;              // the countermeasures dispenser
    public bool Flare;
    public bool SafeButton;         // FLIGHT's safe turns, on and off
    public bool PipSystems;         // the power distributor: a pip to systems, engines, weapons, or even them out
    public bool PipEngines;
    public bool PipWeapons;
    public bool PipReset;
    public bool HeatSink;
    public bool Jammer;             // the jammer: off, noise, deception, off
    public bool Parking;            // FLIGHT's parking mode, on and off
    public bool Cruise;             // the cruise generator, on and off
    public bool Jettison;           // the hold's release: everything goes out
    public bool Interdict;          // the interdictor, on and off
    public bool TuneUp, TuneDown;   // the generator's frequency, against an interdictor's beam

    /// <summary>A button down in this step.</summary>
    public void Press(ShipButton button)
    {
        switch (button)
        {
            case ShipButton.Chaff: Chaff = true; break;
            case ShipButton.Flare: Flare = true; break;
            case ShipButton.Jammer: Jammer = true; break;
            case ShipButton.HeatSink: HeatSink = true; break;
            case ShipButton.PipSystems: PipSystems = true; break;
            case ShipButton.PipEngines: PipEngines = true; break;
            case ShipButton.PipWeapons: PipWeapons = true; break;
            case ShipButton.PipReset: PipReset = true; break;
            case ShipButton.Cruise: Cruise = true; break;
            case ShipButton.Interdict: Interdict = true; break;
            case ShipButton.Boost: BoostButton = true; break;
            case ShipButton.Assist: AssistButton = true; break;
            case ShipButton.Parking: Parking = true; break;
            case ShipButton.TargetAhead: TargetAhead = true; break;
            case ShipButton.NextTarget: NextTarget = true; break;
            case ShipButton.NextWeapon: NextWeapon = true; break;
        }
    }
}

/// <summary>
/// A button of the ship that is on a panel, for whoever sits at it (<see cref="ShipBody.PressButton"/>): the pilot's
/// own, by name, and the switches of its sensors.
/// </summary>
public enum ShipButton : byte
{
    None, Chaff, Flare, Jammer, HeatSink, PipSystems, PipEngines, PipWeapons, PipReset, Cruise, Interdict, Boost, Assist, Parking,
    TargetAhead, NextTarget, NextWeapon,
    /// <summary>The radar, the warning receiver, the radio: on or off.</summary>
    RadarPower, WarningPower, RadioPower,
}
