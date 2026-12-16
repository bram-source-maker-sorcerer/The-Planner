using Godot;
using Planner.Sim;
using Planner.Sim.Planning;

namespace ThePlanner;

/// <summary>
/// Entry point. Starts in planning (blueprint + plan panel); "Start the job" runs the mission with the plan
/// in the living diorama; "Back to the plan" returns with the plan kept, so the player can improve it.
///
/// Command-line options (after "--"), used for automated screenshots in package reports:
///   --seed=N --plan=basic --start --sim-seconds=S --screenshot=path.png --view=diorama|overlay|blueprint
///   --select=Name --objective=id --zoom=Z --focus=x,y
/// </summary>
public partial class Main : Node2D
{
    private MissionDefinition _mission = null!;
    private Plan _plan = null!;
    private ulong _seed;
    private SimHost _host = null!;
    private WorldView _world = null!;
    private Camera2D _camera = null!;
    private Hud? _hud;
    private PlanningPanel? _planning;
    private CanvasLayer? _planBar;
    private bool _executing;
    private int _night;

    public override void _Ready()
    {
        var args = ParseArgs();
        _seed = args.TryGetValue("seed", out var s) ? ulong.Parse(s) : 1979UL;
        _mission = MissionLibrary.LoadMission("marina-club");
        _plan = args.TryGetValue("plan", out var p) && p is "basic" or "careless"
            ? PlanValidator.AutoAssign(_mission)
            : new Plan(_mission.Objectives.Select(o => o.Id));
        if (p == "careless")
        {
            _plan.Assign("distract_bartender", null);
            _plan.Assign("watch_terrace", null);
        }
        if (args.TryGetValue("planb", out var pb) && pb == "alarm")
            _plan.Contingencies.Add(new Contingency(TriggerKind.ClubAlarmed, null, null, null, ResponseKind.CallOff));

        _world = new WorldView();
        AddChild(_world);
        _camera = new Camera2D();
        AddChild(_camera);
        _camera.MakeCurrent();

        if (args.ContainsKey("start")) StartExecution(); // night 0 = the seed given
        else EnterPlanning();

        if (args.TryGetValue("screenshot", out var shotPath))
            _ = TakeScreenshotAndQuit(args, shotPath);
    }

    // ---------- Planning ----------

    private void EnterPlanning()
    {
        _executing = false;
        _hud?.QueueFree();
        _hud = null;
        _host = new SimHost(new Simulation(_mission, _seed)); // a still picture of 21:00, nothing runs
        _host.SetPaused(true);
        _world.Init(_host);
        _world.Mode = ViewMode.Blueprint;
        _world.PlanToShow = _plan;
        _world.Selected = null;

        _planBar = new CanvasLayer { Layer = 10 };
        var bar = UiKit.Panel();
        bar.SetAnchorsPreset(Control.LayoutPreset.TopWide);
        bar.OffsetBottom = 56;
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 14);
        bar.AddChild(row);
        row.AddChild(UiKit.Text(_mission.Name.ToUpperInvariant(), 20, Palette.Mustard));
        row.AddChild(UiKit.Text("Planning · San Corvo, 1979 · the job starts at 21:00", 16, Palette.Cream.Darkened(0.25f)));
        row.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
        row.AddChild(UiKit.Text("Click a card or a marker · wheel to zoom · drag to pan", 13, Palette.Cream.Darkened(0.35f)));
        _planBar.AddChild(bar);
        AddChild(_planBar);

        _planning = new PlanningPanel();
        _planning.Init(_mission, _plan);
        _planning.PlanChanged = RefreshPlan;
        _planning.StartRequested = () => Callable.From(StartNewNight).CallDeferred();
        _planning.SelectionChanged = id => _world.HighlightObjective = id;
        AddChild(_planning);
        RefreshPlan();
        FitCamera();
    }

    private void RefreshPlan()
    {
        var check = PlanValidator.Check(_mission, _plan, _seed);
        _planning?.Show(check);
    }

    // ---------- Execution ----------

    /// <summary>Each new attempt is a new night (new surprises); "Watch again" replays the same night exactly.</summary>
    private void StartNewNight()
    {
        _night++;
        StartExecution();
    }

    private ulong NightSeed => _seed + (ulong)_night * 7919UL;

    private List<IssuedOrder>? _replayOrders;

    private void StartExecution()
    {
        var replay = _replayOrders;
        _replayOrders = null;
        _executing = true;
        _planning?.QueueFree();
        _planning = null;
        _planBar?.QueueFree();
        _planBar = null;
        _hud?.QueueFree();

        _host = new SimHost(new Simulation(_mission, NightSeed, _plan, replayOrders: replay));
        _world.Init(_host);
        _world.Mode = ViewMode.Diorama;
        _world.PlanToShow = null;
        _world.HighlightObjective = null;
        _world.Selected = null;

        _hud = new Hud();
        _hud.Night = _night;
        _hud.Init(_host);
        _hud.ModeRequested = SetMode;
        _hud.BackToPlanRequested = () => Callable.From(EnterPlanning).CallDeferred();
        _hud.ReportRequested = ShowReport;
        _hud.WatchAgainRequested = () =>
        {
            _replayOrders = _host.Sim.Orders.Issued.ToList(); // same night, same orders
            Callable.From(StartExecution).CallDeferred();
        };
        AddChild(_hud);
        FitCamera();
    }

    private ReportView? _report;

    private void ShowReport()
    {
        _host.SetPaused(true);
        _report?.QueueFree();
        var r = Planner.Sim.Reporting.AfterActionReport.Build(_host.Sim);
        _report = new ReportView();
        _report.Init(r, _host.Sim.Clock, _host.Sim.Agents.Where(a => a.Role == Planner.Sim.Agents.AgentRole.Crew).Select(a => a.Name).ToList(), _night);
        _report.BackToPlan = () => { _report?.QueueFree(); Callable.From(EnterPlanning).CallDeferred(); };
        _report.WatchAgain = () =>
        {
            _replayOrders = _host.Sim.Orders.Issued.ToList();
            _report?.QueueFree();
            Callable.From(StartExecution).CallDeferred();
        };
        _report.JumpTo = tick =>
        {
            _replayOrders = _host.Sim.Orders.Issued.ToList();
            _report?.QueueFree();
            Callable.From(() => ReplayFrom(tick)).CallDeferred();
        };
        AddChild(_report);
    }

    /// <summary>Replays the same night (same orders) and stops a few seconds before the chosen moment.</summary>
    private void ReplayFrom(long tick)
    {
        StartExecution();
        long target = Math.Max(0, tick - 5 * Planner.Sim.Core.SimClock.TicksPerSecond);
        while (_host.Sim.Clock.Tick < target && _host.Sim.Outcome == MissionOutcome.InProgress) _host.Sim.Step();
        _host.SetPaused(true);
    }

    public override void _Process(double delta)
    {
        if (_executing) _host.Advance(delta);
        var pan = Vector2.Zero;
        if (Input.IsKeyPressed(Key.A) || Input.IsKeyPressed(Key.Left)) pan.X -= 1;
        if (Input.IsKeyPressed(Key.D) || Input.IsKeyPressed(Key.Right)) pan.X += 1;
        if (Input.IsKeyPressed(Key.W) || Input.IsKeyPressed(Key.Up)) pan.Y -= 1;
        if (Input.IsKeyPressed(Key.S) || Input.IsKeyPressed(Key.Down)) pan.Y += 1;
        _camera.Position += pan * (float)delta * 900f / _camera.Zoom.X;
        _hud?.Refresh(_world.Selected);
    }

    public override void _UnhandledInput(InputEvent e)
    {
        switch (e)
        {
            case InputEventKey { Pressed: true, Echo: false } k when _executing:
                switch (k.Keycode)
                {
                    case Key.Space: _host.TogglePause(); break;
                    case Key.Key1: _host.SetSpeed(1); break;
                    case Key.Key2: _host.SetSpeed(2); break;
                    case Key.Key3: _host.SetSpeed(4); break;
                    case Key.B: SetMode(Hud.NextMode(_world.Mode)); break;
                    case Key.F: FitCamera(); break;
                    case Key.Escape: _world.Selected = null; break;
                }
                break;
            case InputEventKey { Pressed: true, Echo: false, Keycode: Key.F }:
                FitCamera();
                break;
            case InputEventMouseButton { Pressed: true } mb:
                if (mb.ButtonIndex == MouseButton.WheelUp) ZoomAt(1.12f);
                else if (mb.ButtonIndex == MouseButton.WheelDown) ZoomAt(1 / 1.12f);
                else if (mb.ButtonIndex == MouseButton.Left)
                {
                    if (_executing) _world.Selected = _world.AgentAt(GetGlobalMousePosition());
                    else _planning?.Select(_world.ObjectiveAt(GetGlobalMousePosition()));
                }
                break;
            case InputEventMouseMotion mm when (mm.ButtonMask & (MouseButtonMask.Right | MouseButtonMask.Middle | MouseButtonMask.Left)) != 0:
                if (_executing && (mm.ButtonMask & MouseButtonMask.Left) != 0) break;
                _camera.Position -= mm.Relative / _camera.Zoom.X;
                break;
        }
    }

    private void SetMode(ViewMode mode)
    {
        _world.Mode = mode;
        if (_hud != null) _hud.Mode = mode;
    }

    private void ZoomAt(float factor)
    {
        var before = GetGlobalMousePosition();
        float z = Mathf.Clamp(_camera.Zoom.X * factor, 0.35f, 3f);
        _camera.Zoom = new Vector2(z, z);
        _camera.Position += before - GetGlobalMousePosition();
    }

    /// <summary>Fits the whole map into the screen area left free by the top bar and the side panel.</summary>
    private void FitCamera()
    {
        var view = GetViewportRect().Size;
        float rightPanel = _executing ? 450f : PlanningPanel.Width + 16f;
        const float topBar = 64f, margin = 24f;
        var free = new Vector2(view.X - rightPanel - margin * 2, view.Y - topBar - margin * 2);
        var size = _world.WorldSize + new Vector2(0, WorldView.Px);
        float z = Mathf.Min(free.X / size.X, free.Y / size.Y);
        _camera.Zoom = new Vector2(z, z);
        var freeCenter = new Vector2(margin + free.X / 2, topBar + margin + free.Y / 2);
        var offset = (freeCenter - view / 2) / z;
        _camera.Position = _world.WorldSize / 2 + new Vector2(0, -WorldView.Px / 2) - offset;
    }

    private async System.Threading.Tasks.Task TakeScreenshotAndQuit(Dictionary<string, string> args, string path)
    {
        if (_executing)
        {
            _host.SetPaused(true);
            if (args.TryGetValue("sim-seconds", out var secs))
                _host.Sim.Run((int)(double.Parse(secs, System.Globalization.CultureInfo.InvariantCulture) * Planner.Sim.Core.SimClock.TicksPerSecond));
        }
        if (args.TryGetValue("view", out var v))
            SetMode(v switch { "overlay" => ViewMode.DioramaWithBlueprint, "blueprint" => ViewMode.Blueprint, _ => ViewMode.Diorama });
        if (args.TryGetValue("select", out var who)) _world.Selected = _host.Sim.FindAgent(who);
        if (args.TryGetValue("objective", out var obj)) _planning?.Select(obj);
        if (args.ContainsKey("scroll")) _planning?.ScrollToEnd();
        if (args.ContainsKey("report"))
        {
            _host.Sim.RunToEnd(Planner.Sim.Planning.PlanValidator.MaxTicks);
            ShowReport();
            if (args.TryGetValue("hover", out var hv)) Callable.From(() => HoverFirst(int.Parse(hv))).CallDeferred();
        }
        if (args.TryGetValue("zoom", out var zs))
        {
            float z = float.Parse(zs, System.Globalization.CultureInfo.InvariantCulture);
            _camera.Zoom = new Vector2(z, z);
        }
        if (args.TryGetValue("focus", out var f))
        {
            var parts = f.Split(',');
            _camera.Position = new Vector2(float.Parse(parts[0]), float.Parse(parts[1])) * WorldView.Px;
        }
        for (int i = 0; i < 6; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var image = GetViewport().GetTexture().GetImage();
        image.SavePng(path);
        GD.Print($"Screenshot saved: {path} (tick {_host.Sim.Clock.Tick})");
        GetTree().Quit();
    }

    private void HoverFirst(int index)
    {
        foreach (var n in _report!.FindChildren("*", "", true, false))
            if (n is TimelineView tv) tv.HoverMarker(index);
    }

    private static Dictionary<string, string> ParseArgs()
    {
        var d = new Dictionary<string, string>();
        foreach (var a in OS.GetCmdlineUserArgs())
        {
            var t = a.TrimStart('-');
            int eq = t.IndexOf('=');
            if (eq > 0) d[t[..eq]] = t[(eq + 1)..];
            else d[t] = "true";
        }
        return d;
    }
}
