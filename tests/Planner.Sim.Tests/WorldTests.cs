using Planner.Sim.Navigation;
using Planner.Sim.World;

namespace Planner.Sim.Tests;

public static class WorldTests
{
    private static readonly MissionMap Map = MissionLibrary.LoadMap("marina-club");

    [Test]
    public static void MarinaMapLoads()
    {
        Assert.Equal(48, Map.Width, "width");
        Assert.Equal(30, Map.Height, "height");
        Assert.Equal(10, Map.Rooms.Count, "rooms");
        Assert.True(Map.Points.Count >= 20, "points of interest");
        Assert.Equal(2, Map.LockTierAt(new GridPos(30, 12)), "office door is tier 2");
        Assert.Equal(1, Map.LockTierAt(new GridPos(33, 19)), "service door is tier 1");
        Assert.Equal("Commodore's office", Map.PlaceName(Map.Point("office_desk")), "room lookup");
    }

    [Test]
    public static void RouteIntoTheBallroomIsValid()
    {
        var pf = new Pathfinder(Map);
        var start = Map.Point("car_park");
        var path = pf.FindPath(start, Map.Point("ballroom_center"));
        Assert.True(path != null, "a route exists");
        CheckPath(start, path!, 0);
        Assert.True(path!.Contains(new GridPos(2, 7)), "it uses the main entrance");
    }

    [Test]
    public static void LockedOfficeIsUnreachableWithoutLockSkill()
    {
        var pf = new Pathfinder(Map);
        var start = Map.Point("corridor_east");
        Assert.True(pf.FindPath(start, Map.Point("office_desk"), lockSkill: 0) == null, "no route without skill");
        Assert.True(pf.FindPath(start, Map.Point("office_desk"), lockSkill: 1) == null, "tier 1 skill is not enough");
        var path = pf.FindPath(start, Map.Point("office_desk"), lockSkill: 2);
        Assert.True(path != null && path.Contains(new GridPos(30, 12)), "tier 2 skill passes through the office door");
    }

    [Test]
    public static void SameQuestionAlwaysGetsTheSameRoute()
    {
        var a = new Pathfinder(Map).FindPath(Map.Point("car_park"), Map.Point("jetty_end"))!;
        var pf = new Pathfinder(Map);
        pf.FindPath(Map.Point("kitchen"), Map.Point("terrace")); // reuse must not change results
        var b = pf.FindPath(Map.Point("car_park"), Map.Point("jetty_end"))!;
        Assert.Equal(string.Join(" ", a), string.Join(" ", b), "route");
    }

    [Test]
    public static void FiveHundredRandomRoutesAreValidAndComplete()
    {
        var pf = new Pathfinder(Map);
        var rng = new Planner.Sim.Core.SimRandom(500);
        var walkable = new List<GridPos>();
        for (int y = 0; y < Map.Height; y++)
            for (int x = 0; x < Map.Width; x++)
                if (Map.IsWalkable(new GridPos(x, y), 0)) walkable.Add(new GridPos(x, y));
        var region = FloodRegions(0);
        int found = 0, unreachable = 0;
        long expanded = 0;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < 500; i++)
        {
            var a = walkable[rng.Range(0, walkable.Count)];
            var b = walkable[rng.Range(0, walkable.Count)];
            var path = pf.FindPath(a, b);
            expanded += pf.LastExpanded;
            bool connected = region[a.Y * Map.Width + a.X] == region[b.Y * Map.Width + b.X];
            Assert.Equal(connected, path != null, $"route found for {a}->{b} matches connectivity");
            if (path != null) { CheckPath(a, path, 0); found++; } else unreachable++;
        }
        Program.Notes.Add($"Pathfinding: 500 random routes in {sw.ElapsedMilliseconds} ms ({found} found, {unreachable} correctly unreachable, avg {expanded / 500} tiles examined)");
        Assert.True(sw.ElapsedMilliseconds < 2000, "500 routes in under 2 s");
    }

    /// <summary>Every step is to a neighbouring walkable tile, without cutting wall corners or entering doors diagonally.</summary>
    internal static void CheckPath(GridPos start, List<GridPos> path, int lockSkill)
    {
        var prev = start;
        foreach (var p in path)
        {
            int dx = p.X - prev.X, dy = p.Y - prev.Y;
            Assert.True(Math.Abs(dx) <= 1 && Math.Abs(dy) <= 1 && (dx != 0 || dy != 0), $"step {prev}->{p} is adjacent");
            Assert.True(Map.IsWalkable(p, lockSkill), $"step onto {p} is walkable");
            if (dx != 0 && dy != 0)
            {
                Assert.True(!Map.IsDoor(p) && !Map.IsDoor(prev), $"no diagonal through a doorway at {p}");
                Assert.True(Map.IsWalkable(new GridPos(prev.X + dx, prev.Y), lockSkill) &&
                            Map.IsWalkable(new GridPos(prev.X, prev.Y + dy), lockSkill), $"no corner cutting at {p}");
            }
            prev = p;
        }
    }

    private static int[] FloodRegions(int lockSkill)
    {
        var region = new int[Map.Width * Map.Height];
        Array.Fill(region, -1);
        int next = 0;
        for (int i = 0; i < region.Length; i++)
        {
            var s = new GridPos(i % Map.Width, i / Map.Width);
            if (region[i] >= 0 || !Map.IsWalkable(s, lockSkill)) continue;
            var queue = new Queue<GridPos>();
            queue.Enqueue(s);
            region[i] = next;
            while (queue.Count > 0)
            {
                var c = queue.Dequeue();
                foreach (var (dx, dy) in new[] { (0, -1), (1, 0), (0, 1), (-1, 0) })
                {
                    var n = new GridPos(c.X + dx, c.Y + dy);
                    if (!Map.IsWalkable(n, lockSkill) || region[n.Y * Map.Width + n.X] >= 0) continue;
                    region[n.Y * Map.Width + n.X] = next;
                    queue.Enqueue(n);
                }
            }
            next++;
        }
        return region;
    }
}
