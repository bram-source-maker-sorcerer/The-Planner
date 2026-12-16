using Planner.Sim.Agents;
using Planner.Sim.Core;
using Planner.Sim.Navigation;
using Planner.Sim.World;

namespace Planner.Sim;

/// <summary>
/// One running mission. Advances only in whole ticks via <see cref="Step"/>; given the same mission,
/// plan and seed it always produces exactly the same events and end state.
/// Knows nothing about Godot or drawing.
/// </summary>
public sealed class Simulation
{
    private readonly List<Agent> _agents = new();
    private readonly Dictionary<int, SimRandom> _agentRandom = new();

    public MissionDefinition Mission { get; }
    public MissionMap Map => Mission.Map;
    public SimClock Clock { get; }
    public SimRandom Random { get; }
    public EventLog Log { get; } = new();
    public Pathfinder Pathfinder { get; }
    public IReadOnlyList<Agent> Agents => _agents;

    /// <summary>Raised after every completed tick (tests and the after-action recorder listen here).</summary>
    public event Action<Simulation>? Stepped;

    public Simulation(MissionDefinition mission, ulong seed)
    {
        Mission = mission;
        Clock = new SimClock(mission.StartSecondOfDay);
        Random = new SimRandom(seed);
        Pathfinder = new Pathfinder(mission.Map);
        int id = 0;
        foreach (var spec in mission.Agents)
        {
            int speed = (int)Math.Round(spec.TilesPerSecond * mission.Map.TileSize / SimClock.TicksPerSecond);
            var agent = new Agent(id, spec.Name, spec.Role, spec.Specialty, spec.Traits, speed,
                MissionLibrary.CreateBehaviour(spec.Behaviour), mission.Map.CenterOf(mission.Map.Point(spec.Spawn)));
            _agents.Add(agent);
            _agentRandom[id] = Random.Fork($"agent:{id}:{spec.Name}");
            id++;
        }
        Log.Add(0, EventKind.MissionStarted, -1, $"{mission.Name} begins at {Clock.TimeText(0)}", "mission start");
    }

    /// <summary>This agent's own random stream (independent of everyone else's rolls).</summary>
    public SimRandom RandomFor(Agent agent) => _agentRandom[agent.Id];

    public Agent? FindAgent(string name) => _agents.FirstOrDefault(a => a.Name == name);

    /// <summary>Advance the mission by exactly one tick.</summary>
    public void Step()
    {
        long tick = Clock.Tick;
        foreach (var a in _agents) a.StorePrevious();
        foreach (var a in _agents)
        {
            if (a.Activity == AgentActivity.Waiting && tick >= a.WaitUntilTick) a.SetIdle();
            if (a.Activity == AgentActivity.Idle) a.Behaviour.Think(this, a);
            if (a.Activity == AgentActivity.Walking && a.StepMovement(Map))
                a.Behaviour.Think(this, a); // react on the same tick as arriving
        }
        Clock.Advance();
        Stepped?.Invoke(this);
    }

    public void Run(int ticks)
    {
        for (int i = 0; i < ticks; i++) Step();
    }

    /// <summary>
    /// Plans a route and starts walking. Logs a Departed event, or a NoRoute event when the
    /// destination cannot be reached (for example behind a locked door).
    /// </summary>
    public bool TrySendTo(Agent agent, GridPos destination, string intention, string cause, int? causedBy, out int eventId)
    {
        var from = agent.Tile(Map);
        var path = Pathfinder.FindPath(from, destination, lockSkill: 0);
        if (path is null)
        {
            eventId = Log.Add(Clock.Tick, EventKind.NoRoute, agent.Id,
                $"{agent.Name} cannot find a way to {Map.PlacePhrase(destination)}", cause, causedBy, Map.PlaceName(destination)).Id;
            agent.Intention = "looking for another way";
            agent.BeginWait(Clock.Tick + SimClock.TicksPerSecond);
            return false;
        }
        agent.Intention = intention;
        agent.BeginWalk(path, destination);
        string fromPlace = Map.PlacePhrase(from), toPlace = Map.PlacePhrase(destination);
        string text = fromPlace == toPlace
            ? $"{agent.Name} moves across {toPlace}"
            : $"{agent.Name} leaves {fromPlace} for {toPlace}";
        eventId = Log.Add(Clock.Tick, EventKind.Departed, agent.Id, text, cause, causedBy, Map.PlaceName(from)).Id;
        return true;
    }

    /// <summary>A fingerprint of the whole simulation state. Equal checksums mean identical runs.</summary>
    public ulong Checksum()
    {
        var h = StableHash.Create();
        h.Add(Clock.Tick);
        Map.AddToHash(ref h);
        Random.AddToHash(ref h);
        foreach (var a in _agents)
        {
            a.AddToHash(ref h);
            _agentRandom[a.Id].AddToHash(ref h);
        }
        Log.AddToHash(ref h);
        return h.Value;
    }
}
