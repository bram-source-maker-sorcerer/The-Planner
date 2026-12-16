using System.Reflection;
using System.Text.Json;
using Planner.Sim.Agents;
using Planner.Sim.Core;
using Planner.Sim.World;

namespace Planner.Sim;

/// <summary>A mission's starting setup: its map, its people and when it starts. Loaded from data files.</summary>
public sealed record MissionDefinition(string Id, string Name, MissionMap Map, int StartSecondOfDay, IReadOnlyList<AgentSpec> Agents);

public sealed record AgentSpec(string Name, AgentRole Role, string Specialty, Traits Traits, double TilesPerSecond, string Spawn, BehaviourSpec Behaviour);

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
                a.Behaviour.WaitMin, a.Behaviour.WaitMax, a.Behaviour.Intention, a.Behaviour.Cause))).ToList();
        foreach (var a in agents)
        {
            map.Point(a.Spawn);
            foreach (var s in a.Behaviour.Stops ?? []) map.Point(s.Point);
        }
        return new MissionDefinition(dto.Id, dto.Name, map, SimClock.ParseTimeOfDay(dto.StartTime), agents);
    }

    internal static IBehaviour CreateBehaviour(BehaviourSpec spec) => spec.Kind switch
    {
        "idle" => new IdleBehaviour(spec.Intention ?? "on duty"),
        "route" => new RouteBehaviour(
            (spec.Stops ?? []).Select(s => new RouteStop(s.Point, SimClock.SecondsToTicks(s.WaitSeconds), s.Intention)).ToList(),
            spec.Loop, spec.Cause ?? "following orders"),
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
    private sealed record MissionDto(string Id, string Name, string Map, string StartTime, List<AgentDto> Agents);
    private sealed record AgentDto(string Name, string Role, string? Specialty, Traits? Traits, double TilesPerSecond, string Spawn, BehaviourDto Behaviour);
    private sealed record BehaviourDto(string Kind, List<StopSpec>? Stops, bool Loop, List<string>? Rooms, double WaitMin, double WaitMax, string? Intention, string? Cause);
}
