using Planner.Sim.Core;
using Planner.Sim.Planning;
using Planner.Sim.Security;

namespace Planner.Sim.Agents;

/// <summary>What a crew member is doing, in a form the stall check, security and the screen can use.</summary>
public enum CrewStatus
{
    StandingBy,
    Moving,
    WaitingForOthers,
    WaitingForTime,
    Blocked,
    Working,
    LyingLow,
    Fleeing,
    Detained,
    Gone,
}

/// <summary>
/// A crew member following the plan: work through my objectives in the plan's priority order (walk, wait for
/// others or a time, work). When danger comes close, decide by character what to do: keep going, lie low until
/// it passes, or slip away. Every decision is logged with its reason so the report can explain it.
/// </summary>
public sealed class PlanBehaviour : IBehaviour
{
    private const int PollTicks = 5;
    private const int BlockedRetryTicks = 20;
    public const string ExitPoint = "car_park";

    private enum Phase { Choosing, Walking, AtSite, Working, LyingLow, Fleeing, Out }

    private Phase _phase = Phase.Choosing;
    private string? _current;
    private int _startedEventId;
    private long _workEndsTick;
    private int _remainingWork;
    private bool _wasWorking;
    private bool _resumeWork;
    private int _seenThreatVersion;
    private string? _reportedBlockFor;
    private string? _reportedWaitFor;

    public CrewStatus Status { get; private set; } = CrewStatus.StandingBy;
    public string? CurrentObjective => _current;
    /// <summary>The latest event about this crew member, used to link the next event to its cause.</summary>
    public int? LastEventId { get; private set; }

    /// <summary>True when there is news about danger this crew member has not reacted to yet.</summary>
    public bool WantsToReact(Simulation sim, Agent agent) =>
        sim.Security.Enabled && agent.IsActive && sim.Security.ThreatVersion(agent) != _seenThreatVersion;

    public void Think(Simulation sim, Agent agent)
    {
        if (!agent.IsActive)
        {
            Status = agent.Condition == AgentCondition.Detained ? CrewStatus.Detained : CrewStatus.Gone;
            agent.Intention = Status == CrewStatus.Detained ? "held by the watchman" : "gone";
            _phase = Phase.Out;
            agent.BeginWait(long.MaxValue);
            return;
        }
        var tracker = sim.Objectives;
        if (tracker is null)
        {
            Stand(agent, "standing by");
            return;
        }

        if (WantsToReact(sim, agent))
        {
            _seenThreatVersion = sim.Security.ThreatVersion(agent);
            var threat = sim.Security.ThreatFor(agent);
            if (threat != null && _phase is not (Phase.Fleeing or Phase.LyingLow or Phase.Out))
            {
                if (React(sim, agent, threat)) return;
            }
        }

        switch (_phase)
        {
            case Phase.Out:
                agent.BeginWait(long.MaxValue);
                return;

            case Phase.Fleeing:
                if (agent.Activity == AgentActivity.Walking) return;
                if (agent.WalkBlocked || agent.Tile(sim.Map) != sim.Map.Point(ExitPoint))
                {
                    if (!sim.TrySendTo(agent, sim.Map.Point(ExitPoint), "slipping away", "lost my nerve", LastEventId, out _, logNoRoute: false))
                        agent.BeginWait(sim.Clock.Tick + BlockedRetryTicks);
                    return;
                }
                agent.Condition = AgentCondition.Gone;
                Status = CrewStatus.Gone;
                _phase = Phase.Out;
                agent.Intention = "gone";
                LastEventId = sim.Log.Add(sim.Clock.Tick, EventKind.SlippedAway, agent.Id, $"{agent.Name} slips away from the club",
                    "lost my nerve", LastEventId).Id;
                agent.BeginWait(long.MaxValue);
                return;

            case Phase.LyingLow:
                if (agent.Activity == AgentActivity.Walking) return; // still ducking out of sight
                if (sim.Security.ThreatFor(agent) != null)
                {
                    agent.Intention = "lying low until it passes";
                    agent.BeginWait(sim.Clock.Tick + PollTicks);
                    return;
                }
                LastEventId = sim.Log.Add(sim.Clock.Tick, EventKind.Decision, agent.Id,
                    _wasWorking ? $"{agent.Name} goes back to work" : $"{agent.Name} carries on", "the danger has passed", LastEventId).Id;
                if (_wasWorking)
                {
                    _wasWorking = false;
                    var workSite = sim.Map.Point(tracker.Def(_current!).Point);
                    if (agent.Tile(sim.Map) == workSite)
                    {
                        ResumeWork(sim, agent, tracker);
                        return;
                    }
                    _resumeWork = true;
                    if (sim.TrySendTo(agent, workSite, $"back to: {tracker.Def(_current!).Title.ToLowerInvariant()}", "the danger has passed", LastEventId, out var back, logNoRoute: false))
                    {
                        LastEventId = back;
                        _phase = Phase.Walking;
                        Status = CrewStatus.Moving;
                        return;
                    }
                    ResumeWork(sim, agent, tracker); // cannot get back (should not happen): finish where we are
                    return;
                }
                _phase = Phase.Choosing;
                break;

            case Phase.Working:
                if (sim.Clock.Tick < _workEndsTick)
                {
                    if (agent.Activity != AgentActivity.Waiting) agent.BeginWait(_workEndsTick);
                    return;
                }
                var done = tracker.Complete(_current!, agent, _startedEventId);
                LastEventId = done.Id;
                _phase = Phase.Choosing;
                _current = null;
                break;

            case Phase.Walking:
                if (agent.Activity == AgentActivity.Walking) return;
                var site = sim.Map.Point(tracker.Def(_current!).Point);
                if (agent.WalkBlocked || agent.Tile(sim.Map) != site)
                {
                    if (_resumeWork)
                    {
                        // On the way back to unfinished work and the way was closed: find another way back.
                        if (sim.TrySendTo(agent, site, $"back to: {tracker.Def(_current!).Title.ToLowerInvariant()}", "the way was closed", LastEventId, out var again, logNoRoute: false))
                        {
                            LastEventId = again;
                            return;
                        }
                        Status = CrewStatus.Blocked;
                        agent.Intention = $"can't get back to {sim.Map.PlacePhrase(site)}";
                        agent.BeginWait(sim.Clock.Tick + BlockedRetryTicks);
                        return;
                    }
                    _phase = Phase.Choosing; // the way was closed or we stopped early: plan a new route
                    break;
                }
                LastEventId = sim.Log.Add(sim.Clock.Tick, EventKind.Arrived, agent.Id,
                    $"{agent.Name} reaches {sim.Map.PlacePhrase(agent.Tile(sim.Map))}", "following the plan", LastEventId,
                    tracker.Def(_current!).Point).Id;
                if (_resumeWork)
                {
                    ResumeWork(sim, agent, tracker);
                    return;
                }
                _phase = Phase.AtSite;
                break;
        }

        if (_phase == Phase.Choosing)
        {
            _current = tracker.Plan.Order.FirstOrDefault(id => tracker.Plan.AssigneeOf(id) == agent.Name && !tracker.IsStarted(id) && !tracker.IsDropped(id));
            if (_current is null)
            {
                Stand(agent, tracker.Plan.Order.Any(id => tracker.Plan.AssigneeOf(id) == agent.Name) ? "my part is done" : "standing by");
                return;
            }
            var def = tracker.Def(_current);
            var site = sim.Map.Point(def.Point);
            // Adapting within the rules (vision §10): if the next objective cannot start yet and its place is more
            // conspicuous than where I am, wait here and only go in once it can start.
            if (agent.Tile(sim.Map) != site && !tracker.CanStart(_current) && sim.Security.Enabled &&
                SecuritySystem.PlaceScore(sim.Map, agent.Tile(sim.Map)) < SecuritySystem.PlaceScore(sim.Map, site))
            {
                var missing = tracker.FirstMissingPrerequisite(_current);
                Status = missing != null ? CrewStatus.WaitingForOthers : CrewStatus.WaitingForTime;
                agent.Intention = missing != null
                    ? $"waiting out of sight for: {tracker.Def(missing).Title.ToLowerInvariant()}"
                    : $"waiting out of sight until {sim.Clock.TimeText(tracker.NotBeforeTick(_current))}";
                if (_reportedWaitFor != _current)
                {
                    _reportedWaitFor = _current;
                    LastEventId = sim.Log.Add(sim.Clock.Tick, EventKind.Waiting, agent.Id,
                        $"{agent.Name} waits in {sim.Map.PlacePhrase(agent.Tile(sim.Map))} before going in: {agent.Intention}",
                        "safer than waiting on the spot", LastEventId, def.Point).Id;
                }
                agent.BeginWait(sim.Clock.Tick + PollTicks);
                return;
            }
            if (agent.Tile(sim.Map) == site)
            {
                _phase = Phase.AtSite;
            }
            else
            {
                bool reportBlock = _reportedBlockFor != _current;
                if (sim.TrySendTo(agent, site, $"on my way: {def.Title.ToLowerInvariant()}", "following the plan", LastEventId, out var ev, logNoRoute: reportBlock))
                {
                    LastEventId = ev;
                    _phase = Phase.Walking;
                    Status = CrewStatus.Moving;
                    return;
                }
                if (reportBlock) { _reportedBlockFor = _current; LastEventId = ev; }
                Status = CrewStatus.Blocked;
                agent.Intention = $"can't get through to {sim.Map.PlacePhrase(site)}";
                agent.BeginWait(sim.Clock.Tick + BlockedRetryTicks);
                return;
            }
        }

        if (_phase == Phase.AtSite) AtSite(sim, agent, tracker);
    }

    private void ResumeWork(Simulation sim, Agent agent, ObjectiveTracker tracker)
    {
        _resumeWork = false;
        _phase = Phase.Working;
        Status = CrewStatus.Working;
        _workEndsTick = sim.Clock.Tick + _remainingWork;
        agent.Intention = tracker.Def(_current!).Title.ToLowerInvariant();
        agent.BeginWait(_workEndsTick);
    }

    private void AtSite(Simulation sim, Agent agent, ObjectiveTracker tracker)
    {
        var id = _current!;
        var def = tracker.Def(id);
        if (def.Requirement is { Hard: true } hard && !hard.IsMetBy(agent.Traits))
        {
            Status = CrewStatus.Blocked;
            agent.Intention = $"this is beyond me ({hard.Label} needed)";
            if (_reportedWaitFor != id)
            {
                _reportedWaitFor = id;
                LastEventId = sim.Log.Add(sim.Clock.Tick, EventKind.Waiting, agent.Id,
                    $"{agent.Name} cannot do it: {def.Title.ToLowerInvariant()} needs {hard.Label}", "skill too low", LastEventId, def.Point).Id;
            }
            agent.BeginWait(sim.Clock.Tick + BlockedRetryTicks);
            return;
        }
        bool needsItem = def.SameAssigneeAs is { } same && tracker.CompletedBy(same) is int holder && holder != agent.Id;
        if (!needsItem && tracker.CanStart(id))
        {
            var started = tracker.Start(id, agent, _reportedWaitFor == id ? null : LastEventId);
            _startedEventId = started.Id;
            LastEventId = started.Id;
            _phase = Phase.Working;
            Status = CrewStatus.Working;
            agent.Intention = def.Title.ToLowerInvariant();
            _workEndsTick = sim.Clock.Tick + tracker.WorkTicksFor(id, agent);
            agent.BeginWait(_workEndsTick);
            return;
        }
        var missing = tracker.FirstMissingPrerequisite(id);
        if (needsItem)
        {
            Status = CrewStatus.WaitingForOthers;
            agent.Intention = $"waiting for {sim.Agents[tracker.CompletedBy(def.SameAssigneeAs!)!.Value].Name} to bring it";
        }
        else if (missing != null)
        {
            Status = CrewStatus.WaitingForOthers;
            agent.Intention = $"waiting for: {tracker.Def(missing).Title.ToLowerInvariant()}";
        }
        else
        {
            Status = CrewStatus.WaitingForTime;
            agent.Intention = $"waiting until {sim.Clock.TimeText(tracker.NotBeforeTick(id))}";
        }
        if (_reportedWaitFor != id)
        {
            _reportedWaitFor = id;
            LastEventId = sim.Log.Add(sim.Clock.Tick, EventKind.Waiting, agent.Id,
                $"{agent.Name} waits at {sim.Map.PlacePhrase(agent.Tile(sim.Map))}: {agent.Intention}", "the plan says to wait",
                LastEventId, def.Point).Id;
        }
        agent.BeginWait(sim.Clock.Tick + PollTicks);
    }

    /// <summary>
    /// Danger is near. Characters decide differently under the same conditions (vision §9): daring keeps going,
    /// composure lies low, low nerve slips away. A warning from the lookout makes lying low much more likely.
    /// Returns true when the reaction replaces this tick's normal thinking.
    /// </summary>
    private bool React(Simulation sim, Agent agent, Threat threat)
    {
        var sec = sim.Security;
        if (sec.Suspicion(agent) == 0) return false; // blending in: nothing to react to
        var t = agent.Traits;
        var rng = sim.RandomFor(agent);
        int heat = sec.AttentionOn(agent) / 10;
        int alarmed = sec.Alert == AlertLevel.Alarmed ? 30 : 0;
        int keepGoing = t.Daring * 10 - heat - alarmed + rng.Range(0, 10);
        int lieLow = t.Composure * 10 + heat / 3 + (threat.FromLookout ? 35 : 0) + rng.Range(0, 10);
        int slipAway = (10 - t.Composure) * 8 + heat / 2 - t.Loyalty * 4 + alarmed * 2 + rng.Range(0, 10);
        string source = threat.FromLookout ? " (warned over the radio)" : "";

        if (keepGoing >= lieLow && keepGoing >= slipAway)
        {
            LastEventId = sim.Log.Add(sim.Clock.Tick, EventKind.Decision, agent.Id,
                $"{agent.Name} keeps going despite {threat.Text}", $"daring {t.Daring} beats caution", threat.EventId).Id;
            return false;
        }
        if (lieLow >= slipAway)
        {
            _wasWorking = _phase == Phase.Working;
            if (_wasWorking) _remainingWork = (int)Math.Max(1, _workEndsTick - sim.Clock.Tick);
            if (_resumeWork) { _wasWorking = true; _resumeWork = false; } // interrupted again on the way back
            agent.Interrupt();
            _phase = Phase.LyingLow;
            Status = CrewStatus.LyingLow;
            var hide = sec.FindHidingSpot(agent);
            string where = hide is { } h ? $" in {sim.Map.PlacePhrase(h)}" : "";
            LastEventId = sim.Log.Add(sim.Clock.Tick, EventKind.Decision, agent.Id,
                $"{agent.Name} ducks out of sight{where}{source}", $"composure {t.Composure}", threat.EventId).Id;
            if (hide is { } spot && sim.TrySendTo(agent, spot, "ducking out of sight", "hiding from the watchman", LastEventId, out _, logNoRoute: false))
                return true;
            agent.Intention = "lying low until it passes";
            agent.BeginWait(sim.Clock.Tick + PollTicks);
            return true;
        }
        var decided = sim.Log.Add(sim.Clock.Tick, EventKind.Decision, agent.Id,
            $"{agent.Name} loses nerve and heads for the exit", $"composure {t.Composure}, attention {heat}%", threat.EventId);
        LastEventId = decided.Id;
        sim.DropObjectivesOf(agent, $"{agent.Name} left the job", decided.Id);
        _phase = Phase.Fleeing;
        Status = CrewStatus.Fleeing;
        agent.Interrupt();
        if (!sim.TrySendTo(agent, sim.Map.Point(ExitPoint), "slipping away", "lost my nerve", decided.Id, out _, logNoRoute: false))
            agent.BeginWait(sim.Clock.Tick + BlockedRetryTicks);
        return true;
    }

    private void Stand(Agent agent, string intention)
    {
        Status = CrewStatus.StandingBy;
        agent.Intention = intention;
        agent.BeginWait(long.MaxValue);
    }

    public void AddToHash(ref StableHash h)
    {
        h.Add((int)_phase);
        h.Add(_current ?? "");
        h.Add((int)Status);
        h.Add(_workEndsTick);
        h.Add(_remainingWork);
        h.Add(_seenThreatVersion);
        h.Add(_resumeWork);
    }
}
