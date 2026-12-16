using Planner.Sim.Agents;
using Planner.Sim.Core;
using Planner.Sim.Planning;
using Planner.Sim.Security;

namespace Planner.Sim;

public enum OrderKind
{
    Wait,
    Continue,
    Skip,
    DoNext,
    PlanB,
    CallOff,
}

/// <summary>
/// A high-level instruction from the player (vision §11): never "walk here", always a decision the crew carries
/// out themselves. <c>Crew</c> null means everyone. <c>Seconds</c> limits a wait (0 = until told to continue).
/// </summary>
public sealed record Order(OrderKind Kind, string? Crew = null, string? Objective = null, int PlanB = -1, int Seconds = 0);

/// <summary>An order as the player gave it, with the tick it was given. The list of these replays a night exactly.</summary>
public sealed record IssuedOrder(long Tick, Order Order);

/// <summary>
/// Gets the player's orders to the crew (decision D4): over the radio when a lookout is at the radio post (a few
/// seconds), otherwise slowly by word of mouth. Crew members follow orders in character: a very daring one may
/// ignore an order to wait, a timid one may not dare to carry on. Also fires plan B cards when their condition is met.
/// </summary>
public sealed class OrderSystem
{
    public const int RadioDelayTicks = 3 * SimClock.TicksPerSecond;
    public const int SlowDelayTicks = 20 * SimClock.TicksPerSecond;

    private readonly Simulation _sim;
    private readonly List<IssuedOrder> _issued = new();
    private readonly List<IssuedOrder> _queued = new();
    private readonly List<(long Tick, Order Order, int SentEvent)> _inTransit = new();
    private readonly bool[] _planBUsed;
    private readonly SimRandom _rng;

    /// <summary>Every order given so far, in order: pass these to a new simulation to replay the night.</summary>
    public IReadOnlyList<IssuedOrder> Issued => _issued;
    public bool CalledOff { get; private set; }
    public bool PlanBUsed(int i) => _planBUsed[i];

    public OrderSystem(Simulation sim, IReadOnlyList<IssuedOrder>? replay)
    {
        _sim = sim;
        _planBUsed = new bool[sim.Objectives?.Plan.Contingencies.Count ?? 0];
        _rng = sim.Random.Fork("orders");
        if (replay != null) _queued.AddRange(replay);
    }

    /// <summary>The crew member manning the radio post, if any. With a radio post, orders arrive quickly.</summary>
    public Agent? RadioPost => _sim.Security.RadioPost();

    public int DelayTicks => RadioPost != null ? RadioDelayTicks : SlowDelayTicks;

    public string ChannelText => RadioPost is { } r
        ? $"Radio via {r.Name}: orders arrive in about {RadioDelayTicks / SimClock.TicksPerSecond} s"
        : $"No radio post: orders travel by word of mouth (about {SlowDelayTicks / SimClock.TicksPerSecond} s)";

    /// <summary>Give an order now (it is sent at the start of the next tick).</summary>
    public void Issue(Order order) => _queued.Add(new IssuedOrder(_sim.Clock.Tick, order));

    internal void BeginTick()
    {
        long now = _sim.Clock.Tick;
        for (int i = 0; i < _queued.Count; i++)
        {
            if (_queued[i].Tick > now) continue;
            var o = _queued[i];
            _queued.RemoveAt(i--);
            _issued.Add(o with { Tick = now });
            Send(o.Order, "your order", null);
        }
        CheckPlanB(now);
        for (int i = 0; i < _inTransit.Count; i++)
        {
            if (_inTransit[i].Tick > now) continue;
            var (_, order, sent) = _inTransit[i];
            _inTransit.RemoveAt(i--);
            foreach (var crew in Targets(order)) Deliver(order, crew, sent);
        }
    }

    private IEnumerable<Agent> Targets(Order o) =>
        _sim.Agents.Where(a => a.Role == AgentRole.Crew && (o.Crew is null || a.Name == o.Crew));

    private void Send(Order order, string cause, int? causedBy)
    {
        long now = _sim.Clock.Tick;
        if (order.Kind == OrderKind.PlanB)
        {
            ActivatePlanB(order.PlanB, "on your order", null);
            return;
        }
        if (order.Kind == OrderKind.CallOff) CalledOff = true;
        string who = order.Crew ?? "everyone";
        string how = RadioPost is { } r ? $"over the radio via {r.Name}" : "by word of mouth";
        var e = _sim.Log.Add(now, EventKind.OrderSent, -1, $"You tell {who} to {Describe(order)} ({how})", cause, causedBy);
        _inTransit.Add((now + DelayTicks, order, e.Id));
    }

    public string Describe(Order o) => o.Kind switch
    {
        OrderKind.Wait => o.Seconds > 0 ? $"lie low for {o.Seconds} s" : "wait",
        OrderKind.Continue => "carry on",
        OrderKind.Skip => "skip what they are doing",
        OrderKind.DoNext => $"do “{_sim.Objectives?.Def(o.Objective!).Title}” next",
        OrderKind.CallOff => "call it off and get out",
        _ => "use plan B",
    };

    private void Deliver(Order order, Agent crew, int sent)
    {
        long now = _sim.Clock.Tick;
        if (!crew.IsActive || crew.Behaviour is not PlanBehaviour pb)
        {
            if (order.Crew != null)
                _sim.Log.Add(now, EventKind.OrderRefused, crew.Id, $"The message does not reach {crew.Name}", "no longer on the job", sent);
            return;
        }
        var t = crew.Traits;
        int refuse = order.Kind switch
        {
            OrderKind.Wait => Math.Clamp(t.Daring * 8 - t.Loyalty * 5 - 10, 0, 40),
            OrderKind.Continue when pb.IsLyingLow => Math.Clamp((10 - t.Daring) * 8 - t.Loyalty * 3 - t.Composure * 2, 0, 40),
            _ => 0,
        };
        if (refuse > 0 && _rng.Range(0, 100) < refuse)
        {
            string why = order.Kind == OrderKind.Wait ? $"daring {t.Daring}" : $"nerve {t.Composure}";
            _sim.Log.Add(now, EventKind.OrderRefused, crew.Id,
                $"{crew.Name} does not follow the order to {Describe(order)} ({why})", "in character", sent);
            return;
        }
        var ack = _sim.Log.Add(now, EventKind.OrderReceived, crew.Id, $"{crew.Name}: “Understood, I'll {Describe(order)}.”", "your order", sent);
        switch (order.Kind)
        {
            case OrderKind.Wait: pb.OrderWait(_sim, crew, order.Seconds, ack.Id); break;
            case OrderKind.Continue: pb.OrderContinue(_sim, crew, ack.Id); break;
            case OrderKind.Skip: pb.OrderSkip(_sim, crew, ack.Id); break;
            case OrderKind.DoNext: pb.OrderDoNext(_sim, crew, order.Objective!, ack.Id); break;
            case OrderKind.CallOff: pb.OrderLeave(_sim, crew, ack.Id); break;
        }
    }

    // ---------- Plan B ----------

    private void CheckPlanB(long now)
    {
        var t = _sim.Objectives;
        if (t is null) return;
        var cards = t.Plan.Contingencies;
        for (int i = 0; i < cards.Count; i++)
        {
            if (_planBUsed[i]) continue;
            var c = cards[i];
            bool fire = c.Trigger switch
            {
                TriggerKind.ClubAlarmed => _sim.Security.Alert == AlertLevel.Alarmed,
                TriggerKind.CrewCaught => _sim.Agents.Any(a => a.Role == AgentRole.Crew && a.Condition == AgentCondition.Detained && (c.Crew is null || a.Name == c.Crew)),
                TriggerKind.NotDoneBy => _sim.Clock.SecondOfDayAt(now) >= c.AtSecondOfDay && !t.IsDone(c.Objective!),
                _ => false,
            };
            if (fire) ActivatePlanB(i, "its condition was met", null);
        }
    }

    private void ActivatePlanB(int index, string cause, int? causedBy)
    {
        var t = _sim.Objectives;
        if (t is null || index < 0 || index >= _planBUsed.Length || _planBUsed[index]) return;
        _planBUsed[index] = true;
        var c = t.Plan.Contingencies[index];
        var e = _sim.Log.Add(_sim.Clock.Tick, EventKind.PlanB, -1, "Plan B: " + c.Describe(id => t.Def(id).Title, _sim.Clock), cause, causedBy);
        switch (c.Response)
        {
            case ResponseKind.CallOff:
                CalledOff = true;
                Send(new Order(OrderKind.CallOff), "plan B", e.Id);
                break;
            case ResponseKind.EveryoneLiesLow:
                Send(new Order(OrderKind.Wait, Seconds: 60), "plan B", e.Id);
                break;
            case ResponseKind.Reassign:
                var obj = c.ReassignObjective!;
                if (t.IsDone(obj)) break;
                t.Plan.Assign(obj, c.ReassignTo);
                if (t.IsDropped(obj)) t.Undrop(obj);
                Send(new Order(OrderKind.DoNext, c.ReassignTo, obj), "plan B", e.Id);
                break;
        }
    }

    public void AddToHash(ref StableHash h)
    {
        h.Add(_issued.Count);
        h.Add(_inTransit.Count);
        h.Add(CalledOff);
        foreach (var u in _planBUsed) h.Add(u);
    }
}
