using Planner.Sim.Agents;
using Planner.Sim.Core;
using Planner.Sim.Planning;

namespace Planner.Sim.Reporting;

/// <summary>One line of the report. <see cref="EventIds"/> are the logged events it was written from.</summary>
public sealed record ReportLine(string Text, IReadOnlyList<int> EventIds, long Tick = -1);

public sealed record TimelineMarker(long Tick, int? CrewId, EventKind Kind, string Label, int EventId);

public sealed record CrewScore(
    string Name,
    int TasksDone,
    int TasksAssigned,
    int WorkSeconds,
    int WaitSeconds,
    int HideSeconds,
    int PeakAttentionPercent,
    int TimesSpotted,
    int WarningsHeard,
    int OrdersFollowed,
    int OrdersIgnored,
    string Ending);

/// <summary>
/// The after-action report (vision §16, decision D11): built only from what was simulated (the event log, the
/// objective tracker and the night recorder), never from canned text. Every line carries the ids of the events it
/// was written from, so the report can be checked against the night (vision risk 6).
/// </summary>
public sealed record AfterActionReport(
    string Title,
    string Headline,
    MissionOutcome Outcome,
    long EndTick,
    IReadOnlyList<ReportLine> Objectives,
    IReadOnlyList<ReportLine> Story,
    IReadOnlyList<ReportLine> Changes,
    IReadOnlyList<CrewScore> Crew,
    IReadOnlyList<ReportLine> Money,
    IReadOnlyList<ReportLine> Consequences,
    IReadOnlyList<ReportLine> Lessons,
    IReadOnlyList<TimelineSegment> Timeline,
    IReadOnlyList<TimelineMarker> Markers)
{
    public const int LedgerValue = 30_000;
    public const int Expenses = 2_000;
    public const int CostPerCaught = 5_000;

    public static AfterActionReport Build(Simulation sim)
    {
        var ev = sim.Log.Events;
        var clock = sim.Clock;
        var t = sim.Objectives ?? throw new InvalidOperationException("A report needs a mission with a plan.");
        var crew = sim.Agents.Where(a => a.Role == AgentRole.Crew).ToList();
        string Time(long tick) => clock.TimeText(tick);
        string Name(int id) => id >= 0 ? sim.Agents[id].Name : "";

        // ---------- Objectives: planned vs what happened ----------
        var objectives = new List<ReportLine>();
        foreach (var id in t.Plan.Order)
        {
            var def = t.Def(id);
            string who = t.Plan.AssigneeOf(id) ?? "nobody";
            string main = def.Primary ? " (main goal)" : "";
            var done = ev.LastOrDefault(e => e.Kind == EventKind.ObjectiveCompleted && e.Text.EndsWith(def.Title));
            var dropped = ev.LastOrDefault(e => e.Kind == EventKind.ObjectiveDropped && e.Text.StartsWith(def.Title));
            if (done != null) objectives.Add(new($"Done: {def.Title}{main}, by {Name(done.ActorId)} at {Time(done.Tick)}", [done.Id], done.Tick));
            else if (dropped != null) objectives.Add(new($"Did not happen: {def.Title}{main}, because {dropped.Cause}", [dropped.Id], dropped.Tick));
            else if (!t.Plan.IsAssigned(id)) objectives.Add(new($"Not in the plan: {def.Title}{main}", []));
            else
            {
                var started = ev.LastOrDefault(e => e.Kind == EventKind.ObjectiveStarted && e.Text.EndsWith(def.Title));
                objectives.Add(started != null
                    ? new($"Unfinished: {def.Title}{main} ({who} started at {Time(started.Tick)})", [started.Id], started.Tick)
                    : new($"Not reached: {def.Title}{main} ({who})", []));
            }
        }

        // ---------- Story of the night ----------
        var story = new List<ReportLine>();
        var start = ev.First(e => e.Kind == EventKind.MissionStarted);
        story.Add(new($"{Time(start.Tick)}  {start.Text}.", [start.Id], start.Tick));
        var ducks = new Dictionary<int, List<int>>();
        int radio = 0;
        var radioIds = new List<int>();
        foreach (var e in ev)
        {
            switch (e.Kind)
            {
                case EventKind.ObjectiveCompleted when t.Objectives.Any(o => o.Primary && e.Text.EndsWith(o.Title)) || e.Text.Contains("office door") || e.Text.Contains("service door"):
                case EventKind.Complication:
                case EventKind.Spotted:
                case EventKind.AlertChanged:
                case EventKind.Detained:
                case EventKind.SlippedAway:
                case EventKind.GotAway:
                case EventKind.PlanB:
                case EventKind.OrderRefused:
                case EventKind.Distracted:
                case EventKind.MissionComplete:
                case EventKind.PlanStalled:
                    story.Add(new($"{Time(e.Tick)}  {Sentence(e)}", [e.Id], e.Tick));
                    break;
                case EventKind.OrderSent:
                    story.Add(new($"{Time(e.Tick)}  {Sentence(e)}", [e.Id], e.Tick));
                    break;
                case EventKind.Decision when e.Text.Contains("ducks out of sight"):
                    if (!ducks.TryGetValue(e.ActorId, out var list)) ducks[e.ActorId] = list = new List<int>();
                    list.Add(e.Id);
                    if (list.Count == 1) story.Add(new($"{Time(e.Tick)}  {Sentence(e)}", [e.Id], e.Tick));
                    break;
                case EventKind.Decision when e.Text.Contains("loses nerve"):
                    story.Add(new($"{Time(e.Tick)}  {Sentence(e)}", [e.Id], e.Tick));
                    break;
                case EventKind.Warning when e.Text.Contains(" radios "):
                    radio++;
                    radioIds.Add(e.Id);
                    break;
            }
        }
        foreach (var (id, list) in ducks.Where(kv => kv.Value.Count > 1))
            story.Add(new($"In all, {Name(id)} ducked out of sight {list.Count} times.", list));
        if (radio > 0)
            story.Add(new($"In all, {Name(ev[radioIds[0]].ActorId)} radioed {radio} warning{(radio == 1 ? "" : "s")} about the watchman.", radioIds));

        // ---------- Changes from the original plan ----------
        var changes = new List<ReportLine>();
        foreach (var e in ev)
        {
            if (e.Kind is EventKind.OrderSent or EventKind.PlanB or EventKind.OrderRefused)
                changes.Add(new($"{Time(e.Tick)}  {Sentence(e)}", [e.Id], e.Tick));
            else if (e.Kind == EventKind.ObjectiveDropped)
                changes.Add(new($"{Time(e.Tick)}  {Sentence(e)}", [e.Id], e.Tick));
        }
        if (changes.Count == 0) changes.Add(new("The night went exactly to plan: no orders, no plan B, nothing dropped.", [start.Id]));

        // ---------- Crew scorecards ----------
        var segments = sim.Recorder.Segments();
        int Secs(Agent a, TimelineState s) => (int)(segments.Where(x => x.CrewId == a.Id && x.State == s).Sum(x => x.To - x.From) / SimClock.TicksPerSecond);
        var scores = crew.Select(a => new CrewScore(
            a.Name,
            ev.Count(e => e.Kind == EventKind.ObjectiveCompleted && e.ActorId == a.Id),
            t.Plan.Order.Count(id => t.Plan.AssigneeOf(id) == a.Name),
            Secs(a, TimelineState.Working),
            Secs(a, TimelineState.Waiting) + Secs(a, TimelineState.Blocked),
            Secs(a, TimelineState.Hiding),
            sim.Recorder.PeakAttention(a) / 10,
            ev.Count(e => e.Kind == EventKind.Spotted && e.ActorId == a.Id),
            ev.Count(e => e.Kind == EventKind.Warning && (e.ActorId == a.Id && e.Text.StartsWith(a.Name + " sees") || e.Text.Contains($" radios {a.Name}:"))),
            ev.Count(e => e.Kind == EventKind.OrderReceived && e.ActorId == a.Id),
            ev.Count(e => e.Kind == EventKind.OrderRefused && e.ActorId == a.Id),
            a.Condition switch
            {
                AgentCondition.Detained => "caught",
                AgentCondition.Gone => ev.Any(e => e.Kind == EventKind.GotAway && e.ActorId == a.Id) ? "got away" : "slipped away",
                _ => sim.Outcome is MissionOutcome.Success or MissionOutcome.PartialSuccess ? "got away" : "still on the job",
            })).ToList();

        // ---------- Money (fictional) ----------
        var money = new List<ReportLine>();
        int total = -Expenses;
        var delivered = ev.FirstOrDefault(e => e.Kind == EventKind.ObjectiveCompleted && t.Objectives.Any(o => o.Primary && o.SameAssigneeAs != null && e.Text.EndsWith(o.Title)));
        if (delivered != null)
        {
            money.Add(new($"Harbour Ledger delivered: +${LedgerValue:N0}", [delivered.Id], delivered.Tick));
            total += LedgerValue;
        }
        else money.Add(new("Harbour Ledger not delivered: $0", [ev[^1].Id]));
        money.Add(new($"Expenses (party tickets, boat fuel): -${Expenses:N0}", [start.Id]));
        foreach (var e in ev.Where(e => e.Kind == EventKind.Detained))
        {
            money.Add(new($"Lawyer for {Name(e.ActorId)}: -${CostPerCaught:N0}", [e.Id], e.Tick));
            total -= CostPerCaught;
        }
        money.Add(new($"Result: {(total >= 0 ? "+" : "-")}${Math.Abs(total):N0}", money.SelectMany(m => m.EventIds).Distinct().ToList()));

        // ---------- Consequences (they take effect when the organization arrives in M3) ----------
        var consequences = new List<ReportLine>();
        foreach (var e in ev.Where(e => e.Kind == EventKind.Detained))
            consequences.Add(new($"{Name(e.ActorId)} was caught and will be unavailable for a while.", [e.Id], e.Tick));
        foreach (var e in ev.Where(e => e.Kind == EventKind.SlippedAway))
            consequences.Add(new($"{Name(e.ActorId)} left the job: their loyalty to the crew may suffer.", [e.Id], e.Tick));
        int rep = sim.Outcome switch { MissionOutcome.Success => 2, MissionOutcome.PartialSuccess => 1, MissionOutcome.Aborted => 0, _ => -1 };
        var endEvent = ev.LastOrDefault(e => e.Kind is EventKind.MissionComplete or EventKind.PlanStalled) ?? ev[^1];
        consequences.Add(new($"Reputation: {(rep > 0 ? "+" : "")}{rep} (counts once the organization arrives).", [endEvent.Id]));
        if (ev.Any(e => e.Kind == EventKind.AlertChanged && e.Text.Contains("alarmed")))
            consequences.Add(new("The club was alarmed: its security will be tighter next time.", [ev.First(e => e.Kind == EventKind.AlertChanged && e.Text.Contains("alarmed")).Id]));

        // ---------- Lessons (vision §16), from what actually happened ----------
        var lessons = BuildLessons(sim, ev, t);

        // ---------- Timeline markers ----------
        var markers = ev.Where(e => e.Kind is EventKind.ObjectiveCompleted or EventKind.Spotted or EventKind.Detained or EventKind.Complication
                                        or EventKind.PlanB or EventKind.OrderSent or EventKind.SlippedAway or EventKind.GotAway or EventKind.AlertChanged
                                        or EventKind.MissionComplete or EventKind.PlanStalled)
            .Select(e => new TimelineMarker(e.Tick, e.ActorId >= 0 && sim.Agents[e.ActorId].Role == AgentRole.Crew ? e.ActorId : null, e.Kind, e.Text, e.Id))
            .ToList();

        return new AfterActionReport(sim.Mission.Name, sim.OutcomeText.Length > 0 ? sim.OutcomeText : $"The night is still going at {Time(clock.Tick)}.",
            sim.Outcome, clock.Tick, objectives, story, changes, scores, money, consequences, lessons, segments, markers);
    }

    private static string Sentence(SimEvent e)
    {
        string text = e.Text.TrimEnd('.');
        bool addCause = e.Kind is EventKind.Spotted or EventKind.Detained or EventKind.OrderRefused && !text.Contains(e.Cause);
        return addCause ? $"{text} ({e.Cause})." : text + ".";
    }

    private static List<ReportLine> BuildLessons(Simulation sim, IReadOnlyList<SimEvent> ev, ObjectiveTracker t)
    {
        var lessons = new List<ReportLine>();
        bool lookout = t.Objectives.Any(o => o.Effect?.Kind == "lookout" && t.Plan.IsAssigned(o.Id));
        var spots = ev.Where(e => e.Kind == EventKind.Spotted).ToList();
        var guests = sim.Agents.Where(a => a.Role == AgentRole.Guest).Select(a => a.Name).ToHashSet();
        var staff = sim.Agents.Where(a => a.Role == AgentRole.Staff).Select(a => a.Name).ToHashSet();

        var bySal = spots.FirstOrDefault(e => staff.Any(s => e.Text.StartsWith(s + " ")));
        if (bySal != null)
            lessons.Add(new($"{bySal.Text.Split(' ')[0]} saw {sim.Agents[bySal.ActorId].Name} from the bar. Make that work wait for the bartender to be distracted, or start it later.", [bySal.Id]));
        var byGuest = spots.FirstOrDefault(e => guests.Any(g => e.Text.StartsWith(g + " ")));
        if (byGuest != null && lessons.Count < 3)
            lessons.Add(new($"A guest spotted {sim.Agents[byGuest.ActorId].Name} in {byGuest.Place}: guests pass through on their way to the terrace. A start time, or a quick “Wait” order when one comes by, can help.", [byGuest.Id]));
        var byGuard = spots.FirstOrDefault(e => e.Text.Contains("watchman spots"));
        if (byGuard != null && lessons.Count < 3)
            lessons.Add(lookout
                ? new($"The watchman still spotted {sim.Agents[byGuard.ActorId].Name}. His rounds pass the corridor regularly: timing the lock work between rounds helps.", [byGuard.Id])
                : new($"Nobody was on the terrace to warn {sim.Agents[byGuard.ActorId].Name} that the watchman was coming. A lookout gives early warnings and a fast radio for your orders.", [byGuard.Id]));
        foreach (var sent in ev.Where(e => e.Kind == EventKind.OrderSent && e.Text.Contains("word of mouth")))
        {
            var caught = ev.FirstOrDefault(d => d.Kind == EventKind.Detained && d.Tick > sent.Tick && d.Tick <= sent.Tick + OrderSystem.SlowDelayTicks);
            if (caught != null && lessons.Count < 3)
            {
                lessons.Add(new($"Your order went by word of mouth and arrived too late for {sim.Agents[caught.ActorId].Name}. With a radio post, orders take seconds.", [sent.Id, caught.Id]));
                break;
            }
        }
        if (lessons.Count == 0)
        {
            var end = ev.LastOrDefault(e => e.Kind is EventKind.MissionComplete or EventKind.PlanStalled) ?? ev[^1];
            lessons.Add(sim.Outcome == MissionOutcome.Success
                ? new("A clean night. Next time, try a faster plan, or one that needs fewer people.", [end.Id])
                : new("Look at the timeline to see where the plan lost time or drew attention.", [end.Id]));
        }
        return lessons;
    }
}
