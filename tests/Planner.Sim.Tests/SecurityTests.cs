using Planner.Sim.Agents;
using Planner.Sim.Core;
using Planner.Sim.Planning;

namespace Planner.Sim.Tests;

/// <summary>WP-4: attention, alert, the watchman, crew decisions and complications.</summary>
public static class SecurityTests
{
    private static readonly MissionDefinition Mission = MissionLibrary.LoadMission("marina-club");

    private static Plan Basic() => PlanValidator.AutoAssign(Mission);

    private static Plan Careless()
    {
        var p = Basic();
        p.Assign("distract_bartender", null);
        p.Assign("watch_terrace", null);
        return p;
    }

    private static (int ok, int partial, int failed, double minutes) Play(Func<Plan> plan, int seeds)
    {
        int ok = 0, partial = 0, failed = 0;
        long ticks = 0;
        for (ulong s = 0; s < (ulong)seeds; s++)
        {
            var sim = new Simulation(Mission, s, plan());
            var o = sim.RunToEnd(PlanValidator.MaxTicks);
            Assert.True(o != MissionOutcome.InProgress, $"seed {s} ended");
            if (o == MissionOutcome.Success) ok++; else if (o == MissionOutcome.PartialSuccess) partial++; else failed++;
            ticks += sim.Clock.Tick;
        }
        return (ok, partial, failed, ticks / (double)seeds / SimClock.TicksPerSecond / 60);
    }

    /// <summary>Vision §17: randomness must not undermine planning. A good plan clearly beats a careless one,
    /// yet a good plan can still go wrong and a careless one is not hopeless.</summary>
    [Test]
    public static void PlanningMattersButTheNightCanSurprise()
    {
        var basic = Play(Basic, 200);
        var careless = Play(Careless, 200);
        Program.Notes.Add($"Basic plan over 200 nights: {basic.ok} clean, {basic.partial} partial, {basic.failed} failed, average {basic.minutes:F1} min");
        Program.Notes.Add($"Careless plan (no lookout, no distraction) over 200 nights: {careless.ok} clean, {careless.partial} partial, {careless.failed} failed");
        Assert.True(basic.ok + basic.partial >= 110, "the basic plan usually works");
        Assert.True(basic.failed >= 10, "even a good plan sometimes goes wrong");
        Assert.True(basic.ok - careless.ok >= 60, "careful planning clearly pays off");
    }

    /// <summary>A plan whose logic holds must never get stuck on the night itself: it either works or fails
    /// for a reason on the night (spotted, caught, someone left). Regression for crew forgetting interrupted work.</summary>
    [Test]
    public static void SoundPlanNeverGetsStuckOnTheNight()
    {
        var stuck = new List<ulong>();
        for (ulong s = 0; s < 300; s++)
        {
            var sim = new Simulation(Mission, s, Basic());
            if (sim.RunToEnd(PlanValidator.MaxTicks) is MissionOutcome.Stalled or MissionOutcome.InProgress) stuck.Add(s);
        }
        Assert.True(stuck.Count == 0, $"stuck nights: {string.Join(",", stuck)}");
    }

    [Test]
    public static void EverySpottingAndDetentionIsExplained()
    {
        for (ulong s = 0; s < 60; s++)
        {
            var sim = new Simulation(Mission, s, Careless());
            sim.RunToEnd(PlanValidator.MaxTicks);
            var ev = sim.Log.Events;
            foreach (var e in ev)
            {
                if (e.Kind == EventKind.Spotted)
                {
                    Assert.True(e.Text.Contains(" spots ") && e.Place != null, $"seed {s}: spotted names who and where: {e.Text}");
                    Assert.True(ev.Any(x => x.Id > e.Id && x.Kind == EventKind.AlertChanged && x.CausedBy == e.Id) || ev.Any(x => x.Kind == EventKind.AlertChanged && x.Tick <= e.Tick && x.Text.Contains("alarmed")),
                        $"seed {s}: spotting raises the alert or the club is already alarmed");
                }
                if (e.Kind == EventKind.Detained)
                    Assert.True(e.CausedBy is int c && ev[c].Kind == EventKind.Spotted, $"seed {s}: a detention traces back to a spotting");
                if (e.Kind == EventKind.Decision)
                    Assert.True(e.CausedBy is int c2 && (ev[c2].Kind is EventKind.Warning or EventKind.Decision or EventKind.Arrived or EventKind.Departed), $"seed {s}: a decision links to what prompted it: {e.Text}");
                if (e.Kind == EventKind.ObjectiveDropped)
                    Assert.True(e.CausedBy is int c3 && ev[c3].Kind is EventKind.Detained or EventKind.Decision, $"seed {s}: a dropped objective links to its cause");
            }
            if (sim.Outcome is MissionOutcome.Failed or MissionOutcome.PartialSuccess)
                Assert.True(ev.Any(e => e.Kind is EventKind.Detained or EventKind.SlippedAway), $"seed {s}: a failure names who was lost");
        }
    }

    [Test]
    public static void DistractedBartenderDoesNotNotice()
    {
        for (ulong s = 0; s < 40; s++)
        {
            var sim = new Simulation(Mission, s, Basic());
            var sal = sim.FindAgent("Sal")!;
            sim.Stepped += x =>
            {
                if (!x.Security.IsDistracted(sal, x.Clock.Tick)) return;
                foreach (var e in x.Log.Events.Skip(Math.Max(0, x.Log.Count - 3)))
                    Assert.True(!(e.Tick == x.Clock.Tick - 1 && e.Kind is EventKind.Noticed or EventKind.Spotted && e.Text.StartsWith("Sal")), "Sal notices nothing while distracted");
            };
            sim.RunToEnd(PlanValidator.MaxTicks);
        }
    }

    [Test]
    public static void LookoutWarnsAndCrewDuckOutOfSight()
    {
        int warnings = 0, ducks = 0, withoutLookout = 0;
        for (ulong s = 0; s < 60; s++)
        {
            var sim = new Simulation(Mission, s, Basic());
            sim.RunToEnd(PlanValidator.MaxTicks);
            warnings += sim.Log.Events.Count(e => e.Kind == EventKind.Warning && e.Text.Contains(" radios "));
            ducks += sim.Log.Events.Count(e => e.Kind == EventKind.Decision && e.Text.Contains("ducks out of sight"));
            Assert.True(sim.Log.Events.All(e => !(e.Kind == EventKind.Warning && e.Text.StartsWith("Teddy radios Teddy"))), "the lookout never radios himself");
            var careless = new Simulation(Mission, s, Careless());
            careless.RunToEnd(PlanValidator.MaxTicks);
            withoutLookout += careless.Log.Events.Count(e => e.Kind == EventKind.Warning && e.Text.Contains(" radios "));
        }
        Program.Notes.Add($"60 nights with a lookout: {warnings} radio warnings, {ducks} times a crew member ducked out of sight");
        Assert.True(warnings > 30 && ducks > 10, "the lookout matters");
        Assert.Equal(0, withoutLookout, "no lookout, no radio warnings");
    }

    [Test]
    public static void ComplicationsAreVariedTimedAndAnnounced()
    {
        var seen = new Dictionary<string, int>();
        for (ulong s = 0; s < 200; s++)
        {
            var sim = new Simulation(Mission, s, Basic());
            var schedule = sim.Complications.Schedule;
            Assert.True(schedule.Count is >= 1 and <= 3, "one to three surprises a night");
            foreach (var (tick, def) in schedule)
            {
                seen[def.Id] = seen.GetValueOrDefault(def.Id) + 1;
                Assert.True(tick >= 45 * SimClock.TicksPerSecond && tick <= 240 * SimClock.TicksPerSecond, "within the time window");
            }
            sim.RunToEnd(PlanValidator.MaxTicks);
            int announced = sim.Log.Events.Count(e => e.Kind == EventKind.Complication);
            Assert.True(announced <= schedule.Count, "every surprise is announced once at most (a run can end before a late one)");
            var again = new Simulation(Mission, s, Basic());
            Assert.Equal(string.Join(",", schedule.Select(x => x.Def.Id + x.Tick)), string.Join(",", again.Complications.Schedule.Select(x => x.Def.Id + x.Tick)), "same seed, same surprises");
        }
        Program.Notes.Add("Complications drawn over 200 nights: " + string.Join(", ", seen.OrderBy(k => k.Key).Select(k => $"{k.Key} {k.Value}")));
        Assert.Equal(5, seen.Count, "all five kinds occur");
        Assert.True(seen.Values.All(v => v >= 40), "each kind is reasonably common");
    }

    [Test]
    public static void NobodyWalksThroughWallsOnARealNight()
    {
        for (ulong s = 0; s < 40; s++)
        {
            var sim = new Simulation(Mission, s, s % 2 == 0 ? Basic() : Careless());
            sim.Stepped += x =>
            {
                foreach (var a in x.Agents)
                    Assert.True(x.Map.IsWalkable(a.Tile(x.Map), 4) || a.Tile(x.Map) == new World.GridPos(33, 13),
                        $"seed {s}: {a.Name} at tick {x.Clock.Tick} is on {x.Map.TileAt(a.Tile(x.Map))}");
            };
            sim.RunToEnd(PlanValidator.MaxTicks);
        }
    }

    [Test]
    public static void FullNightIsDeterministic()
    {
        for (ulong s = 0; s < 10; s++)
        {
            var a = new Simulation(Mission, s, Basic());
            var b = new Simulation(Mission, s, Basic());
            a.RunToEnd(PlanValidator.MaxTicks);
            b.RunToEnd(PlanValidator.MaxTicks);
            Assert.Equal(a.Checksum(), b.Checksum(), $"seed {s} final checksum");
            Assert.Equal(a.Log.Count, b.Log.Count, $"seed {s} event count");
        }
    }

    [Test]
    public static void SpeedStillDoesNotChangeTheNight()
    {
        var reference = new List<ulong>();
        var r = new Simulation(Mission, 21, Basic());
        r.Stepped += x => reference.Add(x.Checksum());
        r.Run(3000);
        var sim = new Simulation(Mission, 21, Basic());
        var sums = new List<ulong>();
        sim.Stepped += x => sums.Add(x.Checksum());
        var host = new SimHost(sim);
        host.SetSpeed(4);
        while (sim.Clock.Tick < 3000) host.Advance(1 / 47.0);
        for (int i = 0; i < 3000; i++) Assert.Equal(reference[i], sums[i], $"tick {i + 1}");
    }
}
