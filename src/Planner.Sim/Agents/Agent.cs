using Planner.Sim.Core;
using Planner.Sim.World;

namespace Planner.Sim.Agents;

public enum AgentRole
{
    Crew,
    Guest,
    Staff,
    Guard,
}

public enum AgentActivity
{
    Idle,
    Walking,
    Waiting,
}

/// <summary>
/// Character traits on a 1–10 scale. Fictional game values; they shape decisions, never real-world skills.
/// </summary>
public sealed record Traits(int Composure = 5, int Social = 5, int Locks = 0, int Awareness = 5, int Daring = 5, int Loyalty = 5);

/// <summary>
/// Anyone who moves around the mission: crew, guests, staff, patrols. Positions are whole simulation
/// units (1 tile = 1000) so movement is identical on every machine.
/// </summary>
public sealed class Agent
{
    private readonly List<GridPos> _path = new();
    private int _pathIndex;
    private (int X, int Y) _segFrom;
    private int _segProgress;

    public int Id { get; }
    public string Name { get; }
    public AgentRole Role { get; }
    public string Specialty { get; }
    public Traits Traits { get; }
    public IBehaviour Behaviour { get; }

    /// <summary>Walking speed in simulation units per tick.</summary>
    public int Speed { get; }

    public int X { get; private set; }
    public int Y { get; private set; }
    /// <summary>Position at the previous tick, for smooth drawing between ticks.</summary>
    public int PrevX { get; private set; }
    public int PrevY { get; private set; }

    public AgentActivity Activity { get; private set; } = AgentActivity.Idle;
    public long WaitUntilTick { get; private set; }

    /// <summary>What the character means to do right now, in plain words (shown as a thought bubble).</summary>
    public string Intention { get; set; } = "";

    public GridPos? Destination { get; private set; }
    public IReadOnlyList<GridPos> Path => _path;
    public int PathIndex => _pathIndex;

    public Agent(int id, string name, AgentRole role, string specialty, Traits traits, int speed, IBehaviour behaviour, (int X, int Y) position)
    {
        Id = id;
        Name = name;
        Role = role;
        Specialty = specialty;
        Traits = traits;
        Speed = speed;
        Behaviour = behaviour;
        (X, Y) = position;
        (PrevX, PrevY) = position;
    }

    public GridPos Tile(MissionMap map) => map.TileOf(X, Y);

    public void BeginWalk(IReadOnlyList<GridPos> path, GridPos destination)
    {
        _path.Clear();
        _path.AddRange(path);
        _pathIndex = 0;
        _segFrom = (X, Y);
        _segProgress = 0;
        Destination = destination;
        Activity = _path.Count == 0 ? AgentActivity.Idle : AgentActivity.Walking;
    }

    public void BeginWait(long untilTick)
    {
        Activity = AgentActivity.Waiting;
        WaitUntilTick = untilTick;
    }

    public void SetIdle() => Activity = AgentActivity.Idle;

    internal void StorePrevious() => (PrevX, PrevY) = (X, Y);

    /// <summary>Moves along the path by this tick's speed. Returns true on the tick the destination is reached.</summary>
    internal bool StepMovement(MissionMap map)
    {
        if (Activity != AgentActivity.Walking) return false;
        int budget = Speed;
        while (budget > 0 && _pathIndex < _path.Count)
        {
            var to = map.CenterOf(_path[_pathIndex]);
            int dx = to.X - _segFrom.X, dy = to.Y - _segFrom.Y;
            int length = dx != 0 && dy != 0 ? map.TileSize * 1414 / 1000 : Math.Abs(dx) + Math.Abs(dy);
            if (length == 0) { _pathIndex++; continue; }
            int remaining = length - _segProgress;
            if (budget >= remaining)
            {
                budget -= remaining;
                (X, Y) = to;
                _segFrom = to;
                _segProgress = 0;
                _pathIndex++;
            }
            else
            {
                _segProgress += budget;
                budget = 0;
                X = _segFrom.X + (int)((long)dx * _segProgress / length);
                Y = _segFrom.Y + (int)((long)dy * _segProgress / length);
            }
        }
        if (_pathIndex >= _path.Count)
        {
            Activity = AgentActivity.Idle;
            return true;
        }
        return false;
    }

    internal void AddToHash(ref StableHash h)
    {
        h.Add(Id);
        h.Add(X);
        h.Add(Y);
        h.Add((int)Activity);
        h.Add(WaitUntilTick);
        h.Add(_pathIndex);
        h.Add(_path.Count);
        h.Add(_segProgress);
        h.Add(Intention);
        Behaviour.AddToHash(ref h);
    }
}
