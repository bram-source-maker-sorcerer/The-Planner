using Planner.Sim.Core;
using Planner.Sim.World;

namespace Planner.Sim.Agents;

/// <summary>
/// The night watchman: walks his patrol route, but goes to look when something suspicious is reported,
/// searches the area for a while, then returns to his route. After stopping a crew member he holds them briefly.
/// </summary>
public sealed class GuardBehaviour(RouteBehaviour patrol) : IBehaviour
{
    private enum Mode { Patrol, Investigate, Search, Hold, Watch }

    private const int SearchTicks = 4 * SimClock.TicksPerSecond;
    private const int SearchSpots = 3;
    private const int HoldTicks = 20 * SimClock.TicksPerSecond;

    private Mode _mode = Mode.Patrol;
    private GridPos _target;
    private bool _goingThere;
    private int? _cause;
    private int _watchTicks;
    private string _watchIntention = "";
    private bool _holding;
    private int _spotsLeft;
    private bool _pendingLook;

    public RouteBehaviour Patrol => patrol;
    public bool IsInvestigating => _mode is Mode.Investigate or Mode.Search;
    public GridPos Target => _target;

    /// <summary>True when the watchman is heading for, or searching, a spot within <paramref name="radius"/> tiles.</summary>
    public bool InvestigatingNear(GridPos p, int radius) =>
        IsInvestigating && Math.Max(Math.Abs(_target.X - p.X), Math.Abs(_target.Y - p.Y)) <= radius;

    public void Investigate(Simulation sim, Agent agent, GridPos target, int cause)
    {
        if (_mode == Mode.Hold) return;
        _mode = Mode.Investigate;
        _target = target;
        _goingThere = false;
        _cause = cause;
        agent.Interrupt();
    }

    /// <summary>Goes somewhere and stays a while without searching (e.g. to watch the fireworks).</summary>
    public void WatchFrom(Simulation sim, Agent agent, GridPos target, int seconds, string intention, int cause)
    {
        if (_mode != Mode.Patrol) return;
        _mode = Mode.Watch;
        _target = target;
        _goingThere = false;
        _cause = cause;
        _watchTicks = seconds * SimClock.TicksPerSecond;
        _watchIntention = intention;
        agent.Interrupt();
    }

    public void Escort(Simulation sim, Agent agent, int cause)
    {
        _mode = Mode.Hold;
        _holding = false;
        _cause = cause;
        agent.Interrupt();
    }

    public void Think(Simulation sim, Agent agent)
    {
        switch (_mode)
        {
            case Mode.Hold:
                if (_holding)
                {
                    _holding = false;
                    _mode = Mode.Patrol;
                    patrol.Resume();
                    patrol.Think(sim, agent);
                    return;
                }
                _holding = true;
                agent.Intention = "holding a suspect";
                agent.BeginWait(sim.Clock.Tick + HoldTicks);
                return;

            case Mode.Investigate:
            case Mode.Watch:
                if (!_goingThere)
                {
                    bool watching = _mode == Mode.Watch;
                    if (sim.TrySendTo(agent, _target, watching ? _watchIntention : "investigating", watching ? _watchIntention : "something suspicious was reported", _cause, out _))
                    {
                        _goingThere = true;
                        return;
                    }
                    _mode = Mode.Patrol;
                    patrol.Resume();
                    patrol.Think(sim, agent);
                    return;
                }
                if (_mode == Mode.Watch)
                {
                    _mode = Mode.Search; // a timed stay without searching, then back to patrol
                    _spotsLeft = 0;
                    agent.Intention = _watchIntention;
                    agent.BeginWait(sim.Clock.Tick + _watchTicks);
                    return;
                }
                _mode = Mode.Search;
                _spotsLeft = SearchSpots;
                agent.Intention = "searching the area";
                agent.BeginWait(sim.Clock.Tick + SearchTicks);
                return;

            case Mode.Search:
                if (_pendingLook)
                {
                    _pendingLook = false;
                    agent.BeginWait(sim.Clock.Tick + SearchTicks);
                    return;
                }
                if (_spotsLeft > 0 && _watchTicks == 0)
                {
                    // Look around a few nearby spots: hiding close by is not always enough.
                    _spotsLeft--;
                    var rng = sim.RandomFor(agent);
                    for (int attempt = 0; attempt < 10; attempt++)
                    {
                        var spot = new GridPos(_target.X + rng.Range(-5, 6), _target.Y + rng.Range(-5, 6));
                        if (!sim.Map.IsWalkable(spot, 0) || spot == agent.Tile(sim.Map)) continue;
                        var path = sim.Pathfinder.FindPath(agent.Tile(sim.Map), spot);
                        if (path is null || path.Count > 12) continue;
                        agent.Intention = "searching the area";
                        agent.BeginWalk(path, spot);
                        _pendingLook = true;
                        return;
                    }
                }
                _watchTicks = 0;
                _mode = Mode.Patrol;
                patrol.Resume();
                patrol.Think(sim, agent);
                return;

            default:
                patrol.Think(sim, agent);
                return;
        }
    }

    public void AddToHash(ref StableHash h)
    {
        h.Add((int)_mode);
        h.Add(_target.X);
        h.Add(_target.Y);
        h.Add(_spotsLeft);
        h.Add(_pendingLook);
        patrol.AddToHash(ref h);
    }
}
