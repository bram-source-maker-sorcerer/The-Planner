using Godot;
using Planner.Sim;

namespace ThePlanner;

/// <summary>
/// Entry point. Creates the mission simulation, the world view, the camera and the HUD, and feeds real
/// time into the simulation each frame.
///
/// Command-line options (after "--"), used for automated screenshots in package reports:
///   --seed=N  --sim-seconds=S  --screenshot=path.png  --view=diorama|overlay|blueprint  --select=Name  --zoom=Z --focus=x,y
/// </summary>
public partial class Main : Node2D
{
    private SimHost _host = null!;
    private WorldView _world = null!;
    private Hud _hud = null!;
    private Camera2D _camera = null!;
    private Vector2 _panVelocity;

    public override void _Ready()
    {
        var args = ParseArgs();
        ulong seed = args.TryGetValue("seed", out var s) ? ulong.Parse(s) : 1979UL;

        var sim = new Simulation(MissionLibrary.LoadMission("marina-club"), seed);
        _host = new SimHost(sim);

        _world = new WorldView();
        _world.Init(_host);
        AddChild(_world);

        _camera = new Camera2D();
        AddChild(_camera);
        _camera.MakeCurrent();
        FitCamera();

        _hud = new Hud();
        _hud.Init(_host);
        _hud.ModeRequested = SetMode;
        AddChild(_hud);

        if (args.TryGetValue("screenshot", out var shotPath))
            _ = TakeScreenshotAndQuit(args, shotPath);
    }

    public override void _Process(double delta)
    {
        _host.Advance(delta);
        var pan = Vector2.Zero;
        if (Input.IsKeyPressed(Key.A) || Input.IsKeyPressed(Key.Left)) pan.X -= 1;
        if (Input.IsKeyPressed(Key.D) || Input.IsKeyPressed(Key.Right)) pan.X += 1;
        if (Input.IsKeyPressed(Key.W) || Input.IsKeyPressed(Key.Up)) pan.Y -= 1;
        if (Input.IsKeyPressed(Key.S) || Input.IsKeyPressed(Key.Down)) pan.Y += 1;
        _camera.Position += pan * (float)delta * 900f / _camera.Zoom.X;
        _hud.Refresh(_world.Selected);
    }

    public override void _UnhandledInput(InputEvent e)
    {
        switch (e)
        {
            case InputEventKey { Pressed: true, Echo: false } k:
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
            case InputEventMouseButton { Pressed: true } mb:
                if (mb.ButtonIndex == MouseButton.WheelUp) ZoomAt(1.12f);
                else if (mb.ButtonIndex == MouseButton.WheelDown) ZoomAt(1 / 1.12f);
                else if (mb.ButtonIndex == MouseButton.Left) _world.Selected = _world.AgentAt(GetGlobalMousePosition());
                break;
            case InputEventMouseMotion mm when (mm.ButtonMask & (MouseButtonMask.Right | MouseButtonMask.Middle)) != 0:
                _camera.Position -= mm.Relative / _camera.Zoom.X;
                break;
        }
    }

    private void SetMode(ViewMode mode)
    {
        _world.Mode = mode;
        _hud.Mode = mode;
    }

    private void ZoomAt(float factor)
    {
        var before = GetGlobalMousePosition();
        float z = Mathf.Clamp(_camera.Zoom.X * factor, 0.35f, 3f);
        _camera.Zoom = new Vector2(z, z);
        _camera.Position += before - GetGlobalMousePosition();
    }

    /// <summary>Fits the whole map into the screen area left free by the top bar and the event panel.</summary>
    private void FitCamera()
    {
        var view = GetViewportRect().Size;
        const float rightPanel = 450f, topBar = 64f, margin = 24f;
        var free = new Vector2(view.X - rightPanel - margin * 2, view.Y - topBar - margin * 2);
        var size = _world.WorldSize + new Vector2(0, WorldView.Px);
        float z = Mathf.Min(free.X / size.X, free.Y / size.Y);
        _camera.Zoom = new Vector2(z, z);
        // Centre of the free area, expressed as an offset from the screen centre, converted to world units.
        var freeCenter = new Vector2(margin + free.X / 2, topBar + margin + free.Y / 2);
        var offset = (freeCenter - view / 2) / z;
        _camera.Position = _world.WorldSize / 2 + new Vector2(0, -WorldView.Px / 2) - offset;
    }

    private async System.Threading.Tasks.Task TakeScreenshotAndQuit(Dictionary<string, string> args, string path)
    {
        _host.SetPaused(true);
        if (args.TryGetValue("sim-seconds", out var secs))
            _host.Sim.Run((int)(double.Parse(secs, System.Globalization.CultureInfo.InvariantCulture) * Planner.Sim.Core.SimClock.TicksPerSecond));
        if (args.TryGetValue("view", out var v))
            SetMode(v switch { "overlay" => ViewMode.DioramaWithBlueprint, "blueprint" => ViewMode.Blueprint, _ => ViewMode.Diorama });
        if (args.TryGetValue("select", out var who)) _world.Selected = _host.Sim.FindAgent(who);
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
        for (int i = 0; i < 4; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var image = GetViewport().GetTexture().GetImage();
        image.SavePng(path);
        GD.Print($"Screenshot saved: {path} (tick {_host.Sim.Clock.Tick})");
        GetTree().Quit();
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
