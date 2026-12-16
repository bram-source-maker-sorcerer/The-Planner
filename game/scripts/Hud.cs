using Godot;
using Planner.Sim;
using Planner.Sim.Agents;
using Planner.Sim.Core;

namespace ThePlanner;

/// <summary>
/// Unobtrusive mission information around the living world (vision section 19): clock and speed controls
/// at the top, recent events on the right, the selected character at the bottom left.
/// </summary>
public partial class Hud : CanvasLayer
{
    private SimHost _host = null!;
    private Label _clock = null!;
    private Label _modeLabel = null!;
    private readonly List<Button> _speedButtons = new();
    private Button _pauseButton = null!;
    private VBoxContainer _feed = null!;
    private Label _details = null!;
    private PanelContainer _detailsPanel = null!;
    private int _shownEvents = -1;

    public Action<ViewMode>? ModeRequested;
    public ViewMode Mode { get; set; }

    public void Init(SimHost host)
    {
        _host = host;
        Layer = 10;

        // Top bar
        var top = Panel();
        top.SetAnchorsPreset(Control.LayoutPreset.TopWide);
        top.OffsetBottom = 56;
        AddChild(top);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 14);
        top.AddChild(row);

        row.AddChild(Text(_host.Sim.Mission.Name.ToUpperInvariant(), 20, Palette.Mustard));
        row.AddChild(Text("San Corvo, 1979", 16, Palette.Cream.Darkened(0.25f)));
        row.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
        _clock = Text("21:00", 26, Palette.Cream);
        row.AddChild(_clock);
        row.AddChild(new Control { CustomMinimumSize = new Vector2(16, 0) });

        _pauseButton = MakeButton("Pause", () => _host.TogglePause());
        row.AddChild(_pauseButton);
        foreach (int s in SimHost.Speeds)
        {
            int speed = s;
            var b = MakeButton($"{s}×", () => { _host.SetSpeed(speed); _host.SetPaused(false); });
            _speedButtons.Add(b);
            row.AddChild(b);
        }
        row.AddChild(new Control { CustomMinimumSize = new Vector2(16, 0) });
        _modeLabel = Text("", 15, Palette.Cream);
        row.AddChild(MakeButton("Blueprint (B)", () => ModeRequested?.Invoke(NextMode(Mode))));
        row.AddChild(_modeLabel);

        // Event feed
        var feedPanel = Panel();
        feedPanel.SetAnchorsPreset(Control.LayoutPreset.TopRight);
        feedPanel.OffsetLeft = -430;
        feedPanel.OffsetTop = 70;
        feedPanel.OffsetRight = -14;
        AddChild(feedPanel);
        var feedBox = new VBoxContainer();
        feedBox.AddThemeConstantOverride("separation", 4);
        feedPanel.AddChild(feedBox);
        feedBox.AddChild(Text("WHAT'S HAPPENING", 14, Palette.Mustard));
        _feed = new VBoxContainer();
        _feed.AddThemeConstantOverride("separation", 3);
        feedBox.AddChild(_feed);

        // Selected character
        _detailsPanel = Panel();
        _detailsPanel.SetAnchorsPreset(Control.LayoutPreset.BottomLeft);
        _detailsPanel.OffsetTop = -190;
        _detailsPanel.OffsetLeft = 14;
        _detailsPanel.OffsetBottom = -14;
        _detailsPanel.OffsetRight = 420;
        AddChild(_detailsPanel);
        _details = Text("", 16, Palette.Cream);
        _details.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _detailsPanel.AddChild(_details);

        // Key help
        var help = Text("Space pause · 1 2 3 speed · B blueprint · F fit · drag or WASD to pan · wheel to zoom · click a character",
            13, Palette.Cream.Darkened(0.3f));
        help.SetAnchorsPreset(Control.LayoutPreset.BottomRight);
        help.OffsetLeft = -760;
        help.OffsetTop = -30;
        help.OffsetRight = -14;
        help.HorizontalAlignment = HorizontalAlignment.Right;
        AddChild(help);
    }

    public static ViewMode NextMode(ViewMode m) => m switch
    {
        ViewMode.Diorama => ViewMode.DioramaWithBlueprint,
        ViewMode.DioramaWithBlueprint => ViewMode.Blueprint,
        _ => ViewMode.Diorama,
    };

    public void Refresh(Agent? selected)
    {
        var sim = _host.Sim;
        _clock.Text = sim.Clock.TimeTextWithSeconds(sim.Clock.Tick);
        _pauseButton.Text = _host.Paused ? "Resume" : "Pause";
        for (int i = 0; i < _speedButtons.Count; i++)
            _speedButtons[i].Modulate = !_host.Paused && SimHost.Speeds[i] == _host.Speed ? Palette.Mustard : Colors.White;
        _modeLabel.Text = Mode switch
        {
            ViewMode.Diorama => "Diorama",
            ViewMode.DioramaWithBlueprint => "Diorama + blueprint",
            _ => "Blueprint",
        };

        if (sim.Log.Count != _shownEvents)
        {
            _shownEvents = sim.Log.Count;
            foreach (var child in _feed.GetChildren()) child.QueueFree();
            foreach (var e in sim.Log.Events.Where(Interesting).TakeLast(12).Reverse())
            {
                var l = Text($"{sim.Clock.TimeText(e.Tick)}  {e.Text}", 14, e.Kind == EventKind.NoRoute ? Palette.BurntOrange : Palette.Cream);
                l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                l.CustomMinimumSize = new Vector2(390, 0);
                _feed.AddChild(l);
            }
        }

        _detailsPanel.Visible = selected != null;
        if (selected != null)
        {
            var t = selected.Traits;
            string role = selected.Role == AgentRole.Crew ? $"Crew · {selected.Specialty}" : selected.Role.ToString();
            _details.Text =
                $"{selected.Name}  ({role})\n" +
                $"Now: {(string.IsNullOrEmpty(selected.Intention) ? "—" : selected.Intention)}\n" +
                $"Where: {sim.Map.PlaceName(selected.Tile(sim.Map))}\n" +
                (selected.Role == AgentRole.Crew
                    ? $"Composure {t.Composure} · Social {t.Social} · Locks {t.Locks}\nAwareness {t.Awareness} · Daring {t.Daring} · Loyalty {t.Loyalty}"
                    : "");
        }
    }

    /// <summary>Guests' comings and goings would drown out the story; the feed shows crew, staff and patrols.</summary>
    private bool Interesting(SimEvent e) =>
        e.ActorId < 0 || _host.Sim.Agents[e.ActorId].Role != AgentRole.Guest;

    private static PanelContainer Panel()
    {
        var inner = new PanelContainer();
        var sb = new StyleBoxFlat
        {
            BgColor = Palette.Panel,
            BorderColor = Palette.PanelBorder,
            BorderWidthBottom = 1, BorderWidthTop = 1, BorderWidthLeft = 1, BorderWidthRight = 1,
            CornerRadiusBottomLeft = 6, CornerRadiusBottomRight = 6, CornerRadiusTopLeft = 6, CornerRadiusTopRight = 6,
            ContentMarginLeft = 14, ContentMarginRight = 14, ContentMarginTop = 8, ContentMarginBottom = 8,
        };
        inner.AddThemeStyleboxOverride("panel", sb);
        return inner;
    }

    private static Label Text(string text, int size, Color color)
    {
        var l = new Label { Text = text, VerticalAlignment = VerticalAlignment.Center };
        l.AddThemeFontSizeOverride("font_size", size);
        l.AddThemeColorOverride("font_color", color);
        return l;
    }

    private static Button MakeButton(string text, Action onPressed)
    {
        var b = new Button { Text = text, FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(64, 36) };
        b.AddThemeFontSizeOverride("font_size", 16);
        var normal = new StyleBoxFlat { BgColor = new Color("3a302a"), BorderColor = Palette.PanelBorder, BorderWidthBottom = 1, BorderWidthTop = 1, BorderWidthLeft = 1, BorderWidthRight = 1,
            CornerRadiusBottomLeft = 4, CornerRadiusBottomRight = 4, CornerRadiusTopLeft = 4, CornerRadiusTopRight = 4, ContentMarginLeft = 10, ContentMarginRight = 10 };
        var hover = (StyleBoxFlat)normal.Duplicate();
        hover.BgColor = new Color("4d3f35");
        b.AddThemeStyleboxOverride("normal", normal);
        b.AddThemeStyleboxOverride("hover", hover);
        b.AddThemeStyleboxOverride("pressed", hover);
        b.AddThemeColorOverride("font_color", Palette.Cream);
        b.Pressed += onPressed;
        return b;
    }
}
