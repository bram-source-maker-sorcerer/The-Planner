using Godot;
using Planner.Sim;
using Planner.Sim.Agents;
using Planner.Sim.Planning;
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

    /// <summary>The plan to draw while planning (markers and waits-for arrows).</summary>
    public Plan? PlanToShow { get; set; }
    public string? HighlightObjective { get; set; }

    private ObjectiveTracker? Tracker => _host.Sim.Objectives;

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
            DrawObjectives(arrows: true);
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
            DrawObjectives(arrows: false);
            DrawBubbles();
            return;
        }
        // Overlay: the blueprint lies over the building, people and their thoughts stay on top.
        DrawBlueprint(0.5f);
        DrawObjectives(arrows: true);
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
    }

    private void DrawBubbles()
    {
        foreach (var a in _host.Sim.Agents)
        {
            bool guardBusy = a.Role == AgentRole.Guard && (a.Intention.StartsWith("investigating") || a.Intention.StartsWith("searching") || a.Intention.StartsWith("holding") || a.Intention.Contains("fireworks"));
            if ((a.Role == AgentRole.Crew && a.Condition != AgentCondition.Gone) || a == Selected || guardBusy) DrawBubble(a, AgentScreenPos(a));
        }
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
        if (!a.IsActive) color = color.Darkened(0.5f) with { A = a.Condition == AgentCondition.Gone ? 0.35f : 1f };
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

        // Attention bar: how closely someone is watching this crew member (full = spotted).
        var sec = _host.Sim.Security;
        if (a.Role == AgentRole.Crew && a.IsActive && sec.Enabled && sec.AttentionOn(a) > 0)
        {
            float f = sec.AttentionOn(a) / (float)Planner.Sim.Security.SecuritySystem.AttentionMax;
            var bar = new Rect2(pos + new Vector2(-18, r + 24), new Vector2(36, 6));
            DrawRect(bar, Palette.Ink);
            DrawRect(new Rect2(bar.Position, new Vector2(36 * f, 6)), f < 0.5f ? Palette.Mustard : Palette.Bad);
        }
        if (a.Condition == AgentCondition.Detained)
            DrawString(_font, pos + new Vector2(-40, -r - 14), "HELD", HorizontalAlignment.Center, 80, 13, Palette.Bad);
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

    // ---------- Objectives ----------

    private void DrawObjectives(bool arrows)
    {
        var plan = Tracker?.Plan ?? PlanToShow;
        if (plan is null) return;
        var mission = _host.Sim.Mission;
        var pos = new Dictionary<string, Vector2>();
        foreach (var group in mission.Objectives.GroupBy(o => o.Point))
        {
            var list = group.ToList();
            var c = TileCenter(Map.Point(group.Key)) + new Vector2(0, -Px * 0.9f);
            for (int i = 0; i < list.Count; i++) pos[list[i].Id] = c + new Vector2((i - (list.Count - 1) / 2f) * 34, 0);
        }

        if (arrows)
            foreach (var o in mission.Objectives)
            {
                foreach (var r in o.Requires) Arrow(pos[r], pos[o.Id], Palette.Mustard, dashed: true, o.Id);
                foreach (var w in plan.WaitsFor(o.Id)) Arrow(pos[w], pos[o.Id], Palette.Cream, dashed: false, o.Id);
            }

        for (int i = 0; i < mission.Objectives.Count; i++)
        {
            var o = mission.Objectives[i];
            var p = pos[o.Id];
            var who = plan.AssigneeOf(o.Id);
            var state = Tracker?.StateOf(o.Id);
            bool highlight = HighlightObjective == o.Id;
            float r = highlight ? 17 : 14;
            if (highlight) DrawCircle(p, r + 8, Palette.Mustard with { A = 0.35f });
            var fill = who is null ? new Color(0.25f, 0.24f, 0.23f) : Palette.CrewColor(who);
            if (state == ObjectiveState.Done) fill = Palette.Good;
            DrawCircle(p, r + 2, Palette.Ink);
            DrawCircle(p, r, fill);
            if (state == ObjectiveState.Active)
            {
                float t = (float)(Time.GetTicksMsec() % 1000) / 1000f;
                DrawArc(p, r + 4 + 6 * t, 0, Mathf.Tau, 24, Palette.Cream with { A = 1 - t }, 2);
            }
            if (o.Primary) DrawArc(p, r + 4, 0, Mathf.Tau, 24, Palette.Mustard, 2.5f);
            string label = state == ObjectiveState.Done ? UiKit.Glyph("✓", "ok") : (i + 1).ToString();
            DrawString(_font, p + new Vector2(-15, 6), label, HorizontalAlignment.Center, 30, 16, Palette.Ink);
            if (highlight)
            {
                var text = o.Title + (who is null ? "" : $" ({who})");
                DrawString(_font, p + new Vector2(-110, r + 18), text, HorizontalAlignment.Center, 220, 12,
                    Mode == ViewMode.Diorama ? Palette.Cream : Palette.BlueprintLine);
            }
        }
    }

    private void Arrow(Vector2 from, Vector2 to, Color color, bool dashed, string targetId)
    {
        var dir = (to - from).Normalized();
        var a = from + dir * 18;
        var b = to - dir * 20;
        if (a.DistanceTo(b) < 4) return;
        float alpha = HighlightObjective is null || HighlightObjective == targetId ? 0.95f : 0.35f;
        var c = color with { A = alpha };
        if (dashed) DrawDashedLine(a, b, c, 2.5f, 9);
        else DrawLine(a, b, c, 2.5f);
        var side = new Vector2(-dir.Y, dir.X);
        DrawColoredPolygon([b + dir * 4, b - dir * 10 + side * 6, b - dir * 10 - side * 6], c);
    }

    private bool IsWall(int x, int y) => x >= 0 && y >= 0 && x < Map.Width && y < Map.Height && Map.TileAt(x, y) == TileKind.Wall;

    private void DrawAgents(bool blueprintStyle)
    {
        // Crew sharing a spot (e.g. all at the car park before the job) are fanned out so each stays readable.
        var crewAtTile = new Dictionary<GridPos, int>();
        foreach (var a in _host.Sim.Agents)
        {
            var pos = AgentScreenPos(a);
            if (a.Role != AgentRole.Crew)
            {
                DrawCircle(pos, 6, Palette.BlueprintLine with { A = 0.5f });
                continue;
            }
            var tile = a.Tile(Map);
            int k = crewAtTile.TryGetValue(tile, out var n) ? n : 0;
            crewAtTile[tile] = k + 1;
            pos += new Vector2(k * 24, 0);
            DrawCircle(pos, 10, Palette.AgentColor(a));
            DrawString(_font, pos + new Vector2(-10, 5), a.Name[..1], HorizontalAlignment.Center, 20, 13, Palette.Ink);
        }
        if (PlanToShow != null && Tracker is null)
        {
            var start = _host.Sim.Agents.First(a => a.Role == AgentRole.Crew);
            DrawString(_font, AgentScreenPos(start) + new Vector2(-30, 28), "CREW STARTS HERE", HorizontalAlignment.Left, -1, 12, Palette.BlueprintLine);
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

    /// <summary>The objective marker under the mouse while planning, if any.</summary>
    public string? ObjectiveAt(Vector2 worldPos)
    {
        var mission = _host.Sim.Mission;
        foreach (var group in mission.Objectives.GroupBy(o => o.Point))
        {
            var list = group.ToList();
            var c = TileCenter(Map.Point(group.Key)) + new Vector2(0, -Px * 0.9f);
            for (int i = 0; i < list.Count; i++)
                if ((c + new Vector2((i - (list.Count - 1) / 2f) * 34, 0)).DistanceTo(worldPos) < 18) return list[i].Id;
        }
        return null;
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
