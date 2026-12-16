using Planner.Sim.Agents;
using Planner.Sim.Core;
using Planner.Sim.World;

namespace Planner.Sim;

/// <summary>A possible unexpected event, defined in the mission data. Every run draws a few of them.</summary>
public sealed record ComplicationDef(string Id, string Kind, string Text, string? Room, string? Point, int Seconds, GridPos? Door,
    IReadOnlyList<string>? Stops, string? Objective);

/// <summary>
/// Unexpected fictional events (vision §10, §17). Which ones happen, and when, is drawn from the mission seed at
/// the start, so the same seed always brings the same surprises. Each one is announced in the event log the
/// moment it happens, with a plain explanation, so the player can see why things changed.
/// </summary>
public sealed class Complications
{
    private readonly Simulation _sim;
    private readonly List<(long Tick, ComplicationDef Def)> _schedule = new();
    private int _next;

    public IReadOnlyList<(long Tick, ComplicationDef Def)> Schedule => _schedule;

    public Complications(Simulation sim, bool enabled)
    {
        _sim = sim;
        var pool = sim.Mission.Complications.ToList();
        if (!enabled || pool.Count == 0) return;
        var rng = sim.Random.Fork("complications");
        int count = rng.Range(sim.Mission.ComplicationsMin, sim.Mission.ComplicationsMax + 1);
        for (int i = 0; i < count && pool.Count > 0; i++)
        {
            var pick = pool[rng.Range(0, pool.Count)];
            pool.Remove(pick);
            long at = (long)rng.Range(sim.Mission.ComplicationWindowFrom, sim.Mission.ComplicationWindowTo + 1) * SimClock.TicksPerSecond;
            _schedule.Add((at, pick));
        }
        _schedule.Sort((a, b) => a.Tick != b.Tick ? a.Tick.CompareTo(b.Tick) : string.CompareOrdinal(a.Def.Id, b.Def.Id));
    }

    public void Update()
    {
        while (_next < _schedule.Count && _schedule[_next].Tick <= _sim.Clock.Tick)
        {
            if (!Apply(_schedule[_next].Def)) return; // not possible this tick (e.g. someone in the doorway): try again next tick
            _next++;
        }
    }

    private bool Apply(ComplicationDef c)
    {
        long now = _sim.Clock.Tick;
        if (c.Kind == "lockDoor" && _sim.Agents.Any(a => a.Tile(_sim.Map) == c.Door!.Value || a.Path.Skip(a.PathIndex).Take(1).Contains(c.Door!.Value)))
            return false;
        long until = now + (long)c.Seconds * SimClock.TicksPerSecond;
        var e = _sim.Log.Add(now, EventKind.Complication, -1, c.Text, "unexpected event", null, c.Room ?? c.Point);
        switch (c.Kind)
        {
            case "wanderingGuest":
            {
                var guests = _sim.Agents.Where(a => a.Role == AgentRole.Guest && a.Behaviour is WanderBehaviour).ToList();
                if (guests.Count == 0) break;
                var g = guests[_sim.Random.Fork("complication:" + c.Id).Range(0, guests.Count)];
                ((WanderBehaviour)g.Behaviour).Visit(c.Room!, until, g);
                break;
            }
            case "lockDoor":
                _sim.Map.LockDoor(c.Door!.Value, 1);
                break;
            case "patrolChange":
                foreach (var g in _sim.Agents.Where(a => a.Behaviour is GuardBehaviour))
                    ((GuardBehaviour)g.Behaviour).Patrol.AddStops(c.Stops!.Select(s => new RouteStop(s, 4 * SimClock.TicksPerSecond, "checking more carefully")));
                break;
            case "fireworks":
                _sim.Security.LowerAwareness(50, until);
                foreach (var g in _sim.Agents.Where(a => a.Role == AgentRole.Guest && a.Behaviour is WanderBehaviour))
                    ((WanderBehaviour)g.Behaviour).Visit(c.Room!, until, g);
                foreach (var g in _sim.Agents.Where(a => a.Behaviour is GuardBehaviour))
                    ((GuardBehaviour)g.Behaviour).WatchFrom(_sim, g, _sim.Map.Point(c.Point!), c.Seconds / 2, "watching the fireworks", e.Id);
                break;
            case "delayObjective":
                _sim.Objectives?.AddExtraWork(c.Objective!, c.Seconds * SimClock.TicksPerSecond);
                break;
            default:
                throw new FormatException($"Unknown complication kind '{c.Kind}'.");
        }
        return true;
    }

    public void AddToHash(ref StableHash h)
    {
        h.Add(_next);
        foreach (var (t, d) in _schedule) { h.Add(t); h.Add(d.Id); }
    }
}
