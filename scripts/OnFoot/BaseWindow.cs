using System;
using System.Linq;
using System.Text.Json;
using Godot;
using Xpace.Computer;
using Xpace.Space;
using Xpace.World;

namespace Xpace.OnFoot;

/// <summary>
/// A station's works terminal (scenes/ui/base_window.tscn). One page: a card for each place a module can go, and what is
/// being built, with what it still lacks. Its owner builds from a free card: a list of what there is, what the one picked
/// makes and costs, and one button. The order hires the construction ship and has the station buy the materials.
/// Every request goes to the universe's owner (<see cref="Universe.Ask"/>), whose answer redraws it. Esc goes back, or shuts it.
/// </summary>
public partial class BaseWindow : CanvasLayer, IKioskWindow
{
    /// <summary>How often it looks again while something is being built, seconds.</summary>
    private const double LookEvery = 3;

    public string Station { get; set; }

    public event Action Closed;

    /// <summary>The terminal as last shown (null until the first answer).</summary>
    public BaseView View { get; private set; }
    /// <summary>What is picked to be built (null: nothing, or the first page).</summary>
    public BuildLine Picked { get; private set; }

    private Label _title, _info, _message, _siteName, _siteStage, _missing, _pickName, _pickAbout, _pickNeeds, _pickCost, _pickWhy;
    private Control _look;
    private StationPreview _preview;
    private OptionButton _shape, _paint;
    private Label _shapeAbout;
    // What the lists offer, in their order
    private StationShape[] _shapes = Array.Empty<StationShape>();
    private string[] _paints = Array.Empty<string>();
    private ProgressBar _bar;
    private GridContainer _cards;
    private VBoxContainer _list;
    /// <summary>How much of the cards is seen at once, alone and under what is being built.</summary>
    [Export] public float CardsHeight = 420, CardsHeightBuilding = 260;

    private Control _scroll, _plan, _site, _choose;
    private Button _build, _bigger, _cancel, _back;
    private double _sinceLook;

    public override void _Ready()
    {
        _title = GetNode<Label>("%Title");
        _info = GetNode<Label>("%Info");
        _message = GetNode<Label>("%Message");
        _plan = GetNode<Control>("%Plan");
        _site = GetNode<Control>("%Site");
        _siteName = GetNode<Label>("%SiteName");
        _siteStage = GetNode<Label>("%SiteStage");
        _bar = GetNode<ProgressBar>("%SiteBar");
        _missing = GetNode<Label>("%SiteMissing");
        _cancel = GetNode<Button>("%SiteCancel");
        _cards = GetNode<GridContainer>("%Cards");
        _scroll = _cards.GetParent<Control>();
        _bigger = GetNode<Button>("%Bigger");
        _choose = GetNode<Control>("%Choose");
        _list = GetNode<VBoxContainer>("%List");
        _pickName = GetNode<Label>("%PickName");
        _pickAbout = GetNode<Label>("%PickAbout");
        _pickNeeds = GetNode<Label>("%PickNeeds");
        _pickCost = GetNode<Label>("%PickCost");
        _pickWhy = GetNode<Label>("%PickWhy");
        _build = GetNode<Button>("%Build");
        _look = GetNode<Control>("%Look");
        _preview = GetNode<StationPreview>("%Preview");
        _shape = GetNode<OptionButton>("%Shape");
        _paint = GetNode<OptionButton>("%Paint");
        _shapeAbout = GetNode<Label>("%ShapeAbout");
        _shape.ItemSelected += _ => ShowLook();
        _paint.ItemSelected += _ => ShowLook();
        _back = GetNode<Button>("%Back");
        GetNode<Button>("%Close").Pressed += Close;
        _back.Pressed += () => Choose(null, false);
        _build.Pressed += Build;
        _cancel.Pressed += () => Ask(new BaseRequest { Do = BaseRequest.Cancel });
        _bigger.Pressed += () => Choose(View?.Choices.FirstOrDefault(c => c.Base), true);
        _message.Text = "Connecting...";
        Choose(null, false);
        if (Universe.Current is Universe universe)
        {
            universe.Changed += Changed;
            TreeExiting += () => universe.Changed -= Changed;
        }
        Ask(new BaseRequest());
    }

    public override void _Process(double delta)
    {
        _sinceLook += delta;
        if (_sinceLook < LookEvery || View?.Site == null)
            return;
        Ask(new BaseRequest());
    }

    public override void _Input(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape })
        {
            GetViewport().SetInputAsHandled();
            if (_choose.Visible)
                Choose(null, false);
            else
                Close();
        }
    }

    public void Close()
    {
        Closed?.Invoke();
        QueueFree();
    }

    public void Ask(BaseRequest request)
    {
        _sinceLook = 0;
        request.Station = Station;
        Universe.Current?.Ask(BaseDesk.Topic, JsonSerializer.Serialize(request));
    }

    /// <summary>Goes to the list of what can be built with one picked, or back to the station.</summary>
    public void Choose(BuildLine line, bool open)
    {
        Picked = open ? line : null;
        if (open)
            _message.Text = "";
        _plan.Visible = !open;
        _choose.Visible = open;
        _back.Visible = open;
        if (View == null)
            return;
        foreach (Node n in _list.GetChildren())
            n.QueueFree();
        if (open)
            foreach (BuildLine choice in View.Choices.OrderBy(c => c.Base))
            {
                Button button = Button(choice.Name, true, () => Choose(choice, true));
                button.Alignment = HorizontalAlignment.Left;
                button.ToggleMode = true;
                button.ButtonPressed = choice.Id == line?.Id;
                _list.AddChild(button);
            }
        OfferLooks();
        ShowPicked();
    }

    /// <summary>The shape and the paint picked for a base (empty: as the station has).</summary>
    public string Shape => Picked?.Base == true ? _shapes.ElementAtOrDefault(_shape.Selected)?.Id ?? "" : "";
    public string Paint => Picked?.Base == true ? _paints.ElementAtOrDefault(_paint.Selected) ?? "" : "";

    /// <summary>Picks a base's shape and paint, as the lists do.</summary>
    public void Look(string shape, string paint)
    {
        if (Array.FindIndex(_shapes, s => s.Id == shape) is >= 0 and int s)
            _shape.Select(s);
        if (Array.IndexOf(_paints, paint) is >= 0 and int p)
            _paint.Select(p);
        ShowLook();
    }

    // A base comes in several shapes and colours: the lists start at what the station has
    private void OfferLooks()
    {
        _look.Visible = Picked?.Base == true;
        if (!_look.Visible)
            return;
        BuildCatalog catalog = BuildCatalog.Current;
        StationPlan plan = catalog.Plans.FirstOrDefault(p => p?.Id == Picked.Id);
        _shapes = catalog.Shapes.Where(s => s != null && s.Has(plan)).ToArray();
        _paints = catalog.Hulls.Values.Select(h => h.ResourcePath).ToArray();
        _shape.Clear();
        _paint.Clear();
        foreach (StationShape shape in _shapes)
            _shape.AddItem(shape.Name);
        foreach (string name in catalog.Hulls.Keys)
            _paint.AddItem(name);
        _shape.Visible = _shapeAbout.Visible = _shapes.Length > 0;
        Look(Picked.Shape, Picked.Paint);
    }

    private void ShowLook()
    {
        if (Picked?.Base != true)
            return;
        _shapeAbout.Text = _shapes.ElementAtOrDefault(_shape.Selected)?.About ?? "";
        _preview.Show(StationShape.SceneOf(BuildCatalog.Current.Plans.FirstOrDefault(p => p?.Id == Picked.Id), Shape), Paint == "" ? null : ResourceLoader.Load<Material>(Paint));
    }

    /// <summary>Orders what is picked.</summary>
    public void Build()
    {
        if (Picked is not BuildLine line)
            return;
        Ask(new BaseRequest { Do = BaseRequest.Build, What = line.Id, Shape = Shape, Paint = Paint });
        Choose(null, false);
    }

    private void ShowPicked()
    {
        BuildLine p = Picked;
        _build.Visible = p != null;
        _pickName.Text = p?.Name ?? "";
        _pickAbout.Text = p == null ? "" : p.Base ? p.About : $"{p.About}\n\nMakes: {p.Makes}";
        _pickNeeds.Text = p == null ? "" : "Materials: " + string.Join(", ", p.Needs.Select(n => $"{n.Tonnes} t {n.Name.ToLowerInvariant()}{(n.Here > 0 ? $" ({n.Here} here)" : "")}"));
        _pickCost.Text = p == null ? "" : $"About {p.Materials + Math.Max(0, p.Hire):N0} cr: {p.Materials:N0} in materials, paid as they come in, and {Math.Max(0, p.Hire):N0} for the construction ship.\n"
                                          + $"{p.Hours:0.#} h of work once everything is here. Upkeep {p.Upkeep:N0} cr an hour.";
        string short_ = p == null || p.Energy <= View.Power ? "" : p.Id == "solar_array" ? "" : $"It uses {p.Energy:0.#} of energy an hour and the base has {Math.Max(0, View.Power):0.#} to spare: it needs a solar array too.";
        _pickWhy.Text = p == null ? "" : p.Why != "" ? p.Why : short_;
        _build.Disabled = p?.Why != "";
    }

    private void Changed(string topic)
    {
        if (topic != BaseDesk.Topic || Universe.Current?.Document(topic) is not string text)
            return;
        BaseView view;
        try
        {
            view = JsonSerializer.Deserialize<BaseView>(text);
        }
        catch (JsonException)
        {
            return;
        }
        if (view?.Station == Station)
            Show(view);
    }

    private void Show(BaseView view)
    {
        if (View?.Site != null && view.Site == null)
            _message.Text = "";                             // built: what was said of the order is old
        View = view;
        _title.Text = view.Title;
        _info.Text = (view.Mine ? $"Yours    Credits  {view.Credits:N0}" : $"Run by {view.Owner}") + $"    Modules  {view.Modules.Count} of {view.Slots}    Upkeep  {view.Upkeep:N0} an hour    Energy to spare  {view.Power:0.#}";
        if (view.Message != "" || _message.Text == "Connecting...")
            _message.Text = view.Message;

        _site.Visible = view.Site != null;
        _scroll.CustomMinimumSize = new Vector2(0, view.Site != null ? CardsHeightBuilding : CardsHeight);
        if (view.Site is SiteView site)
        {
            _siteName.Text = site.Name;
            _siteStage.Text = site.Stage;
            _bar.Value = site.Share * 100;
            _missing.Visible = site.Missing.Count > 0;
            _missing.Text = "Still missing: " + string.Join(", ", site.Missing.Select(m => $"{m.Tonnes} t {m.Name.ToLowerInvariant()}{(m.Pays > 0 ? $" (pays {m.Pays:N0})" : "")}"));
            _cancel.Visible = view.Mine && view.Present && !site.Building;
        }

        foreach (Node n in _cards.GetChildren())
            n.QueueFree();
        foreach (ModuleLine m in view.Modules)
            _cards.AddChild(Card(m.Name, m.Makes, null));
        bool can = view.Mine && view.Present && view.Site == null;
        for (int free = view.Modules.Count; free < view.Slots; free++)
            _cards.AddChild(Card("Free", "", view.Mine ? Button("Build", can, () => Choose(View.Choices.FirstOrDefault(), true)) : null));
        _bigger.Visible = can && view.Choices.Any(c => c.Base);
        if (_choose.Visible && Picked != null)
        {
            Picked = view.Choices.FirstOrDefault(c => c.Id == Picked.Id);
            ShowPicked();
        }
    }

    private static Control Card(string name, string about, Button button)
    {
        var card = new PanelContainer { CustomMinimumSize = new Vector2(270, 92), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        var margin = new MarginContainer();
        foreach (string side in new[] { "left", "right", "top", "bottom" })
            margin.AddThemeConstantOverride($"margin_{side}", 10);
        var box = new VBoxContainer();
        box.AddChild(new Label { Text = name, ThemeTypeVariation = "HeaderSmall", Modulate = new Color(1, 1, 1, button == null && about == "" ? 0.4f : 1) });
        if (about != "")
            box.AddChild(new Label { Text = about, AutowrapMode = TextServer.AutowrapMode.WordSmart, Modulate = new Color(1, 1, 1, 0.75f), CustomMinimumSize = new Vector2(240, 0) });
        if (button != null)
            box.AddChild(button);
        margin.AddChild(box);
        card.AddChild(margin);
        return card;
    }

    private static Button Button(string text, bool enabled, Action pressed)
    {
        var button = new Button { Text = text, Disabled = !enabled, FocusMode = Control.FocusModeEnum.None };
        button.Pressed += pressed;
        return button;
    }
}
