using System;
using System.Linq;
using System.Text.Json;
using Godot;
using Xpace.Computer;
using Xpace.Space;
using Xpace.World;

namespace Xpace.OnFoot;

/// <summary>
/// A station's personnel terminal (scenes/ui/staff_window.tscn), two pages: who looks for work there, with their
/// skills and what they ask, and the ships to be had. Who flies which ship, and with what orders, is seen to at the fleet
/// terminal beside it. Every request goes to the universe's owner (<see cref="Universe.Ask"/>), whose answer redraws it. Esc or Close
/// shuts it.
/// </summary>
public partial class StaffWindow : CanvasLayer, IKioskWindow
{
    public string Station { get; set; }

    public event Action Closed;

    /// <summary>The terminal as last shown (null until the first answer).</summary>
    public StaffView View { get; private set; }

    private Label _title, _credits, _message;
    private VBoxContainer _candidates, _yard;

    public override void _Ready()
    {
        _title = GetNode<Label>("%Title");
        _credits = GetNode<Label>("%Credits");
        _message = GetNode<Label>("%Message");
        _candidates = GetNode<VBoxContainer>("%Candidates");
        _yard = GetNode<VBoxContainer>("%Yard");
        GetNode<Button>("%Close").Pressed += Close;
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
        View = view;
        _title.Text = $"{view.Title} PERSONNEL";
        _credits.Text = $"Credits  {view.Credits:N0}    Pay  {view.Payroll:N0} an hour";
        _message.Text = view.Message;
        foreach (VBoxContainer list in new[] { _candidates, _yard })
            foreach (Node n in list.GetChildren())
                n.QueueFree();

        foreach (PersonLine p in view.Candidates)
            _candidates.AddChild(Line(p.Name, p.Wage < 0 ? "won't work for you" : $"{p.Wage:N0} cr an hour", About(p),
                Button("Hire", view.Present && p.Wage >= 0, () => Ask(new StaffRequest { Do = StaffRequest.Hire, Person = p.Id }))));
        Empty(_candidates, "Nobody is looking for work here now.");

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
