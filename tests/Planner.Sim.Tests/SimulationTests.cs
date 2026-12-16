using Planner.Sim.Agents;
using Planner.Sim.Core;

namespace Planner.Sim.Tests;

public static class SimulationTests
{
    private static Simulation NewSim(ulong seed) => new(MissionLibrary.LoadMission("marina-club"), seed);

    private static List<ulong> ChecksumsPerTick(Simulation sim, int ticks)
    {
        var sums = new List<ulong>();
        sim.Stepped += s => sums.Add(s.Checksum());
        sim.Run(ticks);
        return sums;
    }

    [Test]
    public static void SameSeedGivesIdenticalMission()
    {
        var a = ChecksumsPerTick(NewSim(42), 3000);
        var b = ChecksumsPerTick(NewSim(42), 3000);
        for (int i = 0; i < a.Count; i++) Assert.Equal(a[i], b[i], $"checksum at tick {i + 1}");
    }

    [Test]
    public static void DifferentSeedChangesTheGuests()
    {
        var a = NewSim(1);
        var b = NewSim(2);
        a.Run(1200);
        b.Run(1200);
        Assert.True(a.Checksum() != b.Checksum(), "different seeds diverge");
        var rosaA = a.FindAgent("Rosa")!;
        var rosaB = b.FindAgent("Rosa")!;
        Assert.Equal((rosaA.X, rosaA.Y), (rosaB.X, rosaB.Y), "scripted crew are unaffected by guest randomness");
    }

    [Test]
    public static void SpeedDoesNotChangeTheOutcome()
    {
        var reference = ChecksumsPerTick(NewSim(9), 2400);
        foreach (int speed in SimHost.Speeds)
        {
            var sim = NewSim(9);
            var sums = new List<ulong>();
            sim.Stepped += s => sums.Add(s.Checksum());
            var host = new SimHost(sim);
            host.SetSpeed(speed);
            double[] frames = [1 / 60.0, 1 / 144.0, 1 / 30.0, 0.25]; // uneven frame times, including a stutter
            int f = 0;
            while (sim.Clock.Tick < 2400) host.Advance(frames[f++ % frames.Length]);
            for (int i = 0; i < 2400; i++) Assert.Equal(reference[i], sums[i], $"speed {speed}× checksum at tick {i + 1}");
        }
    }

    [Test]
    public static void PauseStopsTimeAndResumeContinues()
    {
        var host = new SimHost(NewSim(5));
        host.Advance(1.0);
        long before = host.Sim.Clock.Tick;
        Assert.Equal(10L, before, "1 s at 1× = 10 ticks");
        host.SetPaused(true);
        Assert.Equal(0, host.Advance(30.0), "no ticks while paused");
        Assert.Equal(before, host.Sim.Clock.Tick, "clock frozen");
        host.SetPaused(false);
        host.SetSpeed(4);
        host.Advance(1.0);
        Assert.Equal(before + 20, host.Sim.Clock.Tick, "4× runs 40 ticks per second, capped at 20 per frame");
        host.Advance(0.5);
        Assert.Equal(before + 40, host.Sim.Clock.Tick, "next frame continues");
    }

    [Test]
    public static void CrewReachTheirRehearsalPositions()
    {
        var sim = NewSim(11);
        sim.Run(SimClock.TicksPerSecond * 300);
        var expected = new Dictionary<string, string>
        {
            ["Rosa"] = "ballroom_window", ["Dutch"] = "corridor_east", ["Teddy"] = "terrace_rail", ["Lou"] = "jetty_end",
        };
        foreach (var (name, point) in expected)
        {
            var a = sim.FindAgent(name)!;
            Assert.Equal(sim.Map.Point(point), a.Tile(sim.Map), $"{name} final position");
        }
        Assert.True(sim.Log.Events.All(e => e.Kind != EventKind.NoRoute), "no blocked routes in the mission data");
    }

    [Test]
    public static void WatchmanKeepsPatrolling()
    {
        var sim = NewSim(12);
        sim.Run(SimClock.TicksPerSecond * 600);
        var guard = sim.FindAgent("Night watchman")!;
        int laps = sim.Log.Events.Count(e => e.ActorId == guard.Id && e.Kind == EventKind.Arrived && e.Place == "corridor_west");
        Program.Notes.Add($"Night watchman completed {laps} patrol laps in 10 game minutes");
        Assert.True(laps >= 2, $"at least 2 laps in 10 minutes (got {laps})");
    }

    [Test]
    public static void NobodyEverStandsInAWall()
    {
        var sim = NewSim(13);
        sim.Stepped += s =>
        {
            foreach (var a in s.Agents)
                Assert.True(s.Map.IsWalkable(a.Tile(s.Map), 0), $"{a.Name} at tick {s.Clock.Tick} is on {s.Map.TileAt(a.Tile(s.Map))}");
        };
        sim.Run(SimClock.TicksPerSecond * 600);
    }

    [Test]
    public static void EventLogIsConsistent()
    {
        var sim = NewSim(14);
        sim.Run(SimClock.TicksPerSecond * 600);
        var events = sim.Log.Events;
        Assert.True(events.Count > 30, $"a busy log ({events.Count} events)");
        long lastTick = 0;
        foreach (var e in events)
        {
            Assert.True(e.Tick >= lastTick, "events in time order");
            lastTick = e.Tick;
            if (e.CausedBy is int c) Assert.True(c < e.Id && events[c].Tick <= e.Tick, $"event {e.Id} caused by earlier event");
            Assert.True(!string.IsNullOrWhiteSpace(e.Text) && !string.IsNullOrWhiteSpace(e.Cause), $"event {e.Id} has text and cause");
            if (e.Kind == EventKind.Arrived && e.ActorId >= 0 && sim.Agents[e.ActorId].Role != AgentRole.Guest)
                Assert.True(e.CausedBy is int d && events[d].Kind == EventKind.Departed && events[d].ActorId == e.ActorId,
                    $"arrival {e.Id} links back to its departure");
        }
    }

    [Test]
    public static void TenGameMinutesRunFast()
    {
        var sim = NewSim(15);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        sim.Run(SimClock.TicksPerSecond * 600);
        Program.Notes.Add($"Simulation speed: 10 game minutes (6,000 ticks, 10 characters) in {sw.ElapsedMilliseconds} ms");
        Assert.True(sw.ElapsedMilliseconds < 1500, "under 1.5 s");
    }

    [Test]
    public static void SimulationHasNoGodotDependency()
    {
        var asm = typeof(Simulation).Assembly;
        Assert.True(asm.GetReferencedAssemblies().All(r => !r.Name!.Contains("Godot", StringComparison.OrdinalIgnoreCase)), "no Godot assembly referenced");
        var root = FindRepoRoot();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(root, "src", "Planner.Sim"), "*.cs", SearchOption.AllDirectories))
            Assert.True(!File.ReadAllText(file).Contains("using Godot"), $"{Path.GetFileName(file)} must not use Godot");
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "global.json"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repo root not found");
    }
}
