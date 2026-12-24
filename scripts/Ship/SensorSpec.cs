using Godot;

namespace Xpace.Ship;

/// <summary>
/// A model of sensor set (a .tres per model, in assets/ship/sensors): the radar (<see cref="RadarDevice"/>), the
/// warning receiver (<see cref="RwrDevice"/>) and the radio (<see cref="RadioDevice"/>), which come together.
/// </summary>
[GlobalClass]
public partial class SensorSpec : Xpace.Space.Outfit
{
    public SensorSpec() => Model = "SR-1";

    public override string About => "Radar, warning receiver and radio";
    public override string Details => $"Sees a fighter from {DetectionRange / 1000:0.#} km, radio to {RadioRange / 1000:0} km";

    [ExportGroup("Radar")]
    [Export] public float ConeDegrees = 60f;
    [Export] public double SweepSeconds = 0.5;
    [Export] public float DetectionRange = 8000f;
    [Export] public float BeamwidthDegrees = 2.5f;
    /// <summary>Metres.</summary>
    [Export] public float RangeResolution = 15f;
    /// <summary>m/s, Doppler.</summary>
    [Export] public float VelocityResolution = 8f;

    [ExportGroup("Warning receiver")]
    [Export] public float WarnerSensitivity = 1f;
    [Export] public float BearingErrorDegrees = 6f;
    /// <summary>How far off it sees a missile's motor burn (m).</summary>
    [Export] public float PlumeRange = 5000f;

    [ExportGroup("Radio")]
    /// <summary>How far off a station it can speak to hears it (m).</summary>
    [Export] public float RadioRange = 20000f;
}
