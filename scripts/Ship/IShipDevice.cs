namespace Xpace.Ship;

/// <summary>
/// A device on the ship's bus, below the ship in the scene. Each physics
/// step the ship calls <see cref="BeforeStep"/> on every device, runs the
/// computer, then calls <see cref="AfterStep"/>.
/// </summary>
public interface IShipDevice
{
    /// <summary>Put what the program will read into the registers (and memory windows).</summary>
    void BeforeStep(ShipBody ship, double delta);

    /// <summary>Act on what the program wrote.</summary>
    void AfterStep(ShipBody ship, double delta);
}

/// <summary>Where the devices with memory windows keep them: segment D000h, above the video memory.</summary>
public static class ShipMemory
{
    public const ushort Segment = 0xD000;
    public const int Base = Segment << 4;
    public const ushort Contacts = 0x1000, Track = 0x1100;               // the radar's picture
    public const ushort Screens = 0x1200;                                 // the display card's screen table; screens from 2000h
    public const ushort Rwr = 0x1300;                                     // the warning receiver's emitters
    public const ushort Ratings = 0x1400;                                 // the thrusters' whole rating plate
    public const ushort Radios = 0x1500, Laws = 0x1600, Messages = 0x1700; // the radio's contacts, the laws it holds, what it heard
    public const ushort Pad = 0x1900;                                     // the landing pad's guidance, as the radio hears it
    public const ushort Cargo = 0x1A00;                                   // what the hold carries
    public const ushort Turret = 0x1B00;                                  // the turret's magazine
    public const ushort Scan = 0x1C00;                                    // what the cargo scanner read
    public const ushort Transponder = 0x1D00;                             // the callsign a program has the radio send
    public const ushort Fleet = 0xE000;                                   // the fleet card's window, above the screens
}
