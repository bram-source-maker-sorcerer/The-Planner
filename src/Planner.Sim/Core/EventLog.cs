namespace Planner.Sim.Core;

/// <summary>Kinds of events the simulation records. The after-action report is built only from these.</summary>
public enum EventKind
{
    MissionStarted,
    Departed,
    Arrived,
    Waiting,
    NoRoute,
    ObjectiveReady,
    ObjectiveStarted,
    ObjectiveCompleted,
    DoorOpened,
    PlanStalled,
    MissionComplete,
    Complication,
    Noticed,
    Spotted,
    AlertChanged,
    Warning,
    Decision,
    Detained,
    SlippedAway,
    ObjectiveDropped,
    Distracted,
    OrderSent,
    OrderReceived,
    OrderRefused,
    PlanB,
    GotAway,
}

/// <summary>
/// One recorded fact: what happened, to whom, when, and why. <see cref="Cause"/> is a short plain-language
/// reason and <see cref="CausedBy"/> links to an earlier event, so a report can explain chains of events.
/// </summary>
public sealed record SimEvent(
    int Id,
    long Tick,
    EventKind Kind,
    int ActorId,
    string Text,
    string Cause,
    int? CausedBy = null,
    string? Place = null);

/// <summary>Append-only log of everything meaningful that happens in a mission.</summary>
public sealed class EventLog
{
    private readonly List<SimEvent> _events = new();

    public IReadOnlyList<SimEvent> Events => _events;

    public int Count => _events.Count;

    public SimEvent Add(long tick, EventKind kind, int actorId, string text, string cause, int? causedBy = null, string? place = null)
    {
        if (causedBy is int c && (c < 0 || c >= _events.Count))
            throw new ArgumentOutOfRangeException(nameof(causedBy), "An event can only be caused by an earlier event.");
        var e = new SimEvent(_events.Count, tick, kind, actorId, text, cause, causedBy, place);
        _events.Add(e);
        return e;
    }

    public void AddToHash(ref StableHash h)
    {
        h.Add(_events.Count);
        foreach (var e in _events)
        {
            h.Add(e.Tick);
            h.Add((int)e.Kind);
            h.Add(e.ActorId);
            h.Add(e.Text);
        }
    }
}
