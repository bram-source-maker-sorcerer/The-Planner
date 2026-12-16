using Planner.Sim.Agents;
using Planner.Sim.Core;
using Planner.Sim.Planning;
using Planner.Sim.Reporting;

namespace Planner.Sim.Tests;

/// <summary>WP-6, vision risk 6: the after-action report accurately explains what was simulated.</summary>
public static class ReportTests
{
    private static readonly MissionDefinition Mission = MissionLibrary.LoadMission("marina-club");

    private static IEnumerable<(ulong Seed, Simulation Sim)> Nights(int count)
    {
        for (ulong s = 0; s < (ulong)count; s++)
        {
            var plan = PlanValidator.AutoAssign(Mission);
            if (s % 3 == 1) { plan.Assign("distract_bartender", null); plan.Assign("watch_terrace", null); }
            if (s % 3 == 2) plan.Contingencies.Add(new Contingency(TriggerKind.ClubAlarmed, null, null, null, ResponseKind.CallOff));
            var sim = new Simulation(Mission, s, plan);
            if (s % 4 == 0)
            {
                sim.Run(700);
                sim.Orders.Issue(new Order(OrderKind.Wait, "Dutch", Seconds: 10));
            }
            sim.RunToEnd(PlanValidator.MaxTicks);
            yield return (s, sim);
        }
    }

    [Test]
    public static void EveryReportLineTracesToRealEvents()
    {
        int lines = 0;
        foreach (var (seed, sim) in Nights(120))
        {
            var r = AfterActionReport.Build(sim);
            var ev = sim.Log.Events;
            foreach (var line in r.Story.Concat(r.Changes).Concat(r.Money).Concat(r.Consequences).Concat(r.Lessons))
            {
                lines++;
                Assert.True(line.EventIds.Count > 0, $"seed {seed}: line without a source: {line.Text}");
                foreach (var id in line.EventIds) Assert.True(id >= 0 && id < ev.Count, $"seed {seed}: bad event id in: {line.Text}");
                if (line.EventIds.Count == 1 && line.Tick >= 0)
                {
                    var e = ev[line.EventIds[0]];
                    Assert.Equal(e.Tick, line.Tick, $"seed {seed}: time of '{line.Text}'");
                    if (r.Story.Contains(line) && line.Text.Contains("  "))
                        Assert.True(line.Text.Contains(e.Text.TrimEnd('.')), $"seed {seed}: story line matches its event: {line.Text}");
                }
            }
            foreach (var line in r.Objectives)
            {
                if (line.Text.StartsWith("Done:"))
                    Assert.True(line.EventIds.Count == 1 && ev[line.EventIds[0]].Kind == EventKind.ObjectiveCompleted, $"seed {seed}: {line.Text}");
                if (line.Text.StartsWith("Did not happen:"))
                    Assert.True(line.EventIds.Count == 1 && ev[line.EventIds[0]].Kind == EventKind.ObjectiveDropped, $"seed {seed}: {line.Text}");
            }
            foreach (var m in r.Markers)
                Assert.True(ev[m.EventId].Tick == m.Tick && ev[m.EventId].Kind == m.Kind, $"seed {seed}: marker matches its event");
        }
        Program.Notes.Add($"Report traceability: {lines} report lines over 120 nights, every one linked to logged events");
    }

    [Test]
    public static void TimelineCoversTheWholeNightWithoutGaps()
    {
        foreach (var (seed, sim) in Nights(60))
        {
            var r = AfterActionReport.Build(sim);
            foreach (var a in sim.Agents.Where(a => a.Role == AgentRole.Crew))
            {
                var segs = r.Timeline.Where(s => s.CrewId == a.Id).ToList();
                Assert.True(segs.Count > 0 && segs[0].From == 0, $"seed {seed}: {a.Name}'s timeline starts at 21:00");
                for (int i = 1; i < segs.Count; i++)
                    Assert.Equal(segs[i - 1].To, segs[i].From, $"seed {seed}: {a.Name} segments are contiguous");
                Assert.Equal(r.EndTick, segs[^1].To, $"seed {seed}: {a.Name}'s timeline runs to the end");
                var caught = sim.Log.Events.FirstOrDefault(e => e.Kind == EventKind.Detained && e.ActorId == a.Id);
                if (caught != null)
                {
                    var c = segs.First(s => s.State == TimelineState.Caught);
                    Assert.True(Math.Abs(c.From - caught.Tick) <= 1, $"seed {seed}: {a.Name} shown as caught from the moment of the detention");
                }
            }
        }
    }

    [Test]
    public static void ScorecardsAndMoneyMatchTheLog()
    {
        foreach (var (seed, sim) in Nights(80))
        {
            var r = AfterActionReport.Build(sim);
            var ev = sim.Log.Events;
            foreach (var card in r.Crew)
            {
                var a = sim.FindAgent(card.Name)!;
                Assert.Equal(ev.Count(e => e.Kind == EventKind.ObjectiveCompleted && e.ActorId == a.Id), card.TasksDone, $"seed {seed}: {card.Name} tasks done");
                Assert.Equal(ev.Count(e => e.Kind == EventKind.Spotted && e.ActorId == a.Id), card.TimesSpotted, $"seed {seed}: {card.Name} spotted");
                Assert.Equal(ev.Any(e => e.Kind == EventKind.Detained && e.ActorId == a.Id), card.Ending == "caught", $"seed {seed}: {card.Name} ending");
                Assert.True(card.PeakAttentionPercent is >= 0 and <= 100, "attention in range");
            }
            bool delivered = sim.Objectives!.IsDone("deliver_ledger");
            int caught = ev.Count(e => e.Kind == EventKind.Detained);
            int expected = (delivered ? AfterActionReport.LedgerValue : 0) - AfterActionReport.Expenses - caught * AfterActionReport.CostPerCaught;
            string result = r.Money[^1].Text;
            Assert.True(result.EndsWith($"${Math.Abs(expected):N0}") && result.Contains(expected >= 0 ? "+" : "-"), $"seed {seed}: money result {result} vs {expected}");
        }
    }

    [Test]
    public static void ReportIsTheSameForTheSameNight()
    {
        var a = new Simulation(Mission, 5, PlanValidator.AutoAssign(Mission));
        var b = new Simulation(Mission, 5, PlanValidator.AutoAssign(Mission));
        a.RunToEnd(PlanValidator.MaxTicks);
        b.RunToEnd(PlanValidator.MaxTicks);
        string Flat(AfterActionReport r) => string.Join("\n", r.Story.Concat(r.Objectives).Concat(r.Lessons).Select(l => l.Text)) + string.Join(",", r.Crew);
        Assert.Equal(Flat(AfterActionReport.Build(a)), Flat(AfterActionReport.Build(b)), "identical report");
    }

    [Test]
    public static void LessonsComeFromWhatHappened()
    {
        int withLesson = 0;
        foreach (var (seed, sim) in Nights(90))
        {
            var r = AfterActionReport.Build(sim);
            Assert.True(r.Lessons.Count is >= 1 and <= 3, $"seed {seed}: one to three lessons");
            if (sim.Log.Events.Any(e => e.Kind == EventKind.Spotted))
            {
                withLesson++;
                Assert.True(r.Lessons.Any(l => l.EventIds.Any(id => sim.Log.Events[id].Kind is EventKind.Spotted or EventKind.OrderSent)),
                    $"seed {seed}: a night with a spotting gets a lesson about it");
            }
        }
        Assert.True(withLesson > 20, "enough nights with spottings were checked");
    }
}
