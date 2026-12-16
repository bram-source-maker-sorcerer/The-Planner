using Planner.Sim.Core;

namespace Planner.Sim.Planning;

public enum IssueLevel
{
    Problem,
    Warning,
    Note,
}

/// <summary>One piece of plan feedback in plain language, optionally pointing at an objective.</summary>
public sealed record PlanIssue(IssueLevel Level, string Text, string? ObjectiveId = null);

/// <summary>
/// Everything the planning screen shows about a plan: problems and warnings. The logic-check outcome is kept for
/// tests only; by decision D5 the screen never shows a predicted outcome or finish time.
/// </summary>
public sealed record PlanCheck(IReadOnlyList<PlanIssue> Issues, MissionOutcome? LogicOutcome)
{
    public int Problems => Issues.Count(i => i.Level == IssueLevel.Problem);
    public int Warnings => Issues.Count(i => i.Level == IssueLevel.Warning);
    public bool Ready => Problems == 0;

    public string Summary => Problems > 0
        ? $"Not ready: {Problems} problem{(Problems == 1 ? "" : "s")} to fix"
        : Warnings > 0 ? $"Ready, with {Warnings} warning{(Warnings == 1 ? "" : "s")}" : "Ready";
}

/// <summary>
/// Checks a plan before the mission starts so the player can see why an objective cannot be done (vision §8).
/// Behind the scenes it plays the plan once with no surprises and nobody noticing anything, purely to tell
/// whether the plan's own logic holds together; nothing about the night itself is revealed (decision D5).
/// </summary>
public static class PlanValidator
{
    public const int MaxTicks = 40 * 60 * SimClock.TicksPerSecond;

    public static PlanCheck Check(MissionDefinition mission, Plan plan, ulong seed)
    {
        var issues = new List<PlanIssue>();
        var structural = new List<PlanIssue>(); // level decided after the dry run
        var defs = mission.Objectives.ToDictionary(o => o.Id);
        var crew = mission.Crew.ToDictionary(c => c.Name);

        IEnumerable<string> Prereqs(string id) => defs[id].Requires.Concat(plan.WaitsFor(id)).Distinct();
        string T(string id) => $"“{defs[id].Title}”";

        foreach (var id in plan.Order)
        {
            var def = defs[id];
            var who = plan.AssigneeOf(id);
            if (who is null)
            {
                if (def.Primary) structural.Add(new(IssueLevel.Problem, $"Nobody is assigned to the main goal {T(id)}.", id));
                continue;
            }
            if (!crew.TryGetValue(who, out var member))
            {
                structural.Add(new(IssueLevel.Problem, $"{who} is not part of this crew.", id));
                continue;
            }
            if (def.Requirement is { } req && !req.IsMetBy(member.Traits))
            {
                int have = req.ValueOf(member.Traits);
                if (req.Hard)
                    structural.Add(new(IssueLevel.Problem, $"{who} cannot do {T(id)}: it needs {req.Label} and {who} has {have}.", id));
                else
                    issues.Add(new(IssueLevel.Warning,
                        $"{who} is not ideal for {T(id)} ({req.Label}, {who} has {have}): it will take about {Secs(def.WorkTicksFor(member.Traits))} instead of {Secs(def.WorkTicks)}.", id));
            }
            if (def.SameAssigneeAs is { } same && plan.AssigneeOf(same) is { } holder && holder != who)
                structural.Add(new(IssueLevel.Problem, $"{T(id)} must be done by whoever does {T(same)} ({holder}), not {who}.", id));
            foreach (var p in Prereqs(id))
                if (!plan.IsAssigned(p))
                    structural.Add(new(IssueLevel.Problem, $"{T(id)} waits for {T(p)}, but nobody is assigned to {T(p)}.", id));
        }

        foreach (var cycle in FindCycles(plan.Order.Where(plan.IsAssigned).ToList(), id => Prereqs(id).Where(plan.IsAssigned)))
            structural.Add(new(IssueLevel.Problem, cycle.Count == 2
                ? $"{T(cycle[0])} and {T(cycle[1])} wait for each other, so neither can ever start."
                : $"These objectives wait for each other in a circle, so none can start: {string.Join(" → ", cycle.Select(T))}.", cycle[0]));

        // Order trap: a crew member works through objectives in priority order. If an earlier objective waits
        // (directly or indirectly) for one of their own later objectives, they would wait for themselves forever.
        foreach (var name in crew.Keys)
        {
            var mine = plan.Order.Where(id => plan.AssigneeOf(id) == name).ToList();
            for (int i = 0; i < mine.Count; i++)
            for (int j = i + 1; j < mine.Count; j++)
                if (DependsOn(mine[i], mine[j], Prereqs, new HashSet<string>()))
                    structural.Add(new(IssueLevel.Problem,
                        $"{name} would wait at {T(mine[i])} for {T(mine[j])}, which is {name}'s own later task. Move {T(mine[j])} higher in the order.", mine[i]));
        }

        foreach (var id in plan.Order)
            if (plan.NotBefore(id) is int t && plan.IsAssigned(id))
            {
                int after = t - mission.StartSecondOfDay;
                if (after < 0) after += 86400;
                if (after > 3600) issues.Add(new(IssueLevel.Warning, $"{T(id)} is set to start more than an hour after the mission begins.", id));
            }

        foreach (var c in plan.Contingencies)
        {
            if (c.Response == ResponseKind.Reassign && c.ReassignObjective is { } ro && c.ReassignTo is { } rt &&
                defs[ro].Requirement is { Hard: true } hr && crew.TryGetValue(rt, out var m) && !hr.IsMetBy(m.Traits))
                issues.Add(new(IssueLevel.Warning, $"Plan B gives {T(ro)} to {rt}, who cannot do it ({hr.Label} needed)."));
            if (c.Trigger == TriggerKind.CrewCaught && c.Response == ResponseKind.Reassign && c.Crew == c.ReassignTo)
                issues.Add(new(IssueLevel.Warning, $"Plan B gives work to {c.ReassignTo} when {c.ReassignTo} is caught."));
        }

        var left = plan.Order.Where(id => !plan.IsAssigned(id) && !defs[id].Primary).Select(T).ToList();
        if (left.Count > 0) issues.Add(new(IssueLevel.Note, $"Not in the plan: {string.Join(", ", left)}."));
        foreach (var name in crew.Keys)
            if (plan.Order.All(id => plan.AssigneeOf(id) != name))
                issues.Add(new(IssueLevel.Note, $"{name} has nothing to do and will stand by."));

        // The logic check decides whether the plan holds together; the checks above explain why.
        var sim = new Simulation(mission, seed, plan, SimOptions.LogicOnly);
        var outcome = sim.RunToEnd(MaxTicks);
        bool works = outcome == MissionOutcome.Success;
        // Structural findings break the job when the dry run fails; otherwise they only cost an optional objective.
        foreach (var s in structural)
            issues.Add(works ? s with { Level = IssueLevel.Warning, Text = s.Text + " That part of the plan will not happen." } : s);
        if (outcome == MissionOutcome.Aborted)
            issues.Add(new(IssueLevel.Problem, "A plan B card calls the job off even if nothing goes wrong: its deadline is too early."));
        if (outcome == MissionOutcome.Stalled && structural.Count == 0)
            issues.Add(new(IssueLevel.Problem, "The plan gets stuck: " + sim.OutcomeText[(sim.OutcomeText.IndexOf(':') + 2)..]));
        if (outcome == MissionOutcome.InProgress) issues.Add(new(IssueLevel.Problem, "The plan does not finish within 40 minutes."));
        return new PlanCheck(Sort(issues), outcome);
    }

    /// <summary>
    /// "Fill in a basic plan": gives every objective to the best-suited crew member (basic planning level).
    /// Prefers whoever has the skill, whoever already does what it waits for, and whoever is already nearby.
    /// </summary>
    public static Plan AutoAssign(MissionDefinition mission)
    {
        var plan = new Plan(mission.Objectives.Select(o => o.Id));
        var load = mission.Crew.ToDictionary(c => c.Name, _ => 0);
        foreach (var def in mission.Objectives)
        {
            string? pick = null;
            if (def.SameAssigneeAs is { } same) pick = plan.AssigneeOf(same);
            if (pick is null)
            {
                int best = int.MinValue;
                foreach (var c in mission.Crew)
                {
                    if (def.Requirement is { Hard: true } hard && !hard.IsMetBy(c.Traits)) continue;
                    int score = def.Requirement is { } r ? r.ValueOf(c.Traits) * 10 : 0;
                    if (def.Requires.Any(p => plan.AssigneeOf(p) == c.Name)) score += 50;
                    if (mission.Objectives.Any(o => o.Point == def.Point && plan.AssigneeOf(o.Id) == c.Name)) score += 40;
                    score -= load[c.Name] * 15;
                    if (score > best) { best = score; pick = c.Name; }
                }
            }
            if (pick is null) continue;
            plan.Assign(def.Id, pick);
            load[pick]++;
        }
        return plan;
    }

    private static bool DependsOn(string a, string b, Func<string, IEnumerable<string>> prereqs, HashSet<string> seen)
    {
        foreach (var p in prereqs(a))
        {
            if (p == b) return true;
            if (seen.Add(p) && DependsOn(p, b, prereqs, seen)) return true;
        }
        return false;
    }

    /// <summary>Finds dependency circles (each reported once), in plan order.</summary>
    private static List<List<string>> FindCycles(List<string> nodes, Func<string, IEnumerable<string>> edges)
    {
        var cycles = new List<List<string>>();
        var state = nodes.ToDictionary(n => n, _ => 0); // 0 new, 1 on stack, 2 finished
        var stack = new List<string>();
        var reported = new HashSet<string>();

        void Visit(string n)
        {
            state[n] = 1;
            stack.Add(n);
            foreach (var m in edges(n))
            {
                if (!state.ContainsKey(m)) continue;
                if (state[m] == 1)
                {
                    var cycle = stack.Skip(stack.IndexOf(m)).ToList();
                    if (cycle.All(c => !reported.Contains(c)))
                    {
                        cycles.Add(cycle);
                        foreach (var c in cycle) reported.Add(c);
                    }
                }
                else if (state[m] == 0) Visit(m);
            }
            stack.RemoveAt(stack.Count - 1);
            state[n] = 2;
        }

        foreach (var n in nodes) if (state[n] == 0) Visit(n);
        return cycles;
    }

    private static List<PlanIssue> Sort(List<PlanIssue> issues) => issues.OrderBy(i => i.Level).ToList();

    private static string Secs(int ticks) => $"{(ticks + SimClock.TicksPerSecond / 2) / SimClock.TicksPerSecond} s";

}
