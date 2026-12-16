using Planner.Sim.Agents;
using Planner.Sim.Core;
using Planner.Sim.Planning;

namespace Planner.Sim.Tests;

public static class PlanningTests
{
    private static readonly MissionDefinition Mission = MissionLibrary.LoadMission("marina-club");

    private static Plan Auto() => PlanValidator.AutoAssign(Mission);

    private static bool Has(PlanCheck c, IssueLevel level, string text) =>
        c.Issues.Any(i => i.Level == level && i.Text.Contains(text, StringComparison.OrdinalIgnoreCase));

    [Test]
    public static void MissionHasNineObjectivesAndTwoMainGoals()
    {
        Assert.Equal(9, Mission.Objectives.Count, "objectives");
        Assert.Equal(2, Mission.Objectives.Count(o => o.Primary), "main goals");
        Assert.Equal(4, Mission.Crew.Count(), "crew");
        Assert.True(Mission.Briefing.Length > 40, "briefing text");
    }

    [Test]
    public static void BasicPlanIsAssignedSensibly()
    {
        var p = Auto();
        Assert.Equal("Rosa", p.AssigneeOf("join_party"), "social objective to Rosa");
        Assert.Equal("Rosa", p.AssigneeOf("distract_bartender"), "bartender to Rosa");
        Assert.Equal("Teddy", p.AssigneeOf("watch_terrace"), "lookout to Teddy");
        Assert.Equal("Dutch", p.AssigneeOf("open_office_door"), "tier-2 lock to Dutch");
        Assert.Equal(p.AssigneeOf("take_ledger"), p.AssigneeOf("deliver_ledger"), "ledger carrier delivers it");
    }

    [Test]
    public static void BasicPlanHoldsTogether()
    {
        var check = PlanValidator.Check(Mission, Auto(), 1979);
        Assert.True(check.Ready, "no problems: " + string.Join(" | ", check.Issues.Select(i => i.Text)));
        Assert.Equal(MissionOutcome.Success, check.LogicOutcome, "the plan's own logic works");
        Assert.True(check.Issues.All(i => !i.Text.Contains("21:0") && !i.Text.Contains("Dry run")), "no predicted times or outcomes are shown (D5)");
        var sim = new Simulation(Mission, 1979, Auto(), SimOptions.LogicOnly);
        Assert.Equal(MissionOutcome.Success, sim.RunToEnd(PlanValidator.MaxTicks), "logic-only run succeeds");
        var map = sim.Map;
        Assert.Equal(World.TileKind.Door, map.TileAt(new World.GridPos(30, 12)), "office door opened in this run");
        Assert.Equal(World.TileKind.LockedDoor, Mission.Map.TileAt(new World.GridPos(30, 12)), "the mission's own map is untouched");
    }

    [Test]
    public static void EmptyPlanIsNotReady()
    {
        var c = PlanValidator.Check(Mission, new Plan(Mission.Objectives.Select(o => o.Id)), 1);
        Assert.True(!c.Ready, "not ready");
        Assert.True(Has(c, IssueLevel.Problem, "Nobody is assigned to the main goal"), "names the missing main goal");
        Assert.True(Has(c, IssueLevel.Note, "has nothing to do"), "notes idle crew");
    }

    [Test]
    public static void HardSkillIsRequired()
    {
        var p = Auto();
        p.Assign("open_office_door", "Teddy");
        var c = PlanValidator.Check(Mission, p, 1);
        Assert.True(Has(c, IssueLevel.Problem, "Teddy cannot do “Open the office door”: it needs Locks 7 and Teddy has 2"), "explains the lock tier");
    }

    [Test]
    public static void WeakSocialSkillIsAWarningAndTakesLonger()
    {
        var p = Auto();
        p.Assign("join_party", "Dutch");
        p.Assign("distract_bartender", "Dutch");
        var c = PlanValidator.Check(Mission, p, 1);
        Assert.True(Has(c, IssueLevel.Warning, "Dutch is not ideal for “Distract the bartender”"), "warning names the objective");
        var def = Mission.Objectives.First(o => o.Id == "distract_bartender");
        var dutch = Mission.Crew.First(x => x.Name == "Dutch").Traits;
        var rosa = Mission.Crew.First(x => x.Name == "Rosa").Traits;
        Assert.True(def.WorkTicksFor(dutch) > def.WorkTicks && def.WorkTicksFor(rosa) < def.WorkTicks, "skill changes duration");
    }

    [Test]
    public static void LedgerMustBeCarriedByWhoeverTakesIt()
    {
        var p = Auto();
        p.Assign("deliver_ledger", "Lou");
        var c = PlanValidator.Check(Mission, p, 1);
        Assert.True(Has(c, IssueLevel.Problem, "must be done by whoever does “Take the Harbour Ledger”"), "carrier rule explained");
    }

    [Test]
    public static void CircularWaitsAreExplained()
    {
        var p = Auto();
        p.AddWait("watch_terrace", "signal_boat");
        p.AddWait("signal_boat", "watch_terrace");
        var c = PlanValidator.Check(Mission, p, 1);
        Assert.True(Has(c, IssueLevel.Problem, "wait for each other, so neither can ever start"), "two-way circle");
    }

    [Test]
    public static void WaitingForYourOwnLaterTaskIsCaught()
    {
        var p = Auto();
        p.MoveInOrder("take_ledger", -10); // Dutch would try to take the ledger before opening the office
        var c = PlanValidator.Check(Mission, p, 1);
        Assert.True(Has(c, IssueLevel.Problem, "own later task"), "order trap explained: " + string.Join(" | ", c.Issues.Select(i => i.Text)));
    }

    [Test]
    public static void WaitingForSomethingNobodyDoesIsCaught()
    {
        var p = Auto();
        p.Assign("signal_boat", null);
        var c = PlanValidator.Check(Mission, p, 1);
        Assert.True(Has(c, IssueLevel.Problem, "nobody is assigned to “Signal the boat”"), "unassigned prerequisite");
    }

    [Test]
    public static void StartTimeIsRespected()
    {
        var p = Auto();
        int at = SimClock.ParseTimeOfDay("21:06");
        p.SetNotBefore("take_ledger", at);
        var sim = new Simulation(Mission, 5, p, SimOptions.LogicOnly);
        Assert.Equal(MissionOutcome.Success, sim.RunToEnd(PlanValidator.MaxTicks), "still succeeds");
        long started = sim.Objectives!.StartedTick("take_ledger")!.Value;
        Assert.True(started >= 6 * 60 * SimClock.TicksPerSecond, $"ledger taken at {sim.Clock.TimeText(started)}, not before 21:06");
        Assert.True(sim.Log.Events.Any(e => e.Kind == EventKind.Waiting && e.Text.Contains("waiting until 21:06")), "the wait is visible");
    }

    [Test]
    public static void ExtraWaitIsRespected()
    {
        var p = Auto();
        p.AddWait("open_service_door", "watch_terrace"); // Dutch waits until the lookout is in place
        var sim = new Simulation(Mission, 5, p, SimOptions.LogicOnly);
        sim.RunToEnd(PlanValidator.MaxTicks);
        var t = sim.Objectives!;
        Assert.True(t.StartedTick("open_service_door") >= t.DoneTick("watch_terrace"), "service door only after the lookout is in place");
    }

    /// <summary>
    /// Vision risk 2: crew reliably understand dependencies. 500 random plans; in every run no objective starts
    /// before everything it waits for is done, before its start time, or twice; every run ends (success or a
    /// detected stall, never a silent hang); and the checker's verdict matches what actually happens.
    /// </summary>
    [Test]
    public static void FiveHundredRandomPlansNeverBreakDependencies()
    {
        var rng = new SimRandom(2026);
        var crew = Mission.Crew.Select(c => c.Name).ToArray();
        var ids = Mission.Objectives.Select(o => o.Id).ToArray();
        int success = 0, stalled = 0, problemsPredicted = 0, mismatches = 0;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        for (int run = 0; run < 500; run++)
        {
            bool fromBasic = rng.Chance(65);
            var plan = fromBasic ? Auto() : new Plan(ids);
            foreach (var id in ids)
                if (rng.Chance(fromBasic ? 15 : 70)) plan.Assign(id, crew[rng.Range(0, crew.Length)]);
            for (int k = rng.Range(0, fromBasic ? 3 : 4); k > 0; k--) plan.AddWait(ids[rng.Range(0, ids.Length)], ids[rng.Range(0, ids.Length)]);
            for (int k = rng.Range(0, 3); k > 0; k--) plan.MoveInOrder(ids[rng.Range(0, ids.Length)], rng.Range(-3, 4));
            if (rng.Chance(30)) plan.SetNotBefore(ids[rng.Range(0, ids.Length)], SimClock.ParseTimeOfDay("21:00") + rng.Range(1, 8) * 60);

            ulong seed = (ulong)run;
            var check = PlanValidator.Check(Mission, plan, seed);
            var logic = new Simulation(Mission, seed, plan, SimOptions.LogicOnly);
            var logicOutcome = logic.RunToEnd(PlanValidator.MaxTicks);
            Assert.True(logicOutcome != MissionOutcome.InProgress, $"run {run} (logic) ended (no silent hang)");
            if (logicOutcome == MissionOutcome.Success) success++; else stalled++;
            if (!check.Ready) problemsPredicted++;
            if (check.Ready != (logicOutcome == MissionOutcome.Success)) mismatches++;
            CheckDependencyOrder(logic, run);

            // The real night, with surprises and reactions: the same rules must hold, and it must always end.
            var full = new Simulation(Mission, seed, plan);
            Assert.True(full.RunToEnd(PlanValidator.MaxTicks) != MissionOutcome.InProgress, $"run {run} (full) ended");
            CheckDependencyOrder(full, run);
        }
        Program.Notes.Add($"500 random plans (each run twice: logic only, and the full night) in {sw.ElapsedMilliseconds} ms: logic {success} worked, {stalled} stuck; checker flagged {problemsPredicted}; verdict mismatches {mismatches}");
        Assert.Equal(0, mismatches, "checker verdict matches the real outcome");
        Assert.True(success > 20 && stalled > 20, "the sample covers both good and broken plans");
    }

    private static void CheckDependencyOrder(Simulation sim, int run)
    {
        var t = sim.Objectives!;
        var started = new HashSet<string>();
        foreach (var e in sim.Log.Events.Where(e => e.Kind == EventKind.ObjectiveStarted))
        {
            var def = t.Objectives.First(o => e.Text.EndsWith(o.Title));
            Assert.True(started.Add(def.Id), $"run {run}: {def.Id} started twice");
            foreach (var p in t.AllPrerequisites(def.Id))
                Assert.True(t.DoneTick(p) is long d && d <= e.Tick, $"run {run}: {def.Id} started before {p} was done");
            Assert.True(e.Tick >= t.NotBeforeTick(def.Id), $"run {run}: {def.Id} started before its start time");
            var worker = sim.Agents[e.ActorId];
            Assert.Equal(t.Plan.AssigneeOf(def.Id), worker.Name, $"run {run}: {def.Id} done by the assigned crew member");
            Assert.True(!t.IsDropped(def.Id) || t.DoneTick(def.Id) is null, $"run {run}: {def.Id} is not both dropped and done");
        }
    }

    [Test]
    public static void ReportChainLinksCompletionToItsCause()
    {
        var sim = new Simulation(Mission, 3, Auto(), SimOptions.LogicOnly);
        sim.RunToEnd(PlanValidator.MaxTicks);
        var events = sim.Log.Events;
        var ledgerStarted = events.First(e => e.Kind == EventKind.ObjectiveStarted && e.Text.Contains("Take the Harbour Ledger"));
        // Follow the cause links back: the ledger start must trace back to the office door being opened.
        var chain = new List<SimEvent>();
        for (SimEvent? e = ledgerStarted; e != null; e = e.CausedBy is int c ? events[c] : null) chain.Add(e);
        Assert.True(chain.Any(e => e.Kind == EventKind.ObjectiveCompleted && e.Text.Contains("Open the office door")) ||
                    chain.Any(e => e.Kind == EventKind.Arrived), "the ledger start is linked to how Dutch got there");
        Assert.True(events.Any(e => e.Kind == EventKind.DoorOpened && e.Text.Contains("Commodore's office")), "door opening is logged");
        Assert.True(events.Any(e => e.Kind == EventKind.Distracted && e.Text.StartsWith("Sal")), "the distraction is logged");
        Assert.True(events.Any(e => e.Kind == EventKind.MissionComplete), "mission completion is logged");
    }

    [Test]
    public static void SamePlanSameSeedIsIdentical()
    {
        var a = new Simulation(Mission, 77, Auto());
        var b = new Simulation(Mission, 77, Auto());
        for (int i = 0; i < 4000; i++)
        {
            a.Step();
            b.Step();
            if (i % 50 == 0) Assert.Equal(a.Checksum(), b.Checksum(), $"checksum at tick {i}");
        }
    }
}
