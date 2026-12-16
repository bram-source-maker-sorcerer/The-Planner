using Planner.Sim.Agents;
using Planner.Sim.Core;

namespace Planner.Sim.Planning;

/// <summary>
/// Runtime state of every objective during a mission: which can start, which are underway, which are done.
/// An objective may start only when everything it waits for (mission dependencies plus the player's) is done
/// and its optional start time has passed.
/// </summary>
public sealed class ObjectiveTracker
{
    private readonly Simulation _sim;
    private readonly Dictionary<string, ObjectiveDef> _defs;
    private readonly Dictionary<string, long> _startedTick = new();
    private readonly Dictionary<string, long> _doneTick = new();
    private readonly Dictionary<string, int> _doneEvent = new();
    private readonly Dictionary<string, int> _holder = new();
    private readonly Dictionary<string, long> _droppedTick = new();
    private readonly Dictionary<string, int> _extraWork = new();

    public Plan Plan { get; }
    public IReadOnlyList<ObjectiveDef> Objectives { get; }

    public ObjectiveTracker(Simulation sim, Plan plan)
    {
        _sim = sim;
        Plan = plan;
        Objectives = sim.Mission.Objectives;
        _defs = Objectives.ToDictionary(o => o.Id);
    }

    public ObjectiveDef Def(string id) => _defs[id];

    /// <summary>Mission dependencies first, then the player's, without duplicates, in a fixed order.</summary>
    public IEnumerable<string> AllPrerequisites(string id)
    {
        var seen = new HashSet<string>();
        foreach (var r in _defs[id].Requires) if (seen.Add(r)) yield return r;
        foreach (var r in Plan.WaitsFor(id)) if (seen.Add(r)) yield return r;
    }

    public bool IsDone(string id) => _doneTick.ContainsKey(id);
    public bool IsDropped(string id) => _droppedTick.ContainsKey(id);

    /// <summary>Extra work time added by a complication (e.g. the boat is late).</summary>
    public void AddExtraWork(string id, int ticks) => _extraWork[id] = (_extraWork.TryGetValue(id, out var t) ? t : 0) + ticks;

    public int WorkTicksFor(string id, Agent agent) =>
        _defs[id].WorkTicksFor(agent.Traits) + (_extraWork.TryGetValue(id, out var t) ? t : 0);
    public bool IsStarted(string id) => _startedTick.ContainsKey(id);
    public long? DoneTick(string id) => _doneTick.TryGetValue(id, out var t) ? t : null;
    public long? StartedTick(string id) => _startedTick.TryGetValue(id, out var t) ? t : null;

    /// <summary>Who completed an objective (e.g. who now carries the ledger).</summary>
    public int? CompletedBy(string id) => _holder.TryGetValue(id, out var a) ? a : null;

    public string? FirstMissingPrerequisite(string id) => AllPrerequisites(id).FirstOrDefault(p => !IsDone(p));

    public long NotBeforeTick(string id)
    {
        int? t = Plan.NotBefore(id);
        if (t is null) return 0;
        long seconds = t.Value - _sim.Clock.StartSecondOfDay;
        if (seconds < 0) seconds += 86400;
        return seconds * SimClock.TicksPerSecond;
    }

    public bool CanStart(string id) => !IsStarted(id) && !IsDropped(id) && FirstMissingPrerequisite(id) is null && _sim.Clock.Tick >= NotBeforeTick(id);

    public ObjectiveState StateOf(string id)
    {
        if (IsDone(id)) return ObjectiveState.Done;
        if (IsDropped(id)) return ObjectiveState.Dropped;
        if (IsStarted(id)) return ObjectiveState.Active;
        if (!Plan.IsAssigned(id)) return ObjectiveState.NotInPlan;
        return FirstMissingPrerequisite(id) is null ? ObjectiveState.Ready : ObjectiveState.Waiting;
    }

    /// <summary>The event that made this objective possible: completion of its last prerequisite, if any.</summary>
    public int? EnablingEvent(string id)
    {
        int? best = null;
        long bestTick = -1;
        foreach (var p in AllPrerequisites(id))
            if (_doneEvent.TryGetValue(p, out var e) && _doneTick[p] >= bestTick) { best = e; bestTick = _doneTick[p]; }
        return best;
    }

    internal SimEvent Start(string id, Agent agent, int? causedBy)
    {
        if (!CanStart(id)) throw new InvalidOperationException($"Objective '{id}' cannot start yet.");
        _startedTick[id] = _sim.Clock.Tick;
        var def = _defs[id];
        var started = _sim.Log.Add(_sim.Clock.Tick, EventKind.ObjectiveStarted, agent.Id,
            $"{agent.Name} starts: {def.Title}", "following the plan", causedBy ?? EnablingEvent(id), def.Point);
        if (def.Effect is { Kind: "distract", Target: { } target } effect && _sim.FindAgent(target) is { } who)
        {
            long until = _sim.Clock.Tick + WorkTicksFor(id, agent) + effect.Seconds * SimClock.TicksPerSecond;
            _sim.Security.Distract(who, until);
            _sim.Log.Add(_sim.Clock.Tick, EventKind.Distracted, who.Id,
                $"{who.Name} is busy with {agent.Name} and stops watching until {_sim.Clock.TimeText(until)}", def.Title, started.Id);
        }
        return started;
    }

    /// <summary>An objective that will no longer happen (its crew member was detained or slipped away).</summary>
    internal void Drop(string id, string reason, int? causedBy)
    {
        if (IsDone(id) || IsDropped(id)) return;
        _droppedTick[id] = _sim.Clock.Tick;
        _sim.Log.Add(_sim.Clock.Tick, EventKind.ObjectiveDropped, -1, $"{_defs[id].Title} will not happen: {reason}", reason, causedBy, _defs[id].Point);
    }

    /// <summary>A plan B gave a dropped objective to someone else: it can happen again.</summary>
    internal void Undrop(string id) => _droppedTick.Remove(id);

    /// <summary>The objective is permanently out of reach: dropped, or waiting for something that was dropped.</summary>
    public bool IsLost(string id) => IsLost(id, new HashSet<string>());

    private bool IsLost(string id, HashSet<string> visiting)
    {
        if (IsDropped(id)) return true;
        if (IsDone(id) || !visiting.Add(id)) return false;
        return AllPrerequisites(id).Any(p => IsLost(p, visiting));
    }

    internal SimEvent Complete(string id, Agent agent, int startedEvent)
    {
        _doneTick[id] = _sim.Clock.Tick;
        _holder[id] = agent.Id;
        var def = _defs[id];
        var done = _sim.Log.Add(_sim.Clock.Tick, EventKind.ObjectiveCompleted, agent.Id,
            $"{agent.Name} completes: {def.Title}", "finished the work", startedEvent, def.Point);
        _doneEvent[id] = done.Id;
        if (def.OpensDoor is { } door)
        {
            _sim.Map.UnlockDoor(door);
            _sim.Log.Add(_sim.Clock.Tick, EventKind.DoorOpened, agent.Id,
                $"The door to {_sim.Map.PlacePhrase(NeighbourRoomOf(door))} is open", def.Title, done.Id);
        }
        foreach (var other in Plan.Order)
        {
            if (other == id || IsStarted(other) || !Plan.IsAssigned(other)) continue;
            if (!AllPrerequisites(other).Contains(id) || FirstMissingPrerequisite(other) is not null) continue;
            _sim.Log.Add(_sim.Clock.Tick, EventKind.ObjectiveReady, -1,
                $"{_defs[other].Title} can now go ahead", $"{def.Title} is done", done.Id);
        }
        return done;
    }

    /// <summary>A locked door sits in a wall; name the room behind it for messages.</summary>
    private World.GridPos NeighbourRoomOf(World.GridPos door)
    {
        foreach (var (dx, dy) in new[] { (0, -1), (-1, 0), (1, 0), (0, 1) })
        {
            var p = new World.GridPos(door.X + dx, door.Y + dy);
            if (_sim.Map.InBounds(p) && _sim.Map.RoomAt(p) is { Indoor: true } r && r.Name != "Service corridor") return p;
        }
        return door;
    }

    public bool AllPrimaryDone => Objectives.Where(o => o.Primary).All(o => IsDone(o.Id));

    public void AddToHash(ref StableHash h)
    {
        Plan.AddToHash(ref h);
        foreach (var o in Objectives)
        {
            h.Add(StartedTick(o.Id) ?? -1);
            h.Add(DoneTick(o.Id) ?? -1);
            h.Add(_droppedTick.TryGetValue(o.Id, out var d) ? d : -1);
        }
    }
}
