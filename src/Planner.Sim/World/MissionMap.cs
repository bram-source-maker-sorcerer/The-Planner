using Planner.Sim.Core;

namespace Planner.Sim.World;

public enum TileKind : byte
{
    Ground,
    Floor,
    Wall,
    Door,
    LockedDoor,
    Palm,
    Jetty,
    Water,
    Car,
}

/// <summary>A grid position measured in whole tiles.</summary>
public readonly record struct GridPos(int X, int Y)
{
    public override string ToString() => $"({X},{Y})";
}

/// <summary>A named area of the map, used for labels, wandering and reports.</summary>
public sealed record Room(string Name, bool Indoor, int X0, int Y0, int X1, int Y1)
{
    public bool Contains(GridPos p) => p.X >= X0 && p.X <= X1 && p.Y >= Y0 && p.Y <= Y1;
}

/// <summary>
/// The physical layout of one mission location. The same data draws the planning blueprint
/// and the living diorama, so a plan always matches the world (Director decision D1).
/// </summary>
public sealed class MissionMap
{
    private readonly TileKind[] _tiles;
    private readonly byte[] _lockTier;

    public string Id { get; }
    public string Name { get; }
    public int Width { get; }
    public int Height { get; }
    /// <summary>Simulation units per tile. Positions are whole numbers so every machine computes identical results.</summary>
    public int TileSize { get; }
    public IReadOnlyList<Room> Rooms { get; }
    public IReadOnlyDictionary<string, GridPos> Points { get; }

    public MissionMap(string id, string name, int tileSize, IReadOnlyList<string> rows, IReadOnlyList<Room> rooms,
        IReadOnlyDictionary<string, GridPos> points)
    {
        Id = id;
        Name = name;
        TileSize = tileSize;
        Height = rows.Count;
        Width = rows[0].Length;
        _tiles = new TileKind[Width * Height];
        _lockTier = new byte[Width * Height];
        for (int y = 0; y < Height; y++)
        {
            if (rows[y].Length != Width) throw new FormatException($"Map row {y} has length {rows[y].Length}, expected {Width}.");
            for (int x = 0; x < Width; x++)
            {
                char c = rows[y][x];
                int i = y * Width + x;
                (_tiles[i], _lockTier[i]) = c switch
                {
                    ',' => (TileKind.Ground, (byte)0),
                    '.' => (TileKind.Floor, (byte)0),
                    '#' => (TileKind.Wall, (byte)0),
                    'D' => (TileKind.Door, (byte)0),
                    'S' => (TileKind.LockedDoor, (byte)1),
                    'L' => (TileKind.LockedDoor, (byte)2),
                    'T' => (TileKind.Palm, (byte)0),
                    '=' => (TileKind.Jetty, (byte)0),
                    '~' => (TileKind.Water, (byte)0),
                    'P' => (TileKind.Car, (byte)0),
                    _ => throw new FormatException($"Unknown map character '{c}' at {x},{y}."),
                };
            }
        }
        Rooms = rooms;
        Points = points;
        foreach (var (pointName, p) in points)
            if (!IsWalkable(p, 0)) throw new FormatException($"Point '{pointName}' at {p} is not walkable.");
    }

    private MissionMap(MissionMap other)
    {
        Id = other.Id;
        Name = other.Name;
        TileSize = other.TileSize;
        Width = other.Width;
        Height = other.Height;
        _tiles = (TileKind[])other._tiles.Clone();
        _lockTier = (byte[])other._lockTier.Clone();
        Rooms = other.Rooms;
        Points = other.Points;
    }

    /// <summary>An independent copy, so doors opened in one mission run never affect another run.</summary>
    public MissionMap Clone() => new(this);

    /// <summary>Locks an ordinary door (a complication: staff lock up).</summary>
    public void LockDoor(GridPos p, int tier)
    {
        int i = p.Y * Width + p.X;
        if (_tiles[i] != TileKind.Door) return;
        _tiles[i] = TileKind.LockedDoor;
        _lockTier[i] = (byte)tier;
    }

    /// <summary>Clear line of sight between two tiles: walls, palms and locked doors block it.</summary>
    public bool LineOfSight(GridPos a, GridPos b)
    {
        int x0 = a.X, y0 = a.Y, x1 = b.X, y1 = b.Y;
        int dx = Math.Abs(x1 - x0), dy = -Math.Abs(y1 - y0);
        int sx = x0 < x1 ? 1 : -1, sy = y0 < y1 ? 1 : -1, err = dx + dy;
        while (true)
        {
            if ((x0 != a.X || y0 != a.Y) && (x0 != b.X || y0 != b.Y))
                if (TileAt(x0, y0) is TileKind.Wall or TileKind.Palm or TileKind.LockedDoor) return false;
            if (x0 == x1 && y0 == y1) return true;
            int e2 = 2 * err;
            if (e2 >= dy) { err += dy; x0 += sx; }
            if (e2 <= dx) { err += dx; y0 += sy; }
        }
    }

    /// <summary>Turns a locked door into an ordinary door (after a crew member has worked the lock).</summary>
    public void UnlockDoor(GridPos p)
    {
        int i = p.Y * Width + p.X;
        if (_tiles[i] != TileKind.LockedDoor) return;
        _tiles[i] = TileKind.Door;
        _lockTier[i] = 0;
    }

    public bool InBounds(GridPos p) => p.X >= 0 && p.Y >= 0 && p.X < Width && p.Y < Height;

    public TileKind TileAt(GridPos p) => _tiles[p.Y * Width + p.X];

    public TileKind TileAt(int x, int y) => _tiles[y * Width + x];

    /// <summary>Abstract lock tier of a locked door (1 or 2), 0 for anything else.</summary>
    public int LockTierAt(GridPos p) => _lockTier[p.Y * Width + p.X];

    public bool IsDoor(GridPos p) => TileAt(p) is TileKind.Door or TileKind.LockedDoor;

    /// <summary>
    /// Whether someone can stand on or pass this tile. A locked door only lets through someone whose
    /// lock skill reaches its tier (in PT-1 nobody passes locked doors until the lock system arrives in WP-4).
    /// </summary>
    public bool IsWalkable(GridPos p, int lockSkill)
    {
        if (!InBounds(p)) return false;
        return TileAt(p) switch
        {
            TileKind.Ground or TileKind.Floor or TileKind.Door or TileKind.Jetty => true,
            TileKind.LockedDoor => lockSkill >= LockTierAt(p) && LockTierAt(p) > 0 && lockSkill > 0,
            _ => false,
        };
    }

    public Room? RoomAt(GridPos p)
    {
        foreach (var r in Rooms) if (r.Contains(p)) return r;
        return null;
    }

    public string PlaceName(GridPos p) => RoomAt(p)?.Name ?? (TileAt(p) == TileKind.Door ? "a doorway" : "the grounds");

    /// <summary>Place name for sentences: "the Ballroom", "the grounds", "a doorway".</summary>
    public string PlacePhrase(GridPos p)
    {
        var room = RoomAt(p);
        if (room != null) return "the " + room.Name;
        return TileAt(p) is TileKind.Door or TileKind.LockedDoor ? "a doorway" : "the grounds";
    }

    public GridPos Point(string name) =>
        Points.TryGetValue(name, out var p) ? p : throw new KeyNotFoundException($"Map '{Id}' has no point '{name}'.");

    /// <summary>Centre of a tile in simulation units.</summary>
    public (int X, int Y) CenterOf(GridPos p) => (p.X * TileSize + TileSize / 2, p.Y * TileSize + TileSize / 2);

    public GridPos TileOf(int x, int y) => new(x / TileSize, y / TileSize);

    public void AddToHash(ref StableHash h)
    {
        h.Add(Id);
        h.Add(Width);
        h.Add(Height);
        foreach (var t in _tiles) h.Add((byte)t);
        foreach (var t in _lockTier) h.Add(t);
    }
}
