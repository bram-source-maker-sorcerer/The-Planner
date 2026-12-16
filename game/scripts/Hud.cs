using Godot;
using Planner.Sim;
using Planner.Sim.Agents;
using Planner.Sim.Core;
using Planner.Sim.Planning;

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
    private Label _alert = null!;
    private readonly List<Button> _speedButtons = new();
    private Button _pauseButton = null!;
    private VBoxContainer _feed = null!;
    private Label _details = null!;
    private PanelContainer _detailsPanel = null!;
    private int _shownEvents = -1;
    private VBoxContainer _jobList = null!;
    private PanelContainer _banner = null!;
    private OrdersBar? _orders;
    private Label _bannerText = null!;
    private string _jobKey = "";
    private bool _bannerShown;

    public int Night { get; set; }
    public Action<ViewMode>? ModeRequested;
    public Action? BackToPlanRequested;
    public Action? WatchAgainRequested;
    public Action? ReportRequested;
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
        row.AddChild(Text(Night > 0 ? $"San Corvo, 1979 · attempt {Night}" : "San Corvo, 1979", 16, Palette.Cream.Darkened(0.25f)));
        row.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
        _alert = Text("", 17, Palette.Good);
        row.AddChild(_alert);
        row.AddChild(new Control { CustomMinimumSize = new Vector2(12, 0) });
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
        row.AddChild(MakeButton("Back to the plan", () => BackToPlanRequested?.Invoke()));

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
        if (host.Sim.Objectives != null)
        {
            feedBox.AddChild(Text("THE JOB", 14, Palette.Mustard));
            _jobList = new VBoxContainer();
            _jobList.AddThemeConstantOverride("separation", 2);
            feedBox.AddChild(_jobList);
            feedBox.AddChild(new Control { CustomMinimumSize = new Vector2(0, 8) });
        }
        feedBox.AddChild(Text("WHAT'S HAPPENING", 14, Palette.Mustard));
        _feed = new VBoxContainer();
        _feed.AddThemeConstantOverride("separation", 3);
        feedBox.AddChild(_feed);

        // Orders bar (bottom centre)
        if (host.Sim.Objectives != null)
        {
            _orders = new OrdersBar();
            _orders.Init(host);
            _orders.SetAnchorsPreset(Control.LayoutPreset.CenterBottom);
            _orders.OffsetLeft = -470;
            _orders.OffsetRight = 470;
            _orders.OffsetTop = -118;
            _orders.OffsetBottom = -40;
            AddChild(_orders);
        }

        // Outcome banner
        _banner = UiKit.Panel(new Color(0.13f, 0.11f, 0.10f, 0.96f), Palette.Mustard, 20, 12);
        _banner.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
        _banner.OffsetTop = 72;
        _banner.OffsetLeft = -520;
        _banner.OffsetRight = 300;
        _banner.Visible = false;
        AddChild(_banner);
        var bannerCol = new VBoxContainer();
        bannerCol.AddThemeConstantOverride("separation", 8);
        _banner.AddChild(bannerCol);
        _bannerText = UiKit.Text("", 18, Palette.Cream, wrap: true);
        bannerCol.AddChild(_bannerText);
        var bannerButtons = new HBoxContainer();
        bannerButtons.AddThemeConstantOverride("separation", 8);
        var reportButton = MakeButton("See the report", () => ReportRequested?.Invoke());
        reportButton.AddThemeColorOverride("font_color", Palette.Mustard);
        bannerButtons.AddChild(reportButton);
        bannerButtons.AddChild(MakeButton("Back to the plan", () => BackToPlanRequested?.Invoke()));
        bannerButtons.AddChild(MakeButton("Watch again", () => WatchAgainRequested?.Invoke()));
        bannerButtons.AddChild(MakeButton("Keep watching", () => _banner.Visible = false));
        bannerCol.AddChild(bannerButtons);

        // Selected character
        _detailsPanel = Panel();
        _detailsPanel.SetAnchorsPreset(Control.LayoutPreset.BottomLeft);
        _detailsPanel.OffsetTop = -190;
        _detailsPanel.OffsetRight = 400;
        _detailsPanel.OffsetLeft = 14;
        _detailsPanel.OffsetBottom = -14;
        AddChild(_detailsPanel);
        _details = Text("", 16, Palette.Cream);
        _details.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _detailsPanel.AddChild(_details);

        // Key help
        var help = Text("Space pause · 1 2 3 speed · B blueprint · F fit · drag or WASD to pan · wheel to zoom · click a character · bars show Attention",
            13, Palette.Cream.Darkened(0.3f));
        help.SetAnchorsPreset(Control.LayoutPreset.BottomRight);
        help.OffsetLeft = -900;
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
        _orders?.Refresh();
        if (sim.Security.Enabled)
        {
            var level = sim.Security.Alert;
            _alert.Text = $"Club: {level}";
            _alert.AddThemeColorOverride("font_color", level switch
            {
                Planner.Sim.Security.AlertLevel.Calm => Palette.Good,
                Planner.Sim.Security.AlertLevel.Wary => Palette.Mustard,
                _ => Palette.Bad,
            });
        }
        _pauseButton.Text = _host.Paused ? "Resume" : "Pause";
        for (int i = 0; i < _speedButtons.Count; i++)
            _speedButtons[i].Modulate = !_host.Paused && SimHost.Speeds[i] == _host.Speed ? Palette.Mustard : Colors.White;
        _modeLabel.Text = Mode switch
        {
            ViewMode.Diorama => "Diorama",
            ViewMode.DioramaWithBlueprint => "Diorama + blueprint",
            _ => "Blueprint",
        };

        if (sim.Objectives is { } t)
        {
            string key = string.Join(",", t.Objectives.Select(o => (int)t.StateOf(o.Id))) + (int)sim.Outcome;
            if (key != _jobKey)
            {
                _jobKey = key;
                foreach (var child in _jobList.GetChildren()) child.QueueFree();
                int n = 0;
                foreach (var o in t.Objectives)
                {
                    n++;
                    var state = t.StateOf(o.Id);
                    if (state == Planner.Sim.Planning.ObjectiveState.NotInPlan) continue;
                    string who = t.Plan.AssigneeOf(o.Id) ?? "";
                    string status = state switch
                    {
                        Planner.Sim.Planning.ObjectiveState.Done => $"done {sim.Clock.TimeText(t.DoneTick(o.Id)!.Value)}",
                        Planner.Sim.Planning.ObjectiveState.Dropped => "won't happen",
                        Planner.Sim.Planning.ObjectiveState.Active => "under way",
                        Planner.Sim.Planning.ObjectiveState.Ready => "can start",
                        _ => "waiting",
                    };
                    var color = state == Planner.Sim.Planning.ObjectiveState.Dropped ? Palette.Bad
                        : state == Planner.Sim.Planning.ObjectiveState.Done ? Palette.Good
                        : state == Planner.Sim.Planning.ObjectiveState.Active ? Palette.Cream : Palette.Cream.Darkened(0.35f);
                    _jobList.AddChild(Text($"{n}  {o.Title} · {who} · {status}", 14, color));
                }
                if (sim.Outcome != MissionOutcome.InProgress && !_bannerShown)
                {
                    _bannerShown = true;
                    _bannerText.Text = sim.OutcomeText;
                    _bannerText.AddThemeColorOverride("font_color", sim.Outcome switch
                    {
                        MissionOutcome.Success => Palette.Good,
                        MissionOutcome.PartialSuccess or MissionOutcome.Aborted => Palette.Mustard,
                        _ => Palette.Bad,
                    });
                    _banner.Visible = true;
                }
            }
        }

        if (sim.Log.Count != _shownEvents)
        {
            _shownEvents = sim.Log.Count;
            foreach (var child in _feed.GetChildren()) child.QueueFree();
            foreach (var e in sim.Log.Events.Where(Interesting).TakeLast(sim.Objectives != null ? 9 : 12).Reverse())
            {
                var color = e.Kind switch
                {
                    EventKind.NoRoute or EventKind.PlanStalled or EventKind.Spotted or EventKind.Detained or EventKind.ObjectiveDropped or EventKind.SlippedAway => Palette.Bad,
                    EventKind.ObjectiveCompleted or EventKind.MissionComplete or EventKind.DoorOpened => Palette.Good,
                    EventKind.ObjectiveStarted or EventKind.Complication or EventKind.AlertChanged or EventKind.Noticed => Palette.Mustard,
                    EventKind.Warning or EventKind.Distracted => Palette.TealLight.Lightened(0.3f),
                    EventKind.OrderSent or EventKind.OrderReceived or EventKind.PlanB => new Color("b9c7f0"),
                    EventKind.OrderRefused => Palette.Bad.Lightened(0.2f),
                    EventKind.GotAway => Palette.Good,
                    _ => Palette.Cream,
                };
                string prefix = e.Kind == EventKind.Complication ? "! " : "";
                var l = Text($"{sim.Clock.TimeText(e.Tick)}  {prefix}{e.Text}", 14, color);
                l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                l.CustomMinimumSize = new Vector2(390, 0);
                _feed.AddChild(l);
            }
        }

        _detailsPanel.Visible = selected != null;
        if (selected != null)
        {
            var traits = selected.Traits;
            string role = selected.Role == AgentRole.Crew ? $"Crew · {selected.Specialty}" : selected.Role.ToString();
            _details.Text =
                $"{selected.Name}  ({role})\n" +
                $"Now: {(string.IsNullOrEmpty(selected.Intention) ? "—" : selected.Intention)}\n" +
                $"Where: {sim.Map.PlaceName(selected.Tile(sim.Map))}\n" +
                (selected.Role == AgentRole.Crew
                    ? $"Composure {traits.Composure} · Social {traits.Social} · Locks {traits.Locks}\nAwareness {traits.Awareness} · Daring {traits.Daring} · Loyalty {traits.Loyalty}"
                    : "");
        }
    }

    /// <summary>Guests' comings and goings would drown out the story; the feed shows crew, staff and patrols.</summary>
    private bool Interesting(SimEvent e) =>
        (e.ActorId < 0 || _host.Sim.Agents[e.ActorId].Role != AgentRole.Guest) &&
        !(e.Kind is EventKind.Arrived or EventKind.Departed && e.ActorId >= 0 && _host.Sim.Agents[e.ActorId].Role == AgentRole.Guard);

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
