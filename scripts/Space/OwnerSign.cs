using System.Collections.Generic;
using System.Linq;
using Godot;
using Xpace.World;

namespace Xpace.Space;

/// <summary>
/// A station's sign (scenes/stations/props/owner_sign.tscn): the logo of whoever owns the station now, or their name if they
/// have none, fitted into <see cref="Size"/> on the board, facing +Z. It changes when the station changes hands, on every
/// machine; with no owner the board is blank.
/// </summary>
public partial class OwnerSign : Node3D
{
    /// <summary>What the logo or the name has to fit in, metres.</summary>
    [Export] public Vector2 Size = new(30, 9);

    /// <summary>Whose sign it is now (an owner's id).</summary>
    public string Shown { get; private set; }

    private static readonly Dictionary<Texture2D, StandardMaterial3D> Inks = new();
    private StationRadio _radio;

    public override void _EnterTree()
    {
        if (Universe.Current is Universe universe)
            universe.Fitted += OnFitted;
    }

    public override void _ExitTree()
    {
        if (Universe.Current is Universe universe)
            universe.Fitted -= OnFitted;
    }

    public override void _Ready()
    {
        for (Node up = GetParent(); up != null && _radio == null; up = up.GetParent())
            _radio = up.GetChildren().OfType<StationRadio>().FirstOrDefault();
        Refresh();
    }

    private void OnFitted(string station)
    {
        if (station == "" || station == _radio?.Id)
            Refresh();
    }

    private void Refresh()
    {
        WorksView works = Universe.Current?.WorksOf(_radio?.Id);
        if (string.IsNullOrEmpty(works?.Owner))
            Show(_radio?.OwnedBy?.Id ?? "", _radio?.OwnedBy?.Name ?? "");
        else
            Show(works.Owner, works.OwnerName);
    }

    /// <summary>Puts an owner's logo up, or their name.</summary>
    public void Show(string owner, string name)
    {
        if (owner == Shown)
            return;
        Shown = owner;
        var logo = GetNode<MeshInstance3D>("Logo");
        var lettering = GetNode<Label3D>("Name");
        Texture2D picture = OrganisationCatalog.Find(owner)?.Logo;
        logo.Visible = picture != null;
        lettering.Visible = picture == null && !string.IsNullOrEmpty(name);
        if (picture != null)
        {
            Vector2 drawn = picture.GetSize();
            logo.Mesh = new QuadMesh { Size = drawn * Mathf.Min(Size.X / drawn.X, Size.Y / drawn.Y) };
            logo.MaterialOverride = Ink(picture);
        }
        else if (lettering.Visible)
        {
            lettering.Text = name.ToUpperInvariant();
            // Drawn at a size of its own, then scaled to fit the board
            Vector2 drawn = lettering.GetAabb().Size is { X: > 0 } box ? new Vector2(box.X, box.Y) / lettering.PixelSize : new Vector2(name.Length * lettering.FontSize * 0.65f, lettering.FontSize);
            lettering.PixelSize = Mathf.Min(Size.X / drawn.X, Size.Y * 0.7f / drawn.Y);
        }
    }

    private static StandardMaterial3D Ink(Texture2D logo)
    {
        if (!Inks.TryGetValue(logo, out StandardMaterial3D ink))
            Inks[logo] = ink = new StandardMaterial3D
            {
                AlbedoTexture = logo, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, Roughness = 0.8f,
                EmissionEnabled = true, EmissionTexture = logo, EmissionOperator = BaseMaterial3D.EmissionOperatorEnum.Multiply, Emission = Colors.White, EmissionEnergyMultiplier = 0.5f,
                TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic,
            };
        return ink;
    }
}
