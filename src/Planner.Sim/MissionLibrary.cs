using System.Reflection;
using System.Text.Json;
using Planner.Sim.Agents;
using Planner.Sim.Core;
using Planner.Sim.Planning;
using Planner.Sim.World;

namespace Planner.Sim;

/// <summary>A mission's starting setup: its map, its people and when it starts. Loaded from data files.</summary>
public sealed record MissionDefinition(string Id, string Name, MissionMap Map, int StartSecondOfDay, IReadOnlyList<AgentSpec> Agents,
    IReadOnlyList<ObjectiveDef> Objectives, string Briefing, IReadOnlyList<ComplicationDef> Complications,
    int ComplicationsMin, int ComplicationsMax, int ComplicationWindowFrom, int ComplicationWindowTo)
{
    public IEnumerable<AgentSpec> Crew => Agents.Where(a => a.Role == AgentRole.Crew);
}

public sealed record AgentSpec(string Name, AgentRole Role, string Specialty, Traits Traits, double TilesPerSecond, string Spawn, BehaviourSpec Behaviour,
    ObserverSpec? Observer = null);

public sealed record BehaviourSpec(string Kind, IReadOnlyList<StopSpec>? Stops, bool Loop, IReadOnlyList<string>? Rooms,
    double WaitMin, double WaitMax, string? Intention, string? Cause);

public sealed record StopSpec(string Point, double WaitSeconds, string Intention);

/// <summary>Loads maps and missions that are built into the simulation library as data files.</summary>
public static class MissionLibrary
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static IEnumerable<string> ResourceNames() => typeof(MissionLibrary).Assembly.GetManifestResourceNames();

    public static MissionMap LoadMap(string id)
    {
        var dto = Read<MapDto>($"Planner.Sim.Data.Maps.{id}.json");
        var rooms = dto.Rooms.Select(r => new Room(r.Name, r.Kind == "indoor", r.X0, r.Y0, r.X1, r.Y1)).ToList();
        var points = dto.Points.ToDictionary(kv => kv.Key, kv => new GridPos(kv.Value.X, kv.Value.Y));
        return new MissionMap(dto.Id, dto.Name, dto.TileSize, dto.Rows, rooms, points);
    }

    public static MissionDefinition LoadMission(string id)
    {
        var dto = Read<MissionDto>($"Planner.Sim.Data.Missions.{id}.json");
        var map = LoadMap(dto.Map);
        var agents = dto.Agents.Select(a => new AgentSpec(
            a.Name,
            Enum.Parse<AgentRole>(a.Role, ignoreCase: true),
            a.Specialty ?? "",
            a.Traits ?? new Traits(),
            a.TilesPerSecond <= 0 ? 1.4 : a.TilesPerSecond,
            a.Spawn,
            new BehaviourSpec(a.Behaviour.Kind, a.Behaviour.Stops, a.Behaviour.Loop, a.Behaviour.Rooms,
                a.Behaviour.WaitMin, a.Behaviour.WaitMax, a.Behaviour.Intention, a.Behaviour.Cause),
            a.Observer is { } ob ? new ObserverSpec(ob.Awareness, ob.Radius, ob.Watches ?? []) : null)).ToList();
        foreach (var a in agents)
        {
            map.Point(a.Spawn);
            foreach (var s in a.Behaviour.Stops ?? []) map.Point(s.Point);
        }
        var objectives = (dto.Objectives ?? []).Select(o => new ObjectiveDef(
            o.Id, o.Title, o.Description ?? "", o.Point, SimClock.SecondsToTicks(o.WorkSeconds),
            o.Requirement is { } r ? new Requirement(r.Trait, r.Min, r.Hard) : null,
            o.OpensDoor is { } d ? new GridPos(d.X, d.Y) : null,
            o.Requires ?? [], o.SameAssigneeAs, o.Primary,
            o.Effect is { } ef ? new ObjectiveEffect(ef.Kind, ef.Target, ef.Seconds) : null)).ToList();
        var ids = objectives.Select(o => o.Id).ToHashSet();
        foreach (var o in objectives)
        {
            map.Point(o.Point);
            foreach (var r in o.Requires)
                if (!ids.Contains(r)) throw new FormatException($"Objective '{o.Id}' requires unknown objective '{r}'.");
            if (o.SameAssigneeAs is { } same && !ids.Contains(same)) throw new FormatException($"Objective '{o.Id}' refers to unknown '{same}'.");
            if (o.OpensDoor is { } door && map.TileAt(door) != TileKind.LockedDoor) throw new FormatException($"Objective '{o.Id}' opens {door}, which is not a locked door.");
        }
        var complications = (dto.Complications ?? []).Select(c => new ComplicationDef(c.Id, c.Kind, c.Text, c.Room, c.Point, c.Seconds,
            c.Door is { } d ? new GridPos(d.X, d.Y) : null, c.Stops, c.Objective)).ToList();
        foreach (var c in complications)
        {
            if (c.Point is { } cp) map.Point(cp);
            foreach (var s in c.Stops ?? []) map.Point(s);
            if (c.Objective is { } co && !ids.Contains(co)) throw new FormatException($"Complication '{c.Id}' refers to unknown objective '{co}'.");
        }
        var window = dto.ComplicationWindow ?? [60, 300];
        var count = dto.ComplicationCount ?? [1, 3];
        return new MissionDefinition(dto.Id, dto.Name, map, SimClock.ParseTimeOfDay(dto.StartTime), agents, objectives, dto.Briefing ?? "",
            complications, count[0], count[1], window[0], window[1]);
    }

    internal static IBehaviour CreateBehaviour(BehaviourSpec spec) => spec.Kind switch
    {
        "idle" => new IdleBehaviour(spec.Intention ?? "on duty"),
        "route" => new RouteBehaviour(
            (spec.Stops ?? []).Select(s => new RouteStop(s.Point, SimClock.SecondsToTicks(s.WaitSeconds), s.Intention)).ToList(),
            spec.Loop, spec.Cause ?? "following orders"),
        "plan" => new PlanBehaviour(),
        "guard" => new GuardBehaviour(new RouteBehaviour(
            (spec.Stops ?? []).Select(s => new RouteStop(s.Point, SimClock.SecondsToTicks(s.WaitSeconds), s.Intention)).ToList(),
            true, spec.Cause ?? "patrol route")),
        "wander" => new WanderBehaviour(spec.Rooms ?? [], SimClock.SecondsToTicks(spec.WaitMin), SimClock.SecondsToTicks(spec.WaitMax)),
        _ => throw new FormatException($"Unknown behaviour kind '{spec.Kind}'."),
    };

    private static T Read<T>(string resource)
    {
        using var stream = typeof(MissionLibrary).Assembly.GetManifestResourceStream(resource)
            ?? throw new FileNotFoundException($"Embedded data '{resource}' not found.");
        return JsonSerializer.Deserialize<T>(stream, Json) ?? throw new FormatException($"Empty data file '{resource}'.");
    }

    private sealed record MapDto(string Id, string Name, int TileSize, List<string> Rows, List<RoomDto> Rooms, Dictionary<string, PointDto> Points);
    private sealed record RoomDto(string Name, string Kind, int X0, int Y0, int X1, int Y1);
    private sealed record PointDto(int X, int Y);
    private sealed record MissionDto(string Id, string Name, string Map, string StartTime, string? Briefing, List<AgentDto> Agents, List<ObjectiveDto>? Objectives,
        List<ComplicationDto>? Complications, int[]? ComplicationCount, int[]? ComplicationWindow);
    private sealed record ComplicationDto(string Id, string Kind, string Text, string? Room, string? Point, int Seconds, PointDto? Door, List<string>? Stops, string? Objective);
    private sealed record ObserverDto(int Awareness, int Radius, List<string>? Watches);
    private sealed record EffectDto(string Kind, string? Target, int Seconds);
    private sealed record ObjectiveDto(string Id, string Title, string? Description, string Point, double WorkSeconds, RequirementDto? Requirement,
        PointDto? OpensDoor, List<string>? Requires, string? SameAssigneeAs, bool Primary, EffectDto? Effect);
    private sealed record RequirementDto(string Trait, int Min, bool Hard);
    private sealed record AgentDto(string Name, string Role, string? Specialty, Traits? Traits, double TilesPerSecond, string Spawn, BehaviourDto Behaviour, ObserverDto? Observer);
    private sealed record BehaviourDto(string Kind, List<StopSpec>? Stops, bool Loop, List<string>? Rooms, double WaitMin, double WaitMax, string? Intention, string? Cause);
}
