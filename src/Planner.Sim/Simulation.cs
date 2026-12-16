using Planner.Sim.Agents;
using Planner.Sim.Core;
using Planner.Sim.Navigation;
using Planner.Sim.Planning;
using Planner.Sim.Security;
using Planner.Sim.World;

namespace Planner.Sim;

/// <summary>
/// One running mission. Advances only in whole ticks via <see cref="Step"/>; given the same mission,
/// plan and seed it always produces exactly the same events and end state.
/// Knows nothing about Godot or drawing.
/// </summary>
public enum MissionOutcome
{
    InProgress,
    Success,
    /// <summary>The main goals were reached, but not everyone got away (decision D3).</summary>
    PartialSuccess,
    /// <summary>The job could not be finished because of what happened on the night.</summary>
    Failed,
    /// <summary>The plan itself got stuck (nobody could continue), with nothing going wrong.</summary>
    Stalled,
    /// <summary>The job was called off (by order or plan B) and the crew left.</summary>
    Aborted,
}

/// <summary>
/// Surprises: complications happen. Reactions: guests, staff and the watchman notice the crew and the crew react.
/// The planning screen's logic check runs with both off, to judge the plan itself and nothing else (decision D5).
/// </summary>
public sealed record SimOptions(bool Surprises = true, bool Reactions = true)
{
    public static readonly SimOptions Full = new();
    public static readonly SimOptions LogicOnly = new(false, false);
}

public sealed class Simulation
{
    /// <summary>If no crew member moves, works or waits for a set time for this long, the plan is stuck.</summary>
    public const int StallTicks = 30 * SimClock.TicksPerSecond;

    private long _quietSince = -1;

    private readonly List<Agent> _agents = new();
    private readonly Dictionary<int, SimRandom> _agentRandom = new();

    public MissionDefinition Mission { get; }
    /// <summary>This run's own copy of the map (doors opened during the mission change it).</summary>
    public MissionMap Map { get; }
    /// <summary>Objective progress; null when the mission runs without a plan (crew stand by).</summary>
    public ObjectiveTracker? Objectives { get; }
    public SimOptions Options { get; }
    public SecuritySystem Security { get; }
    public Complications Complications { get; }
    public OrderSystem Orders { get; }
    /// <summary>Observes the night for the after-action report (never changes anything).</summary>
    public Reporting.NightRecorder Recorder { get; }
    public MissionOutcome Outcome { get; private set; } = MissionOutcome.InProgress;
    public long? OutcomeTick { get; private set; }
    public string OutcomeText { get; private set; } = "";
    public SimClock Clock { get; }
    public SimRandom Random { get; }
    public EventLog Log { get; } = new();
    public Pathfinder Pathfinder { get; }
    public IReadOnlyList<Agent> Agents => _agents;

    /// <summary>Raised after every completed tick (tests and the after-action recorder listen here).</summary>
    public event Action<Simulation>? Stepped;

    public Simulation(MissionDefinition mission, ulong seed, Plan? plan = null, SimOptions? options = null, IReadOnlyList<IssuedOrder>? replayOrders = null)
    {
        Mission = mission;
        Options = options ?? SimOptions.Full;
        Map = mission.Map.Clone();
        Clock = new SimClock(mission.StartSecondOfDay);
        Random = new SimRandom(seed);
        Pathfinder = new Pathfinder(Map);
        if (plan != null) Objectives = new ObjectiveTracker(this, plan.Clone());
        int id = 0;
        foreach (var spec in mission.Agents)
        {
            int speed = (int)Math.Round(spec.TilesPerSecond * mission.Map.TileSize / SimClock.TicksPerSecond);
            var agent = new Agent(id, spec.Name, spec.Role, spec.Specialty, spec.Traits, speed,
                MissionLibrary.CreateBehaviour(spec.Behaviour), Map.CenterOf(Map.Point(spec.Spawn)), spec.Observer);
            _agents.Add(agent);
            _agentRandom[id] = Random.Fork($"agent:{id}:{spec.Name}");
            id++;
        }
        Security = new SecuritySystem(this, Options.Reactions && plan != null);
        Complications = new Complications(this, Options.Surprises && plan != null);
        Orders = new OrderSystem(this, replayOrders);
        Recorder = new Reporting.NightRecorder(this);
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
        Complications.Update();
        if (Outcome == MissionOutcome.InProgress) Orders.BeginTick();
        foreach (var a in _agents)
        {
            if (a.Behaviour is PlanBehaviour pb && pb.WantsToReact(this, a)) a.Behaviour.Think(this, a);
            if (a.Activity == AgentActivity.Waiting && tick >= a.WaitUntilTick) a.SetIdle();
            if (a.Activity == AgentActivity.Idle) a.Behaviour.Think(this, a);
            if (a.Activity == AgentActivity.Walking && a.StepMovement(Map))
                a.Behaviour.Think(this, a); // react on the same tick as arriving
        }
        Security.Update();
        CheckOutcome();
        Recorder.Record();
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
    public bool TrySendTo(Agent agent, GridPos destination, string intention, string cause, int? causedBy, out int eventId, bool logNoRoute = true)
    {
        var from = agent.Tile(Map);
        var path = Pathfinder.FindPath(from, destination, lockSkill: 0);
        if (path is null)
        {
            eventId = logNoRoute
                ? Log.Add(Clock.Tick, EventKind.NoRoute, agent.Id,
                    $"{agent.Name} cannot find a way to {Map.PlacePhrase(destination)}", cause, causedBy, Map.PlaceName(destination)).Id
                : causedBy ?? -1;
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

    /// <summary>All the objectives of a crew member who can no longer take part are dropped.</summary>
    public void DropObjectivesOf(Agent agent, string reason, int causedBy)
    {
        if (Objectives is null) return;
        foreach (var id in Objectives.Plan.Order)
            if (Objectives.Plan.AssigneeOf(id) == agent.Name && !Objectives.IsDone(id))
                Objectives.Drop(id, reason, causedBy);
    }

    /// <summary>
    /// Success when every main goal is done (partial if someone was caught or left); failed when a main goal can no
    /// longer happen because of the night's events; stalled when the plan itself leaves the crew unable to continue.
    /// </summary>
    private void CheckOutcome()
    {
        if (Objectives is null || Outcome != MissionOutcome.InProgress) return;
        var crew = _agents.Where(a => a.Role == AgentRole.Crew).ToList();
        var lostCrew = crew.Where(a => !a.IsActive).Select(a => $"{a.Name} {(a.Condition == AgentCondition.Detained ? "was caught" : "slipped away")}").ToList();
        if (Objectives.AllPrimaryDone)
        {
            if (lostCrew.Count == 0)
                SetOutcome(MissionOutcome.Success, $"Job done at {Clock.TimeText(Clock.Tick)}: the ledger is on the boat and the whole crew got away.",
                    EventKind.MissionComplete, "all main goals complete");
            else
                SetOutcome(MissionOutcome.PartialSuccess, $"Job done at {Clock.TimeText(Clock.Tick)}, at a cost: {string.Join(", ", lostCrew)}.",
                    EventKind.MissionComplete, "all main goals complete, not everyone got away");
            return;
        }
        if (Orders.CalledOff)
        {
            if (crew.All(a => !a.IsActive))
            {
                int away = crew.Count(a => a.Condition == AgentCondition.Gone), caught = crew.Count - away;
                SetOutcome(MissionOutcome.Aborted, $"Called off at {Clock.TimeText(Clock.Tick)}: {away} got away" + (caught > 0 ? $", {caught} caught." : "."),
                    EventKind.PlanStalled, "the job was called off");
            }
            return;
        }
        var lostGoal = Mission.Objectives.FirstOrDefault(o => o.Primary && Objectives.IsLost(o.Id));
        if (lostGoal != null && lostCrew.Count > 0)
        {
            SetOutcome(MissionOutcome.Failed, $"The job failed at {Clock.TimeText(Clock.Tick)}: {string.Join(", ", lostCrew)}, so “{lostGoal.Title}” could not happen.",
                EventKind.PlanStalled, "a main goal became impossible");
            return;
        }
        bool progressing = false;
        var waiting = new List<string>();
        foreach (var a in _agents)
        {
            if (a.Behaviour is not PlanBehaviour pb) continue;
            if (pb.Status is CrewStatus.Moving or CrewStatus.Working or CrewStatus.WaitingForTime or CrewStatus.LyingLow or CrewStatus.Fleeing) progressing = true;
            else if (pb.Status is CrewStatus.WaitingForOthers or CrewStatus.Blocked) waiting.Add($"{a.Name} is {a.Intention}");
        }
        if (progressing) { _quietSince = -1; return; }
        if (_quietSince < 0) _quietSince = Clock.Tick;
        if (Clock.Tick - _quietSince < StallTicks) return;

        var unassigned = Mission.Objectives.Where(o => o.Primary && !Objectives.Plan.IsAssigned(o.Id)).Select(o => o.Title).ToList();
        string why = waiting.Count > 0 ? string.Join("; ", waiting) : unassigned.Count > 0
            ? $"nobody was assigned to: {string.Join(", ", unassigned)}" : "nobody has anything left to do";
        if (lostCrew.Count > 0)
            SetOutcome(MissionOutcome.Failed, $"The job failed at {Clock.TimeText(Clock.Tick)}: {string.Join(", ", lostCrew)}; {why}.", EventKind.PlanStalled, why);
        else
            SetOutcome(MissionOutcome.Stalled, $"The plan stalled at {Clock.TimeText(Clock.Tick)}: {why}.", EventKind.PlanStalled, why);
    }

    private void SetOutcome(MissionOutcome outcome, string text, EventKind kind, string cause)
    {
        Outcome = outcome;
        OutcomeTick = Clock.Tick;
        OutcomeText = text;
        Log.Add(Clock.Tick, kind, -1, text, cause);
    }

    /// <summary>Runs until the mission ends or the tick limit is reached. Returns the outcome.</summary>
    public MissionOutcome RunToEnd(int maxTicks)
    {
        for (int i = 0; i < maxTicks && Outcome == MissionOutcome.InProgress; i++) Step();
        return Outcome;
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
        Objectives?.AddToHash(ref h);
        Security.AddToHash(ref h);
        Complications.AddToHash(ref h);
        Orders.AddToHash(ref h);
        h.Add(_quietSince);
        h.Add((int)Outcome);
        return h.Value;
    }
}
