using Planner.Sim.Core;
using Planner.Sim.World;

namespace Planner.Sim.Agents;

/// <summary>
/// Decides what an agent does next whenever it has nothing to do. Movement itself is handled by the simulation.
/// In WP-4 crew members get a utility-based behaviour driven by plan objectives; WP-2 uses simple scripted ones.
/// </summary>
public interface IBehaviour
{
    void Think(Simulation sim, Agent agent);
    void AddToHash(ref StableHash h);
}

/// <summary>Does nothing; stays at its post (e.g. the bartender).</summary>
public sealed class IdleBehaviour(string intention) : IBehaviour
{
    public void Think(Simulation sim, Agent agent)
    {
        agent.Intention = intention;
        agent.BeginWait(long.MaxValue);
    }

    public void AddToHash(ref StableHash h) => h.Add(1);
}

public sealed record RouteStop(string Point, int WaitTicks, string Intention);

/// <summary>
/// Walks a fixed list of stops, waiting at each. Used for patrols (looping) and for the WP-2 crew
/// "rehearsal walk" that shows movement before the planning system exists.
/// </summary>
public sealed class RouteBehaviour(IReadOnlyList<RouteStop> stops, bool loop, string cause) : IBehaviour
{
    private readonly List<RouteStop> _stops = stops.ToList();
    private int _next;

    /// <summary>Continue the route after an interruption: walk to the stop we were heading for.</summary>
    public void Resume() => _walkingToStop = false;

    /// <summary>Extra stops added to a patrol (a complication).</summary>
    public void AddStops(IEnumerable<RouteStop> extra) => _stops.AddRange(extra);
    private bool _walkingToStop;
    private int? _lastEventId;

    public void Think(Simulation sim, Agent agent)
    {
        if (_walkingToStop && agent.WalkBlocked)
        {
            _walkingToStop = false; // the way was closed: plan a new route to the same stop below
        }
        if (_walkingToStop)
        {
            // Just arrived at the stop we were walking to: wait there.
            _walkingToStop = false;
            var stop = _stops[_next];
            var arrived = sim.Log.Add(sim.Clock.Tick, EventKind.Arrived, agent.Id,
                $"{agent.Name} reaches {sim.Map.PlacePhrase(sim.Map.Point(stop.Point))}", cause, _lastEventId, stop.Point);
            _lastEventId = arrived.Id;
            agent.Intention = stop.Intention;
            agent.BeginWait(sim.Clock.Tick + Math.Max(1, stop.WaitTicks));
            _next++;
            if (_next >= _stops.Count)
            {
                if (loop) _next = 0;
            }
            return;
        }

        if (_next >= _stops.Count)
        {
            agent.Intention = _stops.Count > 0 ? _stops[^1].Intention : "";
            agent.BeginWait(long.MaxValue);
            return;
        }

        var target = _stops[_next];
        var dest = sim.Map.Point(target.Point);
        if (sim.TrySendTo(agent, dest, $"heading for {sim.Map.PlacePhrase(dest)}", cause, _lastEventId, out var departId))
        {
            _walkingToStop = true;
            _lastEventId = departId;
        }
        else
        {
            _next++; // skip an unreachable stop; NoRoute was logged
        }
    }

    public void AddToHash(ref StableHash h)
    {
        h.Add(_next);
        h.Add(_walkingToStop);
    }
}

/// <summary>Party guests: drift between random spots in their allowed rooms, chatting for a while at each.</summary>
public sealed class WanderBehaviour(IReadOnlyList<string> roomNames, int minWaitTicks, int maxWaitTicks) : IBehaviour
{
    private bool _walking;
    private string? _forcedRoom;
    private long _forcedUntil;

    /// <summary>Makes this guest go to a particular room for a while (a complication, or the fireworks).</summary>
    public void Visit(string room, long untilTick, Agent agent)
    {
        _forcedRoom = room;
        _forcedUntil = untilTick;
        _walking = false;
        agent.Interrupt();
    }

    public void Think(Simulation sim, Agent agent)
    {
        var rng = sim.RandomFor(agent);
        if (_walking)
        {
            _walking = false;
            agent.Intention = rng.Chance(50) ? "chatting" : "enjoying the party";
            agent.BeginWait(sim.Clock.Tick + rng.Range(minWaitTicks, maxWaitTicks + 1));
            return;
        }

        if (_forcedRoom != null && sim.Clock.Tick >= _forcedUntil) _forcedRoom = null;
        var allowed = _forcedRoom != null ? (IReadOnlyList<string>)[_forcedRoom] : roomNames;
        var rooms = sim.Map.Rooms.Where(r => allowed.Contains(r.Name)).ToList();
        for (int attempt = 0; attempt < 8 && rooms.Count > 0; attempt++)
        {
            var room = rooms[rng.Range(0, rooms.Count)];
            var spot = new GridPos(rng.Range(room.X0, room.X1 + 1), rng.Range(room.Y0, room.Y1 + 1));
            if (!sim.Map.IsWalkable(spot, 0) || spot == agent.Tile(sim.Map)) continue;
            var path = sim.Pathfinder.FindPath(agent.Tile(sim.Map), spot);
            if (path is null || (path.Count > 40 && _forcedRoom is null)) continue;
            agent.Intention = _forcedRoom == "Service corridor" ? "looking for the restroom" : _forcedRoom == "Terrace" ? "watching the fireworks" : "mingling";
            agent.BeginWalk(path, spot);
            _walking = true;
            return;
        }
        agent.BeginWait(sim.Clock.Tick + minWaitTicks);
    }

    public void AddToHash(ref StableHash h)
    {
        h.Add(_walking);
        h.Add(_forcedRoom ?? "");
        h.Add(_forcedUntil);
    }
}
