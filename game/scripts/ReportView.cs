using Godot;
using Planner.Sim;
using Planner.Sim.Core;
using Planner.Sim.Reporting;

namespace ThePlanner;

/// <summary>
/// The after-action report screen (vision §16, decision D11): a visual timeline of every crew member's night,
/// the story of the night, crew scorecards, and what it cost and taught. Click a mark on the timeline to replay
/// the night from just before that moment.
/// </summary>
public partial class ReportView : CanvasLayer
{
    public Action? BackToPlan;
    public Action? WatchAgain;
    public Action<long>? JumpTo;

    public void Init(AfterActionReport r, SimClock clock, IReadOnlyList<string> crewNames, int attempt)
    {
        Layer = 30;
        var dim = new ColorRect { Color = new Color(0, 0, 0, 0.55f), MouseFilter = Control.MouseFilterEnum.Stop };
        dim.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(dim);

        var root = UiKit.Panel(new Color(0.12f, 0.105f, 0.095f, 0.98f), Palette.Mustard, 22, 16);
        root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        root.OffsetLeft = 30; root.OffsetTop = 24; root.OffsetRight = -30; root.OffsetBottom = -24;
        AddChild(root);
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 12);
        root.AddChild(col);

        // Header
        var head = new HBoxContainer();
        head.AddThemeConstantOverride("separation", 14);
        col.AddChild(head);
        var titleCol = new VBoxContainer();
        titleCol.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        titleCol.AddChild(UiKit.Text($"AFTER-ACTION REPORT · {r.Title.ToUpperInvariant()}" + (attempt > 0 ? $" · ATTEMPT {attempt}" : ""), 20, Palette.Mustard));
        titleCol.AddChild(UiKit.Text(r.Headline, 18, r.Outcome switch
        {
            MissionOutcome.Success => Palette.Good,
            MissionOutcome.PartialSuccess or MissionOutcome.Aborted => Palette.Mustard,
            _ => Palette.Bad,
        }, wrap: true));
        head.AddChild(titleCol);
        head.AddChild(UiKit.Button("Back to the plan", () => BackToPlan?.Invoke(), 16));
        head.AddChild(UiKit.Button("Watch again", () => WatchAgain?.Invoke(), 16));
        head.AddChild(UiKit.Button("Close", QueueFree, 16));

        // Timeline
        var timeline = new TimelineView();
        timeline.Init(r, clock, crewNames);
        timeline.CustomMinimumSize = new Vector2(0, 250);
        timeline.MarkerClicked = tick => JumpTo?.Invoke(tick);
        col.AddChild(timeline);

        // Three columns
        var cols = new HBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        cols.AddThemeConstantOverride("separation", 16);
        col.AddChild(cols);
        cols.AddChild(Column("THE STORY OF THE NIGHT", r.Story.Select(l => l.Text), 1.25f));

        var middle = Column("THE CREW", [], 1f);
        var midBox = (VBoxContainer)middle.GetMeta("box").AsGodotObject();
        foreach (var c in r.Crew) midBox.AddChild(Scorecard(c));
        midBox.AddChild(Gap());
        midBox.AddChild(UiKit.Text("THE PLAN", 15, Palette.Mustard));
        foreach (var l in r.Objectives)
            midBox.AddChild(UiKit.Text(l.Text, 13, l.Text.StartsWith("Done") ? Palette.Good : l.Text.StartsWith("Did not") ? Palette.Bad : Palette.Cream.Darkened(0.3f), wrap: true));
        cols.AddChild(middle);

        var right = Column("LESSONS", r.Lessons.Select(l => "• " + l.Text), 1f, Palette.Cream);
        var rightBox = (VBoxContainer)right.GetMeta("box").AsGodotObject();
        AddSection(rightBox, "CHANGES FROM THE PLAN", r.Changes.Select(l => l.Text));
        AddSection(rightBox, "MONEY", r.Money.Select(l => l.Text));
        AddSection(rightBox, "CONSEQUENCES", r.Consequences.Select(l => l.Text));
        cols.AddChild(right);
    }

    private static Control Gap() => new Control { CustomMinimumSize = new Vector2(0, 6) };

    private static void AddSection(VBoxContainer box, string title, IEnumerable<string> lines)
    {
        box.AddChild(Gap());
        box.AddChild(UiKit.Text(title, 15, Palette.Mustard));
        foreach (var l in lines) box.AddChild(UiKit.Text(l, 13, Palette.Cream.Darkened(0.1f), wrap: true));
    }

    private static Control Column(string title, IEnumerable<string> lines, float stretch, Color? color = null)
    {
        var panel = UiKit.Panel(new Color(0.16f, 0.135f, 0.12f, 1f), Palette.PanelBorder, 14, 10);
        panel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        panel.SizeFlagsStretchRatio = stretch;
        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        panel.AddChild(scroll);
        var box = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        box.AddThemeConstantOverride("separation", 5);
        scroll.AddChild(box);
        box.AddChild(UiKit.Text(title, 15, Palette.Mustard));
        foreach (var l in lines) box.AddChild(UiKit.Text(l, 14, color ?? Palette.Cream.Darkened(0.05f), wrap: true));
        panel.SetMeta("box", box);
        return panel;
    }

    private static Control Scorecard(CrewScore c)
    {
        var card = UiKit.Panel(new Color(0.2f, 0.17f, 0.15f, 1f), Palette.CrewColor(c.Name), 10, 6);
        var v = new VBoxContainer();
        v.AddThemeConstantOverride("separation", 1);
        card.AddChild(v);
        var ending = c.Ending switch { "caught" => Palette.Bad, "slipped away" => Palette.Mustard, _ => Palette.Good };
        var h = new HBoxContainer();
        h.AddChild(UiKit.Text(c.Name, 16, Palette.CrewColor(c.Name)));
        h.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
        h.AddChild(UiKit.Text(c.Ending, 14, ending));
        v.AddChild(h);
        v.AddChild(UiKit.Text($"Tasks {c.TasksDone}/{c.TasksAssigned} · working {c.WorkSeconds} s · waiting {c.WaitSeconds} s · hiding {c.HideSeconds} s", 13, Palette.Cream.Darkened(0.15f)));
        v.AddChild(UiKit.Text($"Peak attention {c.PeakAttentionPercent}% · spotted {c.TimesSpotted}× · warnings {c.WarningsHeard} · orders followed {c.OrdersFollowed}, ignored {c.OrdersIgnored}", 13, Palette.Cream.Darkened(0.15f)));
        return card;
    }
}

/// <summary>The night as lanes on a time axis: what each crew member was doing, and the key moments.</summary>
public partial class TimelineView : Control
{
    private AfterActionReport _r = null!;
    private SimClock _clock = null!;
    private IReadOnlyList<string> _crew = [];
    private Font _font = null!;
    private int _hover = -1;
    public Action<long>? MarkerClicked;

    private const float Left = 150, Right = 30, Top = 40, Lane = 34;

    public void Init(AfterActionReport r, SimClock clock, IReadOnlyList<string> crewNames)
    {
        _r = r;
        _clock = clock;
        _crew = crewNames;
        _font = ThemeDB.FallbackFont;
        MouseFilter = MouseFilterEnum.Stop;
    }

    private float X(long tick) => Left + (Size.X - Left - Right) * Math.Clamp(tick / (float)Math.Max(1, _r.EndTick), 0, 1);

    private float LaneY(int? crewId) => crewId is int id && id < _crew.Count ? Top + 30 + id * Lane : Top + 4;

    public static Color StateColor(TimelineState s) => s switch
    {
        TimelineState.Moving => new Color("8d8170"),
        TimelineState.Working => Palette.Mustard,
        TimelineState.Waiting => new Color("5b5650"),
        TimelineState.Hiding => Palette.TealLight,
        TimelineState.Blocked => Palette.BurntOrange,
        TimelineState.Leaving => new Color("b9c7f0"),
        TimelineState.Caught => Palette.Bad,
        TimelineState.Gone => new Color("3a3530"),
        _ => new Color("4f6b55"),
    };

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), new Color(0.16f, 0.135f, 0.12f, 1f));
        DrawString(_font, new Vector2(12, 24), "TIMELINE · click a mark to replay from that moment", HorizontalAlignment.Left, -1, 15, Palette.Mustard);

        // time grid every 30 s
        int step = 30 * SimClock.TicksPerSecond;
        for (long t = 0; t <= _r.EndTick; t += step)
        {
            float x = X(t);
            DrawLine(new Vector2(x, Top + 22), new Vector2(x, Top + 30 + _crew.Count * Lane), new Color(1, 1, 1, 0.07f));
            if (t % (60 * SimClock.TicksPerSecond) == 0)
                DrawString(_font, new Vector2(x - 20, Top + 30 + _crew.Count * Lane + 18), _clock.TimeText(t), HorizontalAlignment.Center, 40, 13, Palette.Cream.Darkened(0.3f));
        }

        DrawString(_font, new Vector2(12, Top + 12), "The club", HorizontalAlignment.Left, -1, 14, Palette.Cream.Darkened(0.2f));
        for (int i = 0; i < _crew.Count; i++)
            DrawString(_font, new Vector2(12, LaneY(i) + 20), _crew[i], HorizontalAlignment.Left, -1, 15, Palette.CrewColor(_crew[i]));

        foreach (var s in _r.Timeline)
        {
            float x0 = X(s.From), x1 = Math.Max(X(s.To), x0 + 1);
            DrawRect(new Rect2(x0, LaneY(s.CrewId) + 6, x1 - x0, Lane - 12), StateColor(s.State));
        }

        for (int i = 0; i < _r.Markers.Count; i++)
        {
            var m = _r.Markers[i];
            float x = X(m.Tick), y = LaneY(m.CrewId) + (m.CrewId is null ? 8 : 3);
            var c = MarkerColor(m.Kind);
            float r = i == _hover ? 8 : 6;
            DrawColoredPolygon([new Vector2(x, y - r), new Vector2(x + r, y), new Vector2(x, y + r), new Vector2(x - r, y)], c);
            DrawPolyline([new Vector2(x, y - r), new Vector2(x + r, y), new Vector2(x, y + r), new Vector2(x - r, y), new Vector2(x, y - r)], Palette.Ink, 1.5f);
        }

        // legend
        float lx = Left;
        float ly = Size.Y - 10;
        foreach (var s in new[] { TimelineState.Moving, TimelineState.Working, TimelineState.Waiting, TimelineState.Hiding, TimelineState.Blocked, TimelineState.Done, TimelineState.Leaving, TimelineState.Caught })
        {
            DrawRect(new Rect2(lx, ly - 11, 14, 10), StateColor(s));
            string label = s switch { TimelineState.Done => "done / standing by", TimelineState.Hiding => "lying low", _ => s.ToString().ToLowerInvariant() };
            DrawString(_font, new Vector2(lx + 18, ly), label, HorizontalAlignment.Left, -1, 12, Palette.Cream.Darkened(0.25f));
            lx += 26 + _font.GetStringSize(label, HorizontalAlignment.Left, -1, 12).X;
        }

        if (_hover >= 0)
        {
            var m = _r.Markers[_hover];
            string text = $"{_clock.TimeTextWithSeconds(m.Tick)}  {m.Label}";
            var size = _font.GetStringSize(text, HorizontalAlignment.Left, -1, 14);
            float x = Math.Clamp(X(m.Tick) - size.X / 2, 4, Size.X - size.X - 12);
            var box = new Rect2(x, LaneY(m.CrewId) - 30, size.X + 12, 22);
            DrawRect(box, new Color(0.95f, 0.91f, 0.82f, 0.97f));
            DrawString(_font, box.Position + new Vector2(6, 16), text, HorizontalAlignment.Left, -1, 14, Palette.Ink);
        }
    }

    private static Color MarkerColor(Planner.Sim.Core.EventKind k) => k switch
    {
        EventKind.ObjectiveCompleted or EventKind.MissionComplete or EventKind.GotAway => Palette.Good,
        EventKind.Spotted or EventKind.Detained or EventKind.PlanStalled or EventKind.SlippedAway => Palette.Bad,
        EventKind.OrderSent or EventKind.PlanB => new Color("b9c7f0"),
        _ => Palette.Mustard,
    };

    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventMouseMotion mm)
        {
            int best = -1;
            float bestD = 12;
            for (int i = 0; i < _r.Markers.Count; i++)
            {
                var m = _r.Markers[i];
                float d = new Vector2(X(m.Tick), LaneY(m.CrewId) + (m.CrewId is null ? 8 : 3)).DistanceTo(mm.Position);
                if (d < bestD) { bestD = d; best = i; }
            }
            if (best != _hover) { _hover = best; QueueRedraw(); }
        }
        else if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } && _hover >= 0)
        {
            MarkerClicked?.Invoke(_r.Markers[_hover].Tick);
        }
    }

    public override void _Notification(int what)
    {
        if (what == NotificationResized) QueueRedraw();
    }

    /// <summary>For screenshots: show one marker's label as if hovered.</summary>
    public void HoverMarker(int index)
    {
        _hover = index;
        QueueRedraw();
    }
}
