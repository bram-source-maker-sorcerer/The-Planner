using Planner.Sim.Agents;
using Planner.Sim.Core;
using Planner.Sim.Planning;
using Planner.Sim.World;

namespace Planner.Sim.Security;

public enum AlertLevel
{
    Calm = 0,
    Wary = 1,
    Alarmed = 2,
}

/// <summary>A danger a crew member knows about: who, since when, and the event that told them.</summary>
public sealed record Threat(int SourceId, long Since, bool FromLookout, int EventId, string Text);

/// <summary>
/// The club's fictional security, in abstract game terms (vision §13): every guest, staff member and the
/// watchman builds up <b>Attention</b> on crew members who look out of place. Full attention means the crew
/// member is <b>spotted</b>: the club becomes Wary, then Alarmed, and the watchman investigates. When Alarmed,
/// the watchman can stop (detain) a crew member he reaches. No weapons, no injuries (decision D3).
/// Everything here is logged with its cause so the after-action report can explain it.
/// </summary>
public sealed class SecuritySystem
{
    /// <summary>Attention is checked twice per game second.</summary>
    public const int CheckEvery = 5;
    public const int AttentionMax = 1000;
    public const int NoticedAt = 500;
    public const int CalmDownTicks = 90 * SimClock.TicksPerSecond;
    public const int RadioDelayTicks = 2 * SimClock.TicksPerSecond;

    public static readonly string[] RestrictedRooms = ["Service corridor", "Kitchen", "Staff room", "Storeroom", "Commodore's office"];
    public static readonly string[] BackAreas = ["Service yard", "Jetty"];

    private readonly Simulation _sim;
    private readonly int[] _attention;
    private readonly bool[] _noticed;
    private readonly long[] _distractedUntil;
    private readonly Threat?[] _threat;
    private readonly int[] _threatVersion;
    private readonly int[] _lastSeenBy;
    private readonly long[] _radioQuietUntil;
    private readonly int[] _lastGuardDist;
    private readonly List<(long Tick, int Crew, int Guard, int EventId)> _pendingRadio = new();
    private long _lastSpottedTick;
    private int _lastSpottedEvent = -1;
    private int _awarenessPercent = 100;
    private long _awarenessUntil;

    public bool Enabled { get; }
    public AlertLevel Alert { get; private set; } = AlertLevel.Calm;

    public SecuritySystem(Simulation sim, bool enabled)
    {
        _sim = sim;
        Enabled = enabled;
        int n = sim.Agents.Count;
        _attention = new int[n];
        _noticed = new bool[n];
        _distractedUntil = new long[n];
        _threat = new Threat?[n];
        _threatVersion = new int[n];
        _lastSeenBy = new int[n];
        _radioQuietUntil = new long[n];
        _lastGuardDist = new int[n];
        Array.Fill(_lastGuardDist, int.MaxValue);
        Array.Fill(_lastSeenBy, -1);
    }

    /// <summary>Attention on a crew member, 0–1000 (shown as a bar above their head).</summary>
    public int AttentionOn(Agent a) => _attention[a.Id];

    public Threat? ThreatFor(Agent a) => _threat[a.Id];
    public int ThreatVersion(Agent a) => _threatVersion[a.Id];
    public bool IsDistracted(Agent a, long tick) => _distractedUntil[a.Id] > tick;

    public void Distract(Agent who, long untilTick) => _distractedUntil[who.Id] = Math.Max(_distractedUntil[who.Id], untilTick);

    /// <summary>Everyone pays less attention for a while (e.g. fireworks over the marina).</summary>
    public void LowerAwareness(int percent, long untilTick)
    {
        _awarenessPercent = percent;
        _awarenessUntil = untilTick;
    }

    public void Update()
    {
        if (!Enabled) return;
        long tick = _sim.Clock.Tick;
        if (_awarenessUntil > 0 && tick >= _awarenessUntil) { _awarenessPercent = 100; _awarenessUntil = 0; }
        DeliverRadio(tick);
        if (tick % CheckEvery != 0) return;

        foreach (var crew in _sim.Agents)
        {
            if (crew.Role != AgentRole.Crew || !crew.IsActive) continue;
            UpdateAttention(crew, tick);
            UpdateThreat(crew, tick);
            CheckDetention(crew, tick);
        }
        CalmDown(tick);
    }

    // ---------- Attention ----------

    /// <summary>How out of place a crew member looks right now (0 = blends in).</summary>
    /// <summary>How out of place anyone looks just by being here: 2 staff-only rooms, 1 yard and jetty, 0 elsewhere.</summary>
    public static int PlaceScore(MissionMap map, GridPos p)
    {
        var room = map.RoomAt(p);
        return room is null ? 0 : RestrictedRooms.Contains(room.Name) ? 2 : BackAreas.Contains(room.Name) ? 1 : 0;
    }

    public int Suspicion(Agent crew)
    {
        int place = PlaceScore(_sim.Map, crew.Tile(_sim.Map));
        int activity = 0;
        if (crew.Behaviour is PlanBehaviour pb && pb.Status == CrewStatus.Working && pb.CurrentObjective is { } id && _sim.Objectives is { } t)
        {
            var def = t.Def(id);
            if (def.Requirement is { Hard: true }) activity = 3;          // working a lock
            else if (place == 2) activity = 2;                              // rummaging in a staff-only room
        }
        if (crew.Behaviour is PlanBehaviour { Status: CrewStatus.LyingLow }) activity -= 1;
        if (_sim.Objectives is { } tr && tr.Objectives.Any(o => o.SameAssigneeAs is null && tr.CompletedBy(o.Id) == crew.Id && o.Primary)
            && !tr.AllPrimaryDone) activity += 1;                           // carrying the ledger
        return Math.Max(0, place + activity);
    }

    /// <summary>Calm, composed crew members are harder to notice.</summary>
    public static int Cover(Agent crew) => 5 + crew.Traits.Composure / 2;

    public bool Sees(Agent observer, Agent target)
    {
        if (observer.Observer is not { } spec || !observer.IsActive) return false;
        var a = observer.Tile(_sim.Map);
        var b = target.Tile(_sim.Map);
        int dx = a.X - b.X, dy = a.Y - b.Y;
        if (dx * dx + dy * dy > spec.Radius * spec.Radius) return false;
        if (_sim.Map.RoomAt(b) is { } room && spec.Watches.Contains(room.Name)) return true;
        return _sim.Map.LineOfSight(a, b);
    }

    private void UpdateAttention(Agent crew, long tick)
    {
        int s = Suspicion(crew);
        int gain = 0;
        Agent? strongest = null;
        int strongestGain = 0;
        if (s > 0)
        {
            foreach (var o in _sim.Agents)
            {
                if (o.Role == AgentRole.Crew || o.Observer is null || IsDistracted(o, tick) || !Sees(o, crew)) continue;
                // Closer observers notice faster: full strength next to the crew member, fading towards the edge of their view.
                int d = Dist(o.Tile(_sim.Map), crew.Tile(_sim.Map));
                int reach = o.Observer.Radius + 2;
                int heightened = 100 + 50 * (int)Alert; // once the club is wary, everyone looks harder
                int g = s * o.Observer.Awareness * 10 * _awarenessPercent / 100 * heightened / 100 * Math.Max(1, reach - d) / reach / Cover(crew);
                gain += g;
                if (g > strongestGain) { strongestGain = g; strongest = o; }
            }
        }
        int before = _attention[crew.Id];
        if (gain > 0)
        {
            _attention[crew.Id] = Math.Min(AttentionMax, before + gain);
            _lastSeenBy[crew.Id] = strongest!.Id;
        }
        else
        {
            int decay = crew.Behaviour is PlanBehaviour { Status: CrewStatus.LyingLow } ? 12 : 6;
            _attention[crew.Id] = Math.Max(0, before - decay);
        }

        int now = _attention[crew.Id];
        if (now >= NoticedAt && !_noticed[crew.Id] && strongest != null)
        {
            _noticed[crew.Id] = true;
            _sim.Log.Add(tick, EventKind.Noticed, crew.Id,
                $"{strongest.Name} is starting to watch {crew.Name} in {_sim.Map.PlacePhrase(crew.Tile(_sim.Map))}",
                WhatTheyAreDoing(crew), LastCrewEvent(crew), _sim.Map.PlaceName(crew.Tile(_sim.Map)));
        }
        if (now < NoticedAt * 6 / 10) _noticed[crew.Id] = false;
        if (now >= AttentionMax && strongest != null) Spot(crew, strongest, tick);
    }

    private void Spot(Agent crew, Agent by, long tick)
    {
        var place = crew.Tile(_sim.Map);
        var spotted = _sim.Log.Add(tick, EventKind.Spotted, crew.Id,
            $"{by.Name} spots {crew.Name} {WhatTheyAreDoing(crew)} in {_sim.Map.PlacePhrase(place)}",
            $"{crew.Name} looked out of place for too long", LastCrewEvent(crew), _sim.Map.PlaceName(place));
        _attention[crew.Id] = 600;
        _lastSpottedTick = tick;
        _lastSpottedEvent = spotted.Id;
        if (Alert < AlertLevel.Alarmed)
        {
            Alert++;
            _sim.Log.Add(tick, EventKind.AlertChanged, -1,
                Alert == AlertLevel.Wary ? "The club grows wary: the watchman comes to look" : "The club is alarmed: the watchman is searching",
                $"{crew.Name} was spotted", spotted.Id);
        }
        foreach (var g in Guards())
        {
            g.SpeedBonusPercent = (int)Alert * 25;
            if (g.Behaviour is GuardBehaviour gb) gb.Investigate(_sim, g, place, spotted.Id);
        }
    }

    private void CalmDown(long tick)
    {
        if (Alert == AlertLevel.Calm || tick - _lastSpottedTick < CalmDownTicks) return;
        Alert--;
        _lastSpottedTick = tick;
        _sim.Log.Add(tick, EventKind.AlertChanged, -1,
            Alert == AlertLevel.Calm ? "The club calms down again" : "The club relaxes a little, but stays wary",
            "nothing suspicious for a while", _lastSpottedEvent >= 0 ? _lastSpottedEvent : null);
        foreach (var g in Guards()) g.SpeedBonusPercent = (int)Alert * 25;
    }

    // ---------- Threats, lookout warnings and decisions ----------

    private void UpdateThreat(Agent crew, long tick)
    {
        var me = crew.Tile(_sim.Map);
        Agent? danger = null;
        foreach (var g in Guards())
        {
            int d = Dist(g.Tile(_sim.Map), me);
            bool coming = g.Behaviour is GuardBehaviour gb && gb.InvestigatingNear(me, 4);
            if ((d <= 6 && Sees(g, crew)) || (coming && d <= 12)) { danger = g; break; }
        }

        var current = _threat[crew.Id];
        if (danger != null && (current is null || current.SourceId != danger.Id || current.FromLookout))
        {
            if (current is null || current.SourceId != danger.Id)
            {
                var e = _sim.Log.Add(tick, EventKind.Warning, crew.Id,
                    $"{crew.Name} sees the {danger.Name.ToLowerInvariant()} close by", "the watchman is near", LastCrewEvent(crew));
                SetThreat(crew, new Threat(danger.Id, tick, false, e.Id, $"the {danger.Name.ToLowerInvariant()} close by"));
            }
            return;
        }
        if (danger == null)
        {
            // Radio warning from the lookout, before the crew member could see the danger themselves (D4 channel).
            // Only crew who are exposed get a warning, and not again for the same approach.
            if (current is null && Lookout() is { } lookout && lookout.Id != crew.Id && Suspicion(crew) > 0 && tick >= _radioQuietUntil[crew.Id])
                foreach (var g in Guards())
                {
                    int d = Dist(g.Tile(_sim.Map), me);
                    bool approaching = d < _lastGuardDist[crew.Id] || (g.Behaviour is GuardBehaviour gb2 && gb2.InvestigatingNear(me, 4));
                    _lastGuardDist[crew.Id] = d;
                    if (d <= 11 && approaching && LookoutCanSee(lookout, g) && !_pendingRadio.Any(p => p.Crew == crew.Id))
                    {
                        var e = _sim.Log.Add(tick, EventKind.Warning, lookout.Id,
                            $"{lookout.Name} radios {crew.Name}: the {g.Name.ToLowerInvariant()} is heading your way",
                            $"{lookout.Name} is keeping watch", LastCrewEvent(lookout));
                        _pendingRadio.Add((tick + RadioDelayTicks, crew.Id, g.Id, e.Id));
                        break;
                    }
                }
            // The danger has passed once the watchman is well away (a wide margin, so warnings do not flicker).
            if (current != null && tick - current.Since > 3 * SimClock.TicksPerSecond &&
                Dist(_sim.Agents[current.SourceId].Tile(_sim.Map), me) > 12)
            {
                SetThreat(crew, null);
                _radioQuietUntil[crew.Id] = tick + 20 * SimClock.TicksPerSecond;
            }
        }
    }

    private void DeliverRadio(long tick)
    {
        for (int i = _pendingRadio.Count - 1; i >= 0; i--)
        {
            var p = _pendingRadio[i];
            if (p.Tick > tick) continue;
            _pendingRadio.RemoveAt(i);
            var crew = _sim.Agents[p.Crew];
            if (!crew.IsActive || _threat[crew.Id] != null) continue;
            SetThreat(crew, new Threat(p.Guard, tick, true, p.EventId, "the warning"));
        }
    }

    private void SetThreat(Agent crew, Threat? threat)
    {
        _threat[crew.Id] = threat;
        _threatVersion[crew.Id]++;
    }

    /// <summary>The crew member at the radio post (the lookout in position), if any.</summary>
    public Agent? RadioPost() => Enabled || _sim.Objectives != null ? Lookout() : null;

    private Agent? Lookout()
    {
        var t = _sim.Objectives;
        if (t is null) return null;
        foreach (var o in t.Objectives)
        {
            if (o.Effect?.Kind != "lookout" || !t.IsDone(o.Id) || t.CompletedBy(o.Id) is not int id) continue;
            var a = _sim.Agents[id];
            if (a.IsActive && Dist(a.Tile(_sim.Map), _sim.Map.Point(o.Point)) <= 2 &&
                a.Behaviour is PlanBehaviour { Status: CrewStatus.StandingBy or CrewStatus.Working or CrewStatus.WaitingForOthers or CrewStatus.WaitingForTime or CrewStatus.LyingLow })
                return a;
        }
        return null;
    }

    private bool LookoutCanSee(Agent lookout, Agent guard)
    {
        var g = guard.Tile(_sim.Map);
        var room = _sim.Map.RoomAt(g);
        bool outdoors = room is null || !room.Indoor;
        return (outdoors && Dist(lookout.Tile(_sim.Map), g) <= 22) || _sim.Map.LineOfSight(lookout.Tile(_sim.Map), g);
    }

    // ---------- Detention ----------

    private void CheckDetention(Agent crew, long tick)
    {
        if (Alert < AlertLevel.Alarmed) return;
        foreach (var g in Guards())
        {
            int dx = g.X - crew.X, dy = g.Y - crew.Y;
            long reach = _sim.Map.TileSize * 13 / 10;
            if ((long)dx * dx + (long)dy * dy > reach * reach || !Sees(g, crew)) continue;
            var e = _sim.Log.Add(tick, EventKind.Detained, crew.Id,
                $"The {g.Name.ToLowerInvariant()} stops {crew.Name} in {_sim.Map.PlacePhrase(crew.Tile(_sim.Map))}; {crew.Name} is held until the police arrive",
                "caught while the club was alarmed", _lastSpottedEvent >= 0 ? _lastSpottedEvent : LastCrewEvent(crew), _sim.Map.PlaceName(crew.Tile(_sim.Map)));
            crew.Condition = AgentCondition.Detained;
            crew.Interrupt();
            SetThreat(crew, null);
            _sim.DropObjectivesOf(crew, $"{crew.Name} was detained", e.Id);
            if (g.Behaviour is GuardBehaviour gb) gb.Escort(_sim, g, e.Id);
            return;
        }
    }

    /// <summary>
    /// The nearest spot (up to 8 steps away) the watchman cannot see from where he is, preferring less conspicuous
    /// places. Null when the crew member is already out of sight or there is nowhere to go.
    /// </summary>
    public GridPos? FindHidingSpot(Agent crew)
    {
        // Look from where each guard is now, and from where he is heading if he is investigating.
        var eyes = new List<(GridPos From, int Radius)>();
        foreach (var g in Guards())
        {
            int r = g.Observer?.Radius ?? 8;
            eyes.Add((g.Tile(_sim.Map), r));
            if (g.Behaviour is GuardBehaviour { IsInvestigating: true } gb) eyes.Add((gb.Target, r));
        }
        bool Hidden(GridPos p) => eyes.All(e => Dist(e.From, p) > Math.Min(e.Radius, 6) || !_sim.Map.LineOfSight(e.From, p));
        var start = crew.Tile(_sim.Map);
        if (Hidden(start)) return null;
        var seen = new HashSet<GridPos> { start };
        var frontier = new List<GridPos> { start };
        GridPos? best = null;
        int bestScore = int.MaxValue;
        for (int depth = 1; depth <= 8 && frontier.Count > 0; depth++)
        {
            var next = new List<GridPos>();
            foreach (var p in frontier)
                foreach (var (dx, dy) in new[] { (0, -1), (1, 0), (0, 1), (-1, 0) })
                {
                    var n = new GridPos(p.X + dx, p.Y + dy);
                    if (!_sim.Map.IsWalkable(n, 0) || !seen.Add(n)) continue;
                    next.Add(n);
                    if (_sim.Map.IsDoor(n) || !Hidden(n)) continue;
                    int score = depth + PlaceScore(_sim.Map, n) * 3;
                    if (score < bestScore) { bestScore = score; best = n; }
                }
            if (best != null) return best;
            frontier = next;
        }
        return best;
    }

    // ---------- Helpers ----------

    private IEnumerable<Agent> Guards() => _sim.Agents.Where(a => a.Role == AgentRole.Guard && a.IsActive);

    private static int Dist(GridPos a, GridPos b) => Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));

    private string WhatTheyAreDoing(Agent crew)
    {
        if (crew.Behaviour is PlanBehaviour { Status: CrewStatus.Working, CurrentObjective: { } id } && _sim.Objectives is { } t)
            return t.Def(id).Requirement is { Hard: true } ? "working on a lock" : $"busy with “{t.Def(id).Title.ToLowerInvariant()}”";
        return "where guests never go";
    }

    private static int? LastCrewEvent(Agent crew) => crew.Behaviour is PlanBehaviour pb ? pb.LastEventId : null;

    public void AddToHash(ref StableHash h)
    {
        h.Add((int)Alert);
        foreach (var a in _attention) h.Add(a);
        foreach (var d in _distractedUntil) h.Add(d);
        foreach (var t in _threat) h.Add(t?.Since ?? -1);
        h.Add(_pendingRadio.Count);
        h.Add(_awarenessPercent);
    }
}
