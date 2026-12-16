using Planner.Sim.World;

namespace Planner.Sim.Navigation;

/// <summary>
/// A* route finding on the tile grid. Straight steps cost 10, diagonal steps 14. Diagonals never cut
/// past a wall corner and never pass through a doorway, so characters walk through doors squarely.
/// Ties are broken by a fixed order, so the same question always gets the same route.
/// </summary>
public sealed class Pathfinder
{
    public const int StraightCost = 10;
    public const int DiagonalCost = 14;

    private static readonly (int dx, int dy)[] Directions =
    {
        (0, -1), (1, 0), (0, 1), (-1, 0), // N E S W
        (1, -1), (1, 1), (-1, 1), (-1, -1), // NE SE SW NW
    };

    private readonly MissionMap _map;
    private readonly int[] _gScore;
    private readonly int[] _cameFrom;
    private readonly int[] _visitStamp;
    private readonly bool[] _closed;
    private int _stamp;

    /// <summary>How many tiles the last search examined (for performance checks).</summary>
    public int LastExpanded { get; private set; }

    public Pathfinder(MissionMap map)
    {
        _map = map;
        int n = map.Width * map.Height;
        _gScore = new int[n];
        _cameFrom = new int[n];
        _visitStamp = new int[n];
        _closed = new bool[n];
    }

    /// <summary>Route from start to goal (excluding start, including goal), or null when unreachable.</summary>
    public List<GridPos>? FindPath(GridPos start, GridPos goal, int lockSkill = 0)
    {
        LastExpanded = 0;
        if (!_map.IsWalkable(goal, lockSkill) || !_map.InBounds(start)) return null;
        if (start == goal) return new List<GridPos>();

        _stamp++;
        int w = _map.Width;
        int startI = start.Y * w + start.X, goalI = goal.Y * w + goal.X;
        var open = new PriorityQueue<int, (int f, int h, int seq)>();
        int seq = 0;
        Touch(startI);
        _gScore[startI] = 0;
        open.Enqueue(startI, (Heuristic(start, goal), Heuristic(start, goal), seq++));

        while (open.TryDequeue(out int cur, out _))
        {
            if (_closed[cur]) continue;
            _closed[cur] = true;
            LastExpanded++;
            if (cur == goalI) return Reconstruct(startI, goalI);

            var cp = new GridPos(cur % w, cur / w);
            bool curIsDoor = _map.IsDoor(cp);
            for (int d = 0; d < Directions.Length; d++)
            {
                var (dx, dy) = Directions[d];
                var np = new GridPos(cp.X + dx, cp.Y + dy);
                if (!_map.IsWalkable(np, lockSkill)) continue;
                bool diagonal = dx != 0 && dy != 0;
                if (diagonal)
                {
                    if (curIsDoor || _map.IsDoor(np)) continue;
                    if (!_map.IsWalkable(new GridPos(cp.X + dx, cp.Y), lockSkill) ||
                        !_map.IsWalkable(new GridPos(cp.X, cp.Y + dy), lockSkill)) continue;
                }
                int ni = np.Y * w + np.X;
                Touch(ni);
                if (_closed[ni]) continue;
                int g = _gScore[cur] + (diagonal ? DiagonalCost : StraightCost);
                if (g >= _gScore[ni]) continue;
                _gScore[ni] = g;
                _cameFrom[ni] = cur;
                int h = Heuristic(np, goal);
                open.Enqueue(ni, (g + h, h, seq++));
            }
        }
        return null;
    }

    private void Touch(int i)
    {
        if (_visitStamp[i] == _stamp) return;
        _visitStamp[i] = _stamp;
        _gScore[i] = int.MaxValue;
        _closed[i] = false;
        _cameFrom[i] = -1;
    }

    private static int Heuristic(GridPos a, GridPos b)
    {
        int dx = Math.Abs(a.X - b.X), dy = Math.Abs(a.Y - b.Y);
        return StraightCost * (dx + dy) + (DiagonalCost - 2 * StraightCost) * Math.Min(dx, dy);
    }

    private List<GridPos> Reconstruct(int startI, int goalI)
    {
        var path = new List<GridPos>();
        int w = _map.Width;
        for (int i = goalI; i != startI; i = _cameFrom[i]) path.Add(new GridPos(i % w, i / w));
        path.Reverse();
        return path;
    }
}
