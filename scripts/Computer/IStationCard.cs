namespace Xpace.Computer;

/// <summary>A card in the bus of a station's terminal (<see cref="Xpace.OnFoot.StationTerminal"/>), a child of it: worked each step round its computer.</summary>
public interface IStationCard
{
    /// <summary>The station it serves, by id; the terminal sets it.</summary>
    string Station { get; set; }

    /// <summary>Puts what the program reads in the registers and memory.</summary>
    void BeforeStep(ShipComputer computer, double delta);

    /// <summary>Acts on what the program wrote.</summary>
    void AfterStep(ShipComputer computer, double delta);
}
