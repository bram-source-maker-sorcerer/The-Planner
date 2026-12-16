using Godot;
using Planner.Sim;
using Planner.Sim.Agents;
using Planner.Sim.World;

namespace ThePlanner;

public enum ViewMode
{
    Diorama,
    DioramaWithBlueprint,
    Blueprint,
}

/// <summary>
/// Draws the mission map and everyone in it. Placeholder art drawn in code (decision D2): a 3/4 top-down
/// diorama (D1) where walls have height, plus the same map as an architect's blueprint.
/// It only reads the simulation; it never changes it.
/// </summary>
public partial class WorldView : Node2D
{
    public const float Px = 40f; // screen pixels per tile at zoom 1
    private const float WallHeight = Px * 0.55f;

    private SimHost _host = null!;
    private Font _font = null!;

    public ViewMode Mode { get; set; } = ViewMode.Diorama;
    public Agent? Selected { get; set; }

    private MissionMap Map => _host.Sim.Map;

    public void Init(SimHost host)
    {
        _host = host;
        _font = ThemeDB.FallbackFont;
    }

    public Vector2 WorldSize => new(Map.Width * Px, Map.Height * Px);

    public override void _Process(double delta) => QueueRedraw();

    public override void _Draw()
    {
        if (Mode == ViewMode.Blueprint)
        {
            DrawBlueprint(1f);
            DrawAgents(blueprintStyle: true);
            return;
        }
        DrawGround();
        DrawLights();
        bool overlay = Mode == ViewMode.DioramaWithBlueprint;
        DrawRowsWithAgents(includeAgents: !overlay);
        if (!overlay)
        {
            DrawRoomLabels();
            return;
        }
        // Overlay: the blueprint lies over the building, people and their thoughts stay on top.
        DrawBlueprint(0.5f);
        foreach (var a in _host.Sim.Agents.OrderBy(a => a.Y)) DrawAgent(a, AgentScreenPos(a));
        DrawBubbles();
    }

    // ---------- Diorama ----------

    private void DrawGround()
    {
        for (int y = 0; y < Map.Height; y++)
        for (int x = 0; x < Map.Width; x++)
        {
            var p = new GridPos(x, y);
            var r = TileRect(x, y);
            switch (Map.TileAt(p))
            {
                case TileKind.Water:
                    DrawRect(r, Palette.Water);
                    if ((x * 7 + y * 3) % 5 == 0) DrawLine(r.Position + new Vector2(6, 14), r.Position + new Vector2(26, 14), Palette.WaterLight, 2);
                    break;
                case TileKind.Jetty:
                    DrawRect(r, Palette.Jetty);
                    for (int i = 1; i < 4; i++) DrawLine(r.Position + new Vector2(0, i * 10), r.Position + new Vector2(Px, i * 10), Palette.Wood, 1);
                    break;
                case TileKind.Ground:
                case TileKind.Palm:
                case TileKind.Car:
                    var room = Map.RoomAt(p);
                    DrawRect(r, room != null ? Palette.FloorFor(room.Name) : ((x + y) % 2 == 0 ? Palette.Ground : Palette.GroundDark));
                    break;
                default:
                    DrawFloor(p, r);
                    break;
            }
        }
    }

    private void DrawFloor(GridPos p, Rect2 r)
    {
        var room = Map.RoomAt(p);
        var baseColor = Palette.FloorFor(room?.Name);
        if (room?.Name == "Kitchen") baseColor = (p.X + p.Y) % 2 == 0 ? new Color("e9dfc8") : new Color("9cbab2");
        else if (room?.Name == "Ballroom" && (p.X + p.Y) % 2 == 0) baseColor = baseColor.Darkened(0.06f);
        DrawRect(r, baseColor);
        if (Map.TileAt(p) is TileKind.Door or TileKind.LockedDoor) DrawRect(r, Palette.FloorFor("Service corridor"));
    }

    private void DrawLights()
    {
        // Warm pools of lamplight; drawn under walls and people so the night scene feels lived-in.
        (string point, float radius)[] lamps =
        [
            ("ballroom_center", 5.5f), ("bar_counter", 3.5f), ("terrace", 4f), ("terrace_rail", 3f),
            ("corridor_mid", 2.5f), ("service_yard", 3f), ("jetty_start", 2.5f), ("office_desk", 2f),
        ];
        foreach (var (point, radius) in lamps)
        {
            var c = TileCenter(Map.Point(point));
            for (int i = 12; i >= 1; i--)
                DrawCircle(c, radius * Px * i / 12f, new Color(1f, 0.78f, 0.42f, 0.02f));
        }
    }

    private void DrawRowsWithAgents(bool includeAgents)
    {
        var byRow = _host.Sim.Agents
            .Select(a => (agent: a, pos: AgentScreenPos(a)))
            .GroupBy(t => Mathf.Clamp((int)(t.pos.Y / Px), 0, Map.Height - 1))
            .ToDictionary(g => g.Key, g => g.OrderBy(t => t.pos.Y).ToList());

        for (int y = 0; y < Map.Height; y++)
        {
            for (int x = 0; x < Map.Width; x++)
            {
                var p = new GridPos(x, y);
                switch (Map.TileAt(p))
                {
                    case TileKind.Wall: DrawWall(x, y); break;
                    case TileKind.Door: DrawDoor(x, y, false); break;
                    case TileKind.LockedDoor: DrawDoor(x, y, true); break;
                    case TileKind.Palm: DrawPalm(x, y); break;
                    case TileKind.Car: DrawCar(x, y); break;
                }
            }
            if (includeAgents && byRow.TryGetValue(y, out var agents))
                foreach (var (agent, pos) in agents) DrawAgent(agent, pos);
        }
        // Thought bubbles last, so walls never hide them.
        if (includeAgents) DrawBubbles();
    }

    private void DrawBubbles()
    {
        foreach (var a in _host.Sim.Agents)
            if (a.Role == AgentRole.Crew || a == Selected) DrawBubble(a, AgentScreenPos(a));
    }

    private void DrawWall(int x, int y)
    {
        var top = new Rect2(x * Px, y * Px - WallHeight, Px, Px);
        bool wallBelow = y + 1 < Map.Height && Map.TileAt(x, y + 1) == TileKind.Wall;
        if (!wallBelow) DrawRect(new Rect2(x * Px, (y + 1) * Px - WallHeight, Px, WallHeight), Palette.Wood);
        DrawRect(top, Palette.WoodLight);
        DrawRect(new Rect2(top.Position, new Vector2(Px, 3)), Palette.Cream.Darkened(0.35f));
    }

    private void DrawDoor(int x, int y, bool locked)
    {
        var p = new GridPos(x, y);
        bool horizontalWall = x > 0 && x + 1 < Map.Width && Map.TileAt(x - 1, y) == TileKind.Wall;
        var frame = locked ? Palette.Mustard : Palette.Wood;
        if (horizontalWall)
        {
            DrawRect(new Rect2(x * Px, y * Px - 4, Px, 8), frame);
            DrawRect(new Rect2(x * Px + 3, y * Px - 2, Px - 6, 4), locked ? Palette.BurntOrange : Palette.Jetty);
        }
        else
        {
            DrawRect(new Rect2(x * Px + Px / 2 - 4, y * Px, 8, Px), frame);
            DrawRect(new Rect2(x * Px + Px / 2 - 2, y * Px + 3, 4, Px - 6), locked ? Palette.BurntOrange : Palette.Jetty);
        }
        if (locked)
        {
            var c = TileCenter(p) + new Vector2(0, -Px * 0.6f);
            DrawCircle(c, 9, Palette.Ink);
            DrawString(_font, c + new Vector2(-12, 5), new string('I', Map.LockTierAt(p)), HorizontalAlignment.Center, 24, 12, Palette.Mustard);
        }
    }

    private void DrawPalm(int x, int y)
    {
        var c = TileCenter(new GridPos(x, y));
        DrawLine(c + new Vector2(0, 14), c + new Vector2(4, -22), new Color("6b4b2a"), 5);
        var crown = c + new Vector2(4, -26);
        for (int i = 0; i < 6; i++)
        {
            float a = i * Mathf.Pi / 3f;
            DrawLine(crown, crown + new Vector2(Mathf.Cos(a), Mathf.Sin(a) * 0.6f) * 26, new Color("2f6b3a"), 7);
        }
        DrawCircle(crown, 6, new Color("3f7f46"));
    }

    private void DrawCar(int x, int y)
    {
        if (x > 0 && Map.TileAt(x - 1, y) == TileKind.Car) return; // draw each car once, from its left tile
        var r = new Rect2(x * Px + 3, y * Px + 6, Px * 2 - 6, Px - 12);
        var body = x < 9 ? Palette.BurntOrange : Palette.TealLight;
        DrawRect(new Rect2(r.Position + new Vector2(2, 4), r.Size), new Color(0, 0, 0, 0.3f));
        DrawRect(r, body);
        DrawRect(new Rect2(r.Position + new Vector2(r.Size.X * 0.3f, 4), new Vector2(r.Size.X * 0.4f, r.Size.Y - 8)), Palette.Cream.Darkened(0.2f));
    }

    private void DrawAgent(Agent a, Vector2 pos)
    {
        var color = Palette.AgentColor(a);
        float r = a.Role == AgentRole.Crew ? 11f : 9f;
        // shadow, body, head: a small upright figure seen from above at an angle
        DrawSetTransform(pos + new Vector2(0, 6), 0, new Vector2(1, 0.45f));
        DrawCircle(Vector2.Zero, r + 2, new Color(0, 0, 0, 0.35f));
        DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        DrawCircle(pos + new Vector2(0, -4), r, color.Darkened(0.25f));
        DrawCircle(pos + new Vector2(0, -6), r - 2, color);
        DrawCircle(pos + new Vector2(0, -r - 8), r * 0.55f, new Color("e2b48c"));
        if (a.Role == AgentRole.Guard) DrawRect(new Rect2(pos + new Vector2(-6, -r - 14), new Vector2(12, 4)), Palette.Ink);
        if (a == Selected) DrawArc(pos + new Vector2(0, 4), r + 7, 0, Mathf.Tau, 32, Palette.Mustard, 3);
        if (a.Role == AgentRole.Crew || a == Selected)
            DrawString(_font, pos + new Vector2(-60, r + 18), a.Name, HorizontalAlignment.Center, 120, 15, Palette.Cream);
    }

    private void DrawBubble(Agent a, Vector2 pos)
    {
        if (string.IsNullOrEmpty(a.Intention)) return;
        const int size = 14;
        var textSize = _font.GetStringSize(a.Intention, HorizontalAlignment.Left, -1, size);
        var box = new Rect2(pos + new Vector2(-textSize.X / 2 - 8, -58), new Vector2(textSize.X + 16, 24));
        DrawRect(box, new Color(0.95f, 0.91f, 0.82f, 0.93f));
        DrawRect(box, Palette.Ink, false, 1.5f);
        DrawColoredPolygon([box.Position + new Vector2(box.Size.X / 2 - 5, 24), box.Position + new Vector2(box.Size.X / 2 + 5, 24), pos + new Vector2(0, -24)], new Color(0.95f, 0.91f, 0.82f, 0.93f));
        DrawString(_font, box.Position + new Vector2(8, 17), a.Intention, HorizontalAlignment.Left, -1, size, Palette.Ink);
    }

    private void DrawRoomLabels()
    {
        foreach (var room in Map.Rooms)
        {
            var pos = new Vector2(room.X0 * Px + 6, room.Y0 * Px + 20);
            DrawString(_font, pos + new Vector2(1, 1), room.Name, HorizontalAlignment.Left, -1, 15, new Color(0.1f, 0.08f, 0.07f, 0.75f));
            DrawString(_font, pos, room.Name, HorizontalAlignment.Left, -1, 15, new Color(0.97f, 0.93f, 0.85f, 0.9f));
        }
    }

    // ---------- Blueprint ----------

    private void DrawBlueprint(float opacity)
    {
        var size = WorldSize;
        DrawRect(new Rect2(Vector2.Zero, size), Palette.Blueprint with { A = opacity });
        var grid = Palette.BlueprintGrid with { A = Palette.BlueprintGrid.A * opacity * 1.6f };
        for (int x = 0; x <= Map.Width; x++) DrawLine(new Vector2(x * Px, 0), new Vector2(x * Px, size.Y), grid, 1);
        for (int y = 0; y <= Map.Height; y++) DrawLine(new Vector2(0, y * Px), new Vector2(size.X, y * Px), grid, 1);
        var line = Palette.BlueprintLine with { A = opacity };
        var faint = Palette.BlueprintLine with { A = 0.35f * opacity };

        for (int y = 0; y < Map.Height; y++)
        for (int x = 0; x < Map.Width; x++)
        {
            var t = Map.TileAt(x, y);
            var r = TileRect(x, y);
            switch (t)
            {
                case TileKind.Wall:
                    // outline only the wall edges that face open space, like an architect's drawing
                    if (!IsWall(x, y - 1)) DrawLine(r.Position, r.Position + new Vector2(Px, 0), line, 2);
                    if (!IsWall(x, y + 1)) DrawLine(r.Position + new Vector2(0, Px), r.End, line, 2);
                    if (!IsWall(x - 1, y)) DrawLine(r.Position, r.Position + new Vector2(0, Px), line, 2);
                    if (!IsWall(x + 1, y)) DrawLine(r.Position + new Vector2(Px, 0), r.End, line, 2);
                    break;
                case TileKind.Door:
                case TileKind.LockedDoor:
                    DrawArc(r.Position + new Vector2(0, Px), Px * 0.9f, -Mathf.Pi / 2, 0, 10, line, 1.5f);
                    if (t == TileKind.LockedDoor)
                        DrawString(_font, r.Position + new Vector2(0, -4), $"LOCK {Map.LockTierAt(new GridPos(x, y))}", HorizontalAlignment.Left, -1, 11, Palette.Mustard with { A = opacity });
                    break;
                case TileKind.Water:
                    if ((x + y) % 3 == 0) DrawLine(r.Position + new Vector2(8, 20), r.Position + new Vector2(30, 20), faint, 1);
                    break;
                case TileKind.Jetty:
                    DrawRect(r, faint, false, 1);
                    break;
                case TileKind.Palm:
                case TileKind.Car:
                    DrawCircle(r.GetCenter(), 6, faint);
                    break;
            }
        }
        foreach (var room in Map.Rooms)
        {
            var c = new Vector2((room.X0 + room.X1 + 1) * Px / 2f, (room.Y0 + room.Y1 + 1) * Px / 2f);
            DrawString(_font, c + new Vector2(-150, 6), room.Name.ToUpperInvariant(), HorizontalAlignment.Center, 300, 16, line);
        }
        DrawString(_font, new Vector2(Px, size.Y - Px * 0.4f), $"{Map.Name.ToUpperInvariant()} · GROUND FLOOR · 1 SQUARE = 1 TILE", HorizontalAlignment.Left, -1, 14, line);
    }

    private bool IsWall(int x, int y) => x >= 0 && y >= 0 && x < Map.Width && y < Map.Height && Map.TileAt(x, y) == TileKind.Wall;

    private void DrawAgents(bool blueprintStyle)
    {
        foreach (var a in _host.Sim.Agents)
        {
            var pos = AgentScreenPos(a);
            var c = a.Role == AgentRole.Crew ? Palette.AgentColor(a) : Palette.BlueprintLine with { A = 0.5f };
            DrawCircle(pos, a.Role == AgentRole.Crew ? 9 : 6, c);
            if (a.Role == AgentRole.Crew)
                DrawString(_font, pos + new Vector2(-60, 24), a.Name.ToUpperInvariant(), HorizontalAlignment.Center, 120, 13, Palette.BlueprintLine);
        }
    }

    // ---------- Helpers ----------

    private static Rect2 TileRect(int x, int y) => new(x * Px, y * Px, Px, Px);

    private static Vector2 TileCenter(GridPos p) => new((p.X + 0.5f) * Px, (p.Y + 0.5f) * Px);

    /// <summary>Screen position, blended between the last two ticks so movement looks smooth at any frame rate.</summary>
    public Vector2 AgentScreenPos(Agent a)
    {
        float t = (float)_host.Alpha;
        float scale = Px / Map.TileSize;
        float x = Mathf.Lerp(a.PrevX, a.X, t) * scale;
        float y = Mathf.Lerp(a.PrevY, a.Y, t) * scale;
        return new Vector2(x, y);
    }

    public Agent? AgentAt(Vector2 worldPos)
    {
        Agent? best = null;
        float bestDist = Px * 0.7f;
        foreach (var a in _host.Sim.Agents)
        {
            float d = AgentScreenPos(a).DistanceTo(worldPos + new Vector2(0, 6));
            if (d < bestDist) { bestDist = d; best = a; }
        }
        return best;
    }
}
