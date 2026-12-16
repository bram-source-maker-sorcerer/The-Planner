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
    private int _next;
    private bool _walkingToStop;
    private int? _lastEventId;

    public void Think(Simulation sim, Agent agent)
    {
        if (_walkingToStop)
        {
            // Just arrived at the stop we were walking to: wait there.
            _walkingToStop = false;
            var stop = stops[_next];
            var arrived = sim.Log.Add(sim.Clock.Tick, EventKind.Arrived, agent.Id,
                $"{agent.Name} reaches {sim.Map.PlacePhrase(sim.Map.Point(stop.Point))}", cause, _lastEventId, stop.Point);
            _lastEventId = arrived.Id;
            agent.Intention = stop.Intention;
            agent.BeginWait(sim.Clock.Tick + Math.Max(1, stop.WaitTicks));
            _next++;
            if (_next >= stops.Count)
            {
                if (loop) _next = 0;
            }
            return;
        }

        if (_next >= stops.Count)
        {
            agent.Intention = stops.Count > 0 ? stops[^1].Intention : "";
            agent.BeginWait(long.MaxValue);
            return;
        }

        var target = stops[_next];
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

        var rooms = sim.Map.Rooms.Where(r => roomNames.Contains(r.Name)).ToList();
        for (int attempt = 0; attempt < 8 && rooms.Count > 0; attempt++)
        {
            var room = rooms[rng.Range(0, rooms.Count)];
            var spot = new GridPos(rng.Range(room.X0, room.X1 + 1), rng.Range(room.Y0, room.Y1 + 1));
            if (!sim.Map.IsWalkable(spot, 0) || spot == agent.Tile(sim.Map)) continue;
            var path = sim.Pathfinder.FindPath(agent.Tile(sim.Map), spot);
            if (path is null || path.Count > 40) continue;
            agent.Intention = "mingling";
            agent.BeginWalk(path, spot);
            _walking = true;
            return;
        }
        agent.BeginWait(sim.Clock.Tick + minWaitTicks);
    }

    public void AddToHash(ref StableHash h) => h.Add(_walking);
}
