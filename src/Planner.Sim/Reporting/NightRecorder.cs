using Planner.Sim.Agents;

namespace Planner.Sim.Reporting;

/// <summary>What a crew member was doing over a stretch of time, as drawn on the report's timeline.</summary>
public enum TimelineState
{
    Moving,
    Working,
    Waiting,
    Hiding,
    Blocked,
    Done,
    Leaving,
    Caught,
    Gone,
}

public sealed record TimelineSegment(int CrewId, long From, long To, TimelineState State, string? Objective);

/// <summary>
/// Records, tick by tick, what each crew member is doing and how much attention they draw, so the after-action
/// report can draw an accurate timeline. It only observes the simulation; it never changes it.
/// </summary>
public sealed class NightRecorder
{
    private readonly Simulation _sim;
    private readonly List<TimelineSegment> _closed = new();
    private readonly Dictionary<int, (long From, TimelineState State, string? Objective)> _open = new();
    private readonly Dictionary<int, int> _peakAttention = new();

    public NightRecorder(Simulation sim) => _sim = sim;

    public int PeakAttention(Agent a) => _peakAttention.TryGetValue(a.Id, out var v) ? v : 0;

    internal void Record()
    {
        long tick = _sim.Clock.Tick;
        foreach (var a in _sim.Agents)
        {
            if (a.Role != AgentRole.Crew) continue;
            var (state, obj) = StateOf(a);
            if (_open.TryGetValue(a.Id, out var cur))
            {
                if (cur.State == state && cur.Objective == obj) continue;
                _closed.Add(new TimelineSegment(a.Id, cur.From, tick, cur.State, cur.Objective));
            }
            _open[a.Id] = (tick, state, obj);
        }
        if (_sim.Security.Enabled)
            foreach (var a in _sim.Agents)
                if (a.Role == AgentRole.Crew) _peakAttention[a.Id] = Math.Max(PeakAttention(a), _sim.Security.AttentionOn(a));
    }

    /// <summary>All segments up to now, the open ones closed at the current tick.</summary>
    public IReadOnlyList<TimelineSegment> Segments()
    {
        var all = new List<TimelineSegment>(_closed);
        foreach (var (id, cur) in _open.OrderBy(kv => kv.Key))
            all.Add(new TimelineSegment(id, cur.From, _sim.Clock.Tick, cur.State, cur.Objective));
        return all.OrderBy(s => s.CrewId).ThenBy(s => s.From).ToList();
    }

    private static (TimelineState, string?) StateOf(Agent a)
    {
        if (a.Condition == AgentCondition.Detained) return (TimelineState.Caught, null);
        if (a.Condition == AgentCondition.Gone) return (TimelineState.Gone, null);
        if (a.Behaviour is not PlanBehaviour pb) return (TimelineState.Done, null);
        var state = pb.Status switch
        {
            CrewStatus.Moving => TimelineState.Moving,
            CrewStatus.Working => TimelineState.Working,
            CrewStatus.WaitingForOthers or CrewStatus.WaitingForTime => TimelineState.Waiting,
            CrewStatus.LyingLow => TimelineState.Hiding,
            CrewStatus.Blocked => TimelineState.Blocked,
            CrewStatus.Fleeing => TimelineState.Leaving,
            _ => TimelineState.Done,
        };
        return (state, pb.CurrentObjective);
    }
}
