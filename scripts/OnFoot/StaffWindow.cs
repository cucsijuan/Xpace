using System;
using System.Linq;
using System.Text.Json;
using Godot;
using Xpace.Computer;
using Xpace.Space;
using Xpace.World;

namespace Xpace.OnFoot;

/// <summary>
/// A station's personnel terminal (scenes/ui/staff_window.tscn), three pages: who looks for work there, with their
/// skills and what they ask; the pilot's own people and ships, who flies which and with what orders; and the ships to be
/// had. Every request goes to the universe's owner (<see cref="Universe.Ask"/>), whose answer redraws it. Esc or Close
/// shuts it.
/// </summary>
public partial class StaffWindow : CanvasLayer, IKioskWindow
{
    public string Station { get; set; }

    public event Action Closed;

    /// <summary>The terminal as last shown (null until the first answer).</summary>
    public StaffView View { get; private set; }

    private static readonly (string Orders, string Text)[] OrderTexts =
    {
        (CargoShipRecord.Hold, "Stay put"), (CargoShipRecord.Trade, "Trade anywhere"), (CargoShipRecord.Supply, "Trade for"), (CargoShipRecord.GoTo, "Go to"),
    };

    private Label _title, _credits, _message, _disk;
    private VBoxContainer _candidates, _people, _ships, _yard, _notices;
    private SpinBox _keep;

    public override void _Ready()
    {
        _title = GetNode<Label>("%Title");
        _credits = GetNode<Label>("%Credits");
        _message = GetNode<Label>("%Message");
        _disk = GetNode<Label>("%DiskState");
        _candidates = GetNode<VBoxContainer>("%Candidates");
        _people = GetNode<VBoxContainer>("%People");
        _ships = GetNode<VBoxContainer>("%Ships");
        _yard = GetNode<VBoxContainer>("%Yard");
        _notices = GetNode<VBoxContainer>("%Notices");
        _keep = GetNode<SpinBox>("%KeepBack");
        GetNode<Button>("%Close").Pressed += Close;
        GetNode<Button>("%SetKeepBack").Pressed += () => Ask(new StaffRequest { Do = StaffRequest.KeepBack, Credits = (long)_keep.Value });
        GetNode<Button>("%GiveDisk").Pressed += GiveDisk;
        _message.Text = "Connecting...";
        if (Universe.Current is Universe universe)
        {
            universe.Changed += Changed;
            TreeExiting += () => universe.Changed -= Changed;
        }
        Ask(new StaffRequest());
    }

    public override void _Input(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape })
        {
            GetViewport().SetInputAsHandled();
            Close();
        }
    }

    public void Close()
    {
        Closed?.Invoke();
        QueueFree();
    }

    public void Ask(StaffRequest request)
    {
        request.Station = Station;
        Universe.Current?.Ask(StaffDesk.Topic, JsonSerializer.Serialize(request));
    }

    // The pilot's own ship's diskette, as it is now, copied for the crews: their ships boot it when they next come up
    private void GiveDisk()
    {
        ShipComputer computer = ShipComputer.Kept;
        bool given = computer != null && IsInstanceValid(computer) && CrewDisk.Give(computer.DiskImage(), computer.Factory());
        _message.Text = given ? "Your crews have a copy of your ship's diskette." : "It couldn't be copied.";
        if (given)
            _disk.Text = "Your ships start from a copy of your diskette.";
    }

    private void Changed(string topic)
    {
        if (topic != StaffDesk.Topic || Universe.Current?.Document(topic) is not string text)
            return;
        StaffView view;
        try
        {
            view = JsonSerializer.Deserialize<StaffView>(text);
        }
        catch (JsonException)
        {
            return;
        }
        if (view?.Station == Station)
            Show(view);
    }

    private void Show(StaffView view)
    {
        bool first = View == null;
        View = view;
        _title.Text = $"{view.Title} PERSONNEL";
        _credits.Text = $"Credits  {view.Credits:N0}    Pay  {view.Payroll:N0} an hour";
        _message.Text = view.Message;
        _disk.Text = view.HasCrewDisk ? "Your ships start from a copy of your diskette." : "Your ships start from the factory's diskette.";
        if (first)
            _keep.Value = view.KeepBack;
        foreach (VBoxContainer list in new[] { _candidates, _people, _ships, _yard, _notices })
            foreach (Node n in list.GetChildren())
                n.QueueFree();

        foreach (PersonLine p in view.Candidates)
            _candidates.AddChild(Line(p.Name, p.Wage < 0 ? "won't work for you" : $"{p.Wage:N0} cr an hour", About(p),
                Button("Hire", view.Present && p.Wage >= 0, () => Ask(new StaffRequest { Do = StaffRequest.Hire, Person = p.Id }))));
        Empty(_candidates, "Nobody is looking for work here now.");

        foreach (PersonLine p in view.Mine)
            _people.AddChild(Line(p.Name, $"{p.Wage:N0} cr an hour" + (p.Owed > 0 ? $", owed {p.Owed:N0}" : "") + $"  -  {p.Where}", About(p),
                Button("Let go", p.CanDismiss, () => Ask(new StaffRequest { Do = StaffRequest.Dismiss, Person = p.Id }))));
        Empty(_people, "Nobody works for you.");

        foreach (OwnShipLine s in view.Ships)
            _ships.AddChild(ShipBox(s, view));
        Empty(_ships, "You own no other ships.");

        foreach (YardLine y in view.Yard)
        {
            (string text, string what) = y.Kind switch
            {
                YardLine.New => ("Order", StaffRequest.Build),
                YardLine.Used => ("Buy", StaffRequest.Buy),
                _ => ("Cancel", StaffRequest.Cancel),
            };
            _yard.AddChild(Line(y.Name, y.Price > 0 ? $"about {y.Price:N0} cr" : "", y.About, Button(text, y.Can, () => Ask(new StaffRequest { Do = what, Ship = y.Id }))));
        }
        Empty(_yard, "No ships on sale now, and none are built here." + (view.Yards.Count > 0 ? $" They are at {string.Join(", ", view.Yards)}." : ""));

        foreach (string notice in view.Notices)
            _notices.AddChild(new Label { Text = notice, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(600, 0) });
        Empty(_notices, "Nothing new.");
    }

    private Control ShipBox(OwnShipLine s, StaffView view)
    {
        var line = (VBoxContainer)Line(s.Name, $"{(s.Pilot == "" ? "no pilot" : s.Pilot)}  -  {s.Doing}  -  hull {s.Hull}%" + (s.Own ? $"  -  brought in {s.Earned:N0} cr" : "  -  one of your station's fleet"), "");
        if (!s.Own)
            return line;
        var row = new HBoxContainer();
        if (s.Here && view.Present)
        {
            if (s.Pilot != "")
                row.AddChild(Button("Pilot off", true, () => Ask(new StaffRequest { Do = StaffRequest.Relieve, Ship = s.Id })));
            else
                foreach (PersonLine p in view.Mine.Where(p => p.Here))
                    row.AddChild(Button($"{p.Name} aboard", true, () => Ask(new StaffRequest { Do = StaffRequest.Assign, Ship = s.Id, Person = p.Id })));
        }
        var orders = new OptionButton { FocusMode = Control.FocusModeEnum.None };
        var to = new OptionButton { FocusMode = Control.FocusModeEnum.None };
        foreach ((_, string text) in OrderTexts)
            orders.AddItem(text);
        foreach (PlaceLine place in view.Places)
            to.AddItem(place.Name);
        orders.Selected = Math.Max(0, Array.FindIndex(OrderTexts, o => o.Orders == s.Orders));
        to.Selected = Math.Max(0, view.Places.FindIndex(p => p.Id == s.To));
        void Needs() => to.Visible = OrderTexts[orders.Selected].Orders is CargoShipRecord.Supply or CargoShipRecord.GoTo;
        Needs();
        orders.ItemSelected += _ => Needs();
        row.AddChild(orders);
        row.AddChild(to);
        row.AddChild(Button("Give orders", true, () => Ask(new StaffRequest { Do = StaffRequest.Order, Ship = s.Id, Orders = OrderTexts[orders.Selected].Orders, To = view.Places[to.Selected].Id })));
        line.AddChild(row);
        line.MoveChild(row, line.GetChildCount() - 2);          // above the separator
        return line;
    }

    private static string About(PersonLine p) => string.Join("   ", p.Skills.Select(s => $"{s.Key} {s.Value}")) + (p.Nature != "" ? $"   -   {p.Nature}" : "");

    private static void Empty(VBoxContainer list, string text)
    {
        if (list.GetChildren().All(n => n.IsQueuedForDeletion()))
            list.AddChild(new Label { Text = text, Modulate = new Color(1, 1, 1, 0.5f) });
    }

    private static Control Line(string title, string terms, string about, params Button[] buttons)
    {
        var box = new VBoxContainer();
        var top = new HBoxContainer();
        top.AddChild(new Label { Text = title, ThemeTypeVariation = "HeaderSmall", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
        foreach (Button b in buttons)
            top.AddChild(b);
        box.AddChild(top);
        if (terms != "")
            box.AddChild(new Label { Text = terms });
        if (about != "")
            box.AddChild(new Label { Text = about, Modulate = new Color(1, 1, 1, 0.75f) });
        box.AddChild(new HSeparator());
        return box;
    }

    private static Button Button(string text, bool enabled, Action pressed)
    {
        var button = new Button { Text = text, Disabled = !enabled, FocusMode = Control.FocusModeEnum.None };
        button.Pressed += pressed;
        return button;
    }
}
