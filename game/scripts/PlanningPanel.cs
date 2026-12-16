using Godot;
using Planner.Sim;
using Planner.Sim.Core;
using Planner.Sim.Planning;

namespace ThePlanner;

/// <summary>
/// The planning side panel next to the blueprint (vision §7, §8, §19). Basic level: assign crew (or press
/// "Fill in a basic plan"). Intermediate: priority order and "waits for". Advanced: earliest start times.
/// Every change is checked at once and rehearsed in a dry run, with reasons in plain language.
/// </summary>
public partial class PlanningPanel : CanvasLayer
{
    public const float Width = 640f;

    private MissionDefinition _mission = null!;
    private Plan _plan = null!;
    private PlanCheck? _check;
    private VBoxContainer _cards = null!;
    private VBoxContainer _crewRow = null!;
    private Label _summary = null!;
    private VBoxContainer _issues = null!;
    private Button _start = null!;
    private ScrollContainer _scroll = null!;

    public string? Selected { get; private set; }
    public Action? PlanChanged;
    public Action? StartRequested;
    public Action<string?>? SelectionChanged;

    private static readonly int[] StartTimes = Enumerable.Range(1, 12).Select(i => i * 2).Append(30).ToArray(); // minutes after start

    public void Init(MissionDefinition mission, Plan plan)
    {
        _mission = mission;
        _plan = plan;
        Layer = 10;

        var root = UiKit.Panel(padX: 16, padY: 12);
        root.SetAnchorsPreset(Control.LayoutPreset.RightWide);
        root.OffsetLeft = -Width;
        root.OffsetTop = 64;
        root.OffsetRight = -8;
        root.OffsetBottom = -8;
        AddChild(root);

        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 10);
        root.AddChild(col);

        col.AddChild(UiKit.Text("THE PLAN", 20, Palette.Mustard));
        col.AddChild(UiKit.Text(mission.Briefing, 14, Palette.Cream.Darkened(0.15f), wrap: true));

        _crewRow = new VBoxContainer();
        col.AddChild(_crewRow);

        var tools = new HBoxContainer();
        tools.AddThemeConstantOverride("separation", 8);
        tools.AddChild(UiKit.Button("Fill in a basic plan", FillBasic));
        tools.AddChild(UiKit.Button("Clear the plan", ClearPlan));
        col.AddChild(tools);

        _scroll = new ScrollContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        col.AddChild(_scroll);
        _cards = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _cards.AddThemeConstantOverride("separation", 8);
        _scroll.AddChild(_cards);

        var checkBox = UiKit.Panel(new Color(0.09f, 0.08f, 0.07f, 0.9f), Palette.PanelBorder, 12, 8);
        col.AddChild(checkBox);
        var checkCol = new VBoxContainer();
        checkCol.AddThemeConstantOverride("separation", 4);
        checkBox.AddChild(checkCol);
        _summary = UiKit.Text("", 17, Palette.Cream);
        checkCol.AddChild(_summary);
        checkCol.AddChild(UiKit.Text("The checks look at your plan's own logic only. How the night goes, you will see.", 13, Palette.Cream.Darkened(0.35f), wrap: true));
        _issues = new VBoxContainer();
        _issues.AddThemeConstantOverride("separation", 2);
        checkCol.AddChild(_issues);

        _start = UiKit.Button("Start the job", () => StartRequested?.Invoke(), 20, Palette.Mustard, Palette.Ink);
        _start.CustomMinimumSize = new Vector2(0, 48);
        col.AddChild(_start);
    }

    public void Show(PlanCheck check)
    {
        _check = check;
        RebuildCrew();
        RebuildCards();
        RebuildCheck();
    }

    public void ScrollToEnd() => Callable.From(() => _scroll.ScrollVertical = 100000).CallDeferred();

    public void Select(string? id)
    {
        Selected = id;
        SelectionChanged?.Invoke(id);
        RebuildCards();
    }

    private void Changed()
    {
        // Rebuild after the current input event has finished (the control that fired it is about to be replaced).
        Callable.From(() => PlanChanged?.Invoke()).CallDeferred();
    }

    private void FillBasic()
    {
        var basic = PlanValidator.AutoAssign(_mission);
        basic.Contingencies.AddRange(_plan.Contingencies); // keep the player's plan B cards
        CopyInto(basic);
        Changed();
    }

    private void ClearPlan()
    {
        CopyInto(new Plan(_mission.Objectives.Select(o => o.Id)));
        Changed();
    }

    private void CopyInto(Plan source)
    {
        _plan.Order.Clear();
        _plan.Order.AddRange(source.Order);
        foreach (var o in _mission.Objectives)
        {
            _plan.Assign(o.Id, source.AssigneeOf(o.Id));
            foreach (var w in _plan.WaitsFor(o.Id).ToList()) _plan.RemoveWait(o.Id, w);
            foreach (var w in source.WaitsFor(o.Id)) _plan.AddWait(o.Id, w);
            _plan.SetNotBefore(o.Id, source.NotBefore(o.Id));
        }
        _plan.Contingencies.Clear();
        _plan.Contingencies.AddRange(source.Contingencies);
    }

    private void RebuildCrew()
    {
        foreach (var c in _crewRow.GetChildren()) c.QueueFree();
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 6);
        _crewRow.AddChild(row);
        foreach (var c in _mission.Crew)
        {
            int tasks = _plan.Order.Count(id => _plan.AssigneeOf(id) == c.Name);
            var card = UiKit.Panel(new Color(0.18f, 0.15f, 0.13f, 1f), Palette.CrewColor(c.Name), 8, 6);
            card.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            var v = new VBoxContainer();
            v.AddThemeConstantOverride("separation", 0);
            card.AddChild(v);
            v.AddChild(UiKit.Text($"{c.Name} · {c.Specialty}", 15, Palette.CrewColor(c.Name)));
            var t = c.Traits;
            v.AddChild(UiKit.Text($"Social {t.Social} · Locks {t.Locks}", 12, Palette.Cream.Darkened(0.2f)));
            v.AddChild(UiKit.Text($"Aware {t.Awareness} · Nerve {t.Composure}", 12, Palette.Cream.Darkened(0.2f)));
            v.AddChild(UiKit.Text(tasks == 0 ? "no tasks" : $"{tasks} task{(tasks == 1 ? "" : "s")}", 12, tasks == 0 ? Palette.Cream.Darkened(0.45f) : Palette.Cream));
            row.AddChild(card);
        }
    }

    private void RebuildCards()
    {
        foreach (var c in _cards.GetChildren()) c.QueueFree();
        foreach (var id in _plan.Order) _cards.AddChild(Card(id));
        _cards.AddChild(PlanBSection());
    }

    // ---------- Plan B cards (advanced level) ----------

    private int _dTrigger, _dCrew, _dObjective, _dTime = 4, _dResponse, _dTakeObjective, _dTakeCrew;
    private static readonly string[] Triggers = ["the club becomes alarmed", "someone is caught", "an objective is not done by…"];
    private static readonly string[] Responses = ["call it off: everyone gets out", "everyone lies low for a minute", "someone else takes over an objective"];

    private Control PlanBSection()
    {
        var box = UiKit.Panel(new Color(0.14f, 0.13f, 0.16f, 1f), new Color("b9c7f0").Darkened(0.3f), 12, 8);
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 6);
        box.AddChild(col);
        col.AddChild(UiKit.Text("PLAN B (optional)", 15, new Color("b9c7f0")));
        col.AddChild(UiKit.Text("Prepare up to three “if this happens, do that” cards. They act by themselves when the moment comes, or when you order them during the job.", 13, Palette.Cream.Darkened(0.3f), wrap: true));

        var clock = new SimClock(_mission.StartSecondOfDay);
        for (int i = 0; i < _plan.Contingencies.Count; i++)
        {
            int index = i;
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 6);
            row.AddChild(UiKit.Text($"{i + 1}. " + _plan.Contingencies[i].Describe(Title, clock), 14, Palette.Cream, wrap: true));
            row.AddChild(UiKit.Button("x", () => { _plan.Contingencies.RemoveAt(index); Changed(); }, 12));
            col.AddChild(row);
        }
        if (_plan.Contingencies.Count >= Plan.MaxContingencies) return box;

        var ids = _mission.Objectives.Select(o => o.Id).ToList();
        var titles = _mission.Objectives.Select(o => o.Title).ToList();
        var crew = _mission.Crew.Select(c => c.Name).ToList();

        var when = new HFlowContainer();
        when.AddThemeConstantOverride("h_separation", 6);
        when.AddChild(UiKit.Text("If", 14, Palette.Cream));
        when.AddChild(UiKit.Choice(Triggers, _dTrigger, i => { _dTrigger = i; Callable.From(RebuildCards).CallDeferred(); }));
        if (_dTrigger == 1)
            when.AddChild(UiKit.Choice(new[] { "anyone" }.Concat(crew), _dCrew, i => _dCrew = i));
        if (_dTrigger == 2)
        {
            when.AddChild(UiKit.Choice(titles, _dObjective, i => _dObjective = i));
            when.AddChild(UiKit.Choice(StartTimes.Select(m => clock.TimeText(m * 60L * SimClock.TicksPerSecond)), _dTime, i => _dTime = i));
        }
        col.AddChild(when);

        var then = new HFlowContainer();
        then.AddThemeConstantOverride("h_separation", 6);
        then.AddChild(UiKit.Text("then", 14, Palette.Cream));
        then.AddChild(UiKit.Choice(Responses, _dResponse, i => { _dResponse = i; Callable.From(RebuildCards).CallDeferred(); }));
        if (_dResponse == 2)
        {
            then.AddChild(UiKit.Choice(crew, _dTakeCrew, i => _dTakeCrew = i));
            then.AddChild(UiKit.Text("takes over", 14, Palette.Cream));
            then.AddChild(UiKit.Choice(titles, _dTakeObjective, i => _dTakeObjective = i));
        }
        col.AddChild(then);

        col.AddChild(UiKit.Button("Add this plan B", () =>
        {
            var card = new Contingency(
                (TriggerKind)_dTrigger,
                _dTrigger == 1 && _dCrew > 0 ? crew[_dCrew - 1] : null,
                _dTrigger == 2 ? ids[_dObjective] : null,
                _dTrigger == 2 ? _mission.StartSecondOfDay + StartTimes[_dTime] * 60 : null,
                (ResponseKind)_dResponse,
                _dResponse == 2 ? ids[_dTakeObjective] : null,
                _dResponse == 2 ? crew[_dTakeCrew] : null);
            _plan.Contingencies.Add(card);
            Changed();
        }));
        return box;
    }

    private Control Card(string id)
    {
        var def = _mission.Objectives.First(o => o.Id == id);
        int number = Number(id);
        var who = _plan.AssigneeOf(id);
        bool selected = Selected == id;
        var border = who is null ? new Color(0.45f, 0.42f, 0.4f) : Palette.CrewColor(who);
        var card = new PanelContainer();
        var box = UiKit.Box(selected ? new Color(0.25f, 0.2f, 0.16f, 1f) : new Color(0.16f, 0.135f, 0.12f, 1f), border, selected ? 2 : 1, 6, 12, 8);
        box.BorderWidthLeft = 5;
        card.AddThemeStyleboxOverride("panel", box);
        card.GuiInput += e =>
        {
            if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) Select(selected ? null : id);
        };

        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 5);
        card.AddChild(col);

        var head = new HBoxContainer();
        head.AddThemeConstantOverride("separation", 8);
        head.AddChild(UiKit.Text($"{number}  {def.Title}", 17, Palette.Cream));
        if (def.Primary) head.AddChild(UiKit.Text("MAIN GOAL", 12, Palette.Mustard));
        head.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
        head.AddChild(UiKit.Button(UiKit.Glyph("▲", "Up"), () => { _plan.MoveInOrder(id, -1); Changed(); }, 12));
        head.AddChild(UiKit.Button(UiKit.Glyph("▼", "Down"), () => { _plan.MoveInOrder(id, 1); Changed(); }, 12));
        col.AddChild(head);

        col.AddChild(UiKit.Text(def.Description, 13, Palette.Cream.Darkened(0.3f), wrap: true));
        string needs = def.Requirement is { } r ? $"Needs {r.Label}{(r.Hard ? " (required)" : "")}" : "Anyone can do this";
        col.AddChild(UiKit.Text($"{needs}  ·  {_mission.Map.PlaceName(_mission.Map.Point(def.Point))}  ·  about {def.WorkTicks / SimClock.TicksPerSecond} s", 13, Palette.Cream.Darkened(0.15f)));

        // Who
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 8);
        row.AddChild(UiKit.Text("Who:", 14, Palette.Cream));
        var crew = _mission.Crew.ToList();
        var names = new List<string> { "nobody" };
        foreach (var c in crew)
        {
            string fit = def.Requirement is not { } req ? "" : req.IsMetBy(c.Traits) ? " (good fit)" : req.Hard ? " (can't)" : " (slow)";
            names.Add(c.Name + fit);
        }
        int sel = who is null ? 0 : crew.FindIndex(c => c.Name == who) + 1;
        row.AddChild(UiKit.Choice(names, sel, i => { _plan.Assign(id, i == 0 ? null : crew[i - 1].Name); Changed(); }));

        // Start time (advanced)
        row.AddChild(UiKit.Text("Start:", 14, Palette.Cream));
        var times = new List<string> { "any time" };
        times.AddRange(StartTimes.Select(m => new SimClock(_mission.StartSecondOfDay).TimeText(m * 60L * SimClock.TicksPerSecond)));
        int? nb = _plan.NotBefore(id);
        int timeSel = nb is null ? 0 : Array.IndexOf(StartTimes, (nb.Value - _mission.StartSecondOfDay) / 60) + 1;
        row.AddChild(UiKit.Choice(times, Math.Max(0, timeSel), i =>
        {
            _plan.SetNotBefore(id, i == 0 ? null : _mission.StartSecondOfDay + StartTimes[i - 1] * 60);
            Changed();
        }));
        col.AddChild(row);

        // Waits for (intermediate)
        var waits = new HFlowContainer();
        waits.AddThemeConstantOverride("h_separation", 6);
        waits.AddThemeConstantOverride("v_separation", 4);
        waits.AddChild(UiKit.Text("Waits for:", 14, Palette.Cream));
        foreach (var req in def.Requires)
            waits.AddChild(Chip($"{Number(req)} {Title(req)} (always)", null));
        foreach (var w in _plan.WaitsFor(id))
        {
            string wait = w;
            waits.AddChild(Chip($"{Number(w)} {Title(w)}", () => { _plan.RemoveWait(id, wait); Changed(); }));
        }
        var others = _plan.Order.Where(o => o != id && !def.Requires.Contains(o) && !_plan.WaitsFor(id).Contains(o)).ToList();
        if (others.Count > 0)
        {
            var add = UiKit.Choice(new[] { "+ add…" }.Concat(others.Select(o => $"{Number(o)} {Title(o)}")), 0, i =>
            {
                if (i > 0) { _plan.AddWait(id, others[i - 1]); Changed(); }
            }, 13);
            waits.AddChild(add);
        }
        col.AddChild(waits);

        // This objective's feedback
        if (_check != null)
            foreach (var issue in _check.Issues.Where(i => i.ObjectiveId == id))
                col.AddChild(UiKit.Text(issue.Text, 13, IssueColor(issue.Level), wrap: true));

        return card;
    }

    private Control Chip(string text, Action? remove)
    {
        var p = UiKit.Panel(new Color(0.27f, 0.22f, 0.18f, 1f), remove is null ? Palette.Mustard.Darkened(0.3f) : Palette.Cream.Darkened(0.4f), 6, 1);
        var h = new HBoxContainer();
        h.AddThemeConstantOverride("separation", 4);
        p.AddChild(h);
        h.AddChild(UiKit.Text(text, 13, remove is null ? Palette.Mustard : Palette.Cream));
        if (remove != null)
        {
            var x = UiKit.Button("x", remove, 12);
            x.CustomMinimumSize = new Vector2(22, 22);
            h.AddChild(x);
        }
        return p;
    }

    private void RebuildCheck()
    {
        if (_check is null) return;
        _summary.Text = _check.Summary;
        _summary.AddThemeColorOverride("font_color", _check.Ready ? (_check.Warnings > 0 ? Palette.Mustard : Palette.Good) : Palette.Bad);
        foreach (var c in _issues.GetChildren()) c.QueueFree();
        foreach (var issue in _check.Issues.Where(i => i.ObjectiveId is null || i.Level == IssueLevel.Problem).Take(6))
            _issues.AddChild(UiKit.Text("• " + issue.Text, 13, IssueColor(issue.Level), wrap: true));
        _start.Text = _check.Ready ? "Start the job" : "Start anyway (the plan has problems)";
    }

    private static Color IssueColor(IssueLevel level) => level switch
    {
        IssueLevel.Problem => Palette.Bad,
        IssueLevel.Warning => Palette.Mustard,
        _ => Palette.Cream.Darkened(0.3f),
    };

    private int Number(string id) => _mission.Objectives.ToList().FindIndex(o => o.Id == id) + 1;
    private string Title(string id) => _mission.Objectives.First(o => o.Id == id).Title;
}
