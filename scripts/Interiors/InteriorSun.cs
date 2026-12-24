using System;
using System.Linq;
using Godot;
using Xpace.Menu;
using Xpace.Ship;
using Xpace.Space;

namespace Xpace.Interiors;

/// <summary>
/// The sector's sun, inside a ship: an interior is a world of its own that never turns, so this light turns instead,
/// with the sun's colour and strength, as the ship turns outside. It lights only the rooms with windows
/// (<see cref="Rooms"/>: their meshes also go to <see cref="Layer"/>), whose walls stop it, and fades when something
/// hides the sun from the ship.
/// </summary>
public partial class InteriorSun : DirectionalLight3D
{
    [Export(PropertyHint.Range, "2,20")] public int Layer = 3;
    [Export] public Node3D[] Rooms = Array.Empty<Node3D>();
    [Export] public double LookEverySeconds = 0.25;
    [Export] public double FadeSeconds = 0.3;

    private ShipBody _ship;
    private double _sinceLook = 10;
    private bool _hidden;
    private float _shown = 1;

    public override void _Ready()
    {
        uint bit = 1u << (Layer - 1);
        LightCullMask = bit;
        foreach (Node3D room in Rooms)
            foreach (VisualInstance3D v in room.FindChildren("*", nameof(VisualInstance3D), true, false).OfType<VisualInstance3D>())
                if (v is GeometryInstance3D g)
                {
                    g.Layers |= bit;
                    if (g.CastShadow == GeometryInstance3D.ShadowCastingSetting.On)
                        g.CastShadow = GeometryInstance3D.ShadowCastingSetting.DoubleSided;     // one-sided shells
                }
        _ship = ShipBody.Of(this);
        if (GameSettings.Current is GameSettings s)
            s.Changed += Apply;
        Apply();
    }

    public override void _Notification(int what)
    {
        if (what == NotificationPredelete && GameSettings.Current is GameSettings s)
            s.Changed -= Apply;
    }

    private void Apply() => ShadowEnabled = GameSettings.Current?.Shadows != Quality.Off;

    public override void _Process(double delta)
    {
        DirectionalLight3D sun = _ship == null ? null : FloatingOrigin.Of(_ship)?.GetChildren().OfType<DirectionalLight3D>().FirstOrDefault();
        Visible = sun != null && sun.Visible && _shown > 0.01f;
        if (sun == null)
            return;
        Basis = (_ship.GlobalBasis.Orthonormalized().Inverse() * sun.GlobalBasis).Orthonormalized();
        _sinceLook += delta;
        if (_sinceLook > LookEverySeconds)
        {
            _sinceLook = 0;
            Vector3 towards = sun.GlobalBasis.Z.Normalized(), from = _ship.GlobalPosition + towards * _ship.SolidReach;
            _hidden = Obstacles.Blocked(_ship.GetWorld3D(), from, from + towards * 100_000f);
        }
        _shown = Mathf.MoveToward(_shown, _hidden ? 0 : 1, (float)(delta / FadeSeconds));
        LightColor = sun.LightColor;
        LightEnergy = sun.LightEnergy * _shown;
    }
}
