using Planner.Sim.Core;
using Planner.Sim.Planning;

namespace Planner.Sim.Agents;

/// <summary>What a crew member following the plan is doing, in a form the stall check and the screen can use.</summary>
public enum CrewStatus
{
    StandingBy,
    Moving,
    WaitingForOthers,
    WaitingForTime,
    Blocked,
    Working,
}

/// <summary>
/// WP-3 crew behaviour: work through my assigned objectives in the plan's priority order. Walk to each, wait
/// there until everything it depends on is done and its start time has come, do the work, move on.
/// WP-4 replaces the choice of what to do next with trait-driven decisions and reactions to the world.
/// </summary>
public sealed class PlanBehaviour : IBehaviour
{
    private const int PollTicks = 5;
    private const int BlockedRetryTicks = 20;

    private enum Phase { Choosing, Walking, AtSite, Working }

    private Phase _phase = Phase.Choosing;
    private string? _current;
    private int? _lastEventId;
    private int _startedEventId;
    private string? _reportedBlockFor;
    private string? _reportedWaitFor;

    public CrewStatus Status { get; private set; } = CrewStatus.StandingBy;
    public string? CurrentObjective => _current;

    public void Think(Simulation sim, Agent agent)
    {
        var tracker = sim.Objectives;
        if (tracker is null)
        {
            Stand(agent, sim, "standing by", long.MaxValue);
            return;
        }

        if (_phase == Phase.Working)
        {
            var done = tracker.Complete(_current!, agent, _startedEventId);
            _lastEventId = done.Id;
            _phase = Phase.Choosing;
            _current = null;
        }

        if (_phase == Phase.Walking)
        {
            var arrived = sim.Log.Add(sim.Clock.Tick, EventKind.Arrived, agent.Id,
                $"{agent.Name} reaches {sim.Map.PlacePhrase(agent.Tile(sim.Map))}", "following the plan", _lastEventId,
                tracker.Def(_current!).Point);
            _lastEventId = arrived.Id;
            _phase = Phase.AtSite;
        }

        if (_phase == Phase.Choosing)
        {
            _current = tracker.Plan.Order.FirstOrDefault(id => tracker.Plan.AssigneeOf(id) == agent.Name && !tracker.IsStarted(id));
            if (_current is null)
            {
                Stand(agent, sim, tracker.Plan.Order.Any(id => tracker.Plan.AssigneeOf(id) == agent.Name) ? "my part is done" : "standing by", long.MaxValue);
                return;
            }
            var def = tracker.Def(_current);
            var site = sim.Map.Point(def.Point);
            if (agent.Tile(sim.Map) == site)
            {
                _phase = Phase.AtSite;
            }
            else
            {
                bool reportBlock = _reportedBlockFor != _current;
                if (sim.TrySendTo(agent, site, $"on my way: {def.Title.ToLowerInvariant()}", "following the plan", _lastEventId, out var ev, logNoRoute: reportBlock))
                {
                    _lastEventId = ev;
                    _phase = Phase.Walking;
                    Status = CrewStatus.Moving;
                    return;
                }
                if (reportBlock) { _reportedBlockFor = _current; _lastEventId = ev; }
                Status = CrewStatus.Blocked;
                agent.Intention = $"can't get through to {sim.Map.PlacePhrase(site)}";
                agent.BeginWait(sim.Clock.Tick + BlockedRetryTicks);
                return;
            }
        }

        if (_phase == Phase.AtSite)
        {
            var id = _current!;
            var def = tracker.Def(id);
            if (def.Requirement is { Hard: true } hard && !hard.IsMetBy(agent.Traits))
            {
                // Beyond this crew member's skill: they stay put rather than pretend (the checker explains why).
                Status = CrewStatus.Blocked;
                agent.Intention = $"this is beyond me ({hard.Label} needed)";
                if (_reportedWaitFor != id)
                {
                    _reportedWaitFor = id;
                    _lastEventId = sim.Log.Add(sim.Clock.Tick, EventKind.Waiting, agent.Id,
                        $"{agent.Name} cannot do it: {def.Title.ToLowerInvariant()} needs {hard.Label}", "skill too low", _lastEventId, def.Point).Id;
                }
                agent.BeginWait(sim.Clock.Tick + BlockedRetryTicks);
                return;
            }
            bool needsItem = def.SameAssigneeAs is { } same && tracker.CompletedBy(same) is int holder && holder != agent.Id;
            if (!needsItem && tracker.CanStart(id))
            {
                var started = tracker.Start(id, agent, _reportedWaitFor == id ? null : _lastEventId);
                _startedEventId = started.Id;
                _lastEventId = started.Id;
                _phase = Phase.Working;
                Status = CrewStatus.Working;
                agent.Intention = def.Title.ToLowerInvariant();
                agent.BeginWait(sim.Clock.Tick + def.WorkTicksFor(agent.Traits));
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
                _lastEventId = sim.Log.Add(sim.Clock.Tick, EventKind.Waiting, agent.Id,
                    $"{agent.Name} waits at {sim.Map.PlacePhrase(agent.Tile(sim.Map))}: {agent.Intention}", "the plan says to wait",
                    _lastEventId, def.Point).Id;
            }
            agent.BeginWait(sim.Clock.Tick + PollTicks);
        }
    }

    private void Stand(Agent agent, Simulation sim, string intention, long until)
    {
        Status = CrewStatus.StandingBy;
        agent.Intention = intention;
        agent.BeginWait(until);
    }

    public void AddToHash(ref StableHash h)
    {
        h.Add((int)_phase);
        h.Add(_current ?? "");
        h.Add((int)Status);
    }
}
