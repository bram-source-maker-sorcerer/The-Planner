using Planner.Sim.Core;

namespace Planner.Sim.Planning;

public enum TriggerKind
{
    /// <summary>The club becomes Alarmed.</summary>
    ClubAlarmed,
    /// <summary>A crew member (or anyone, when no name is given) is caught.</summary>
    CrewCaught,
    /// <summary>An objective is not done by a given time.</summary>
    NotDoneBy,
}

public enum ResponseKind
{
    /// <summary>Call the job off: everyone heads for the boat or the car park.</summary>
    CallOff,
    /// <summary>Everyone lies low for a minute, then carries on.</summary>
    EveryoneLiesLow,
    /// <summary>Give an objective to another crew member (and tell them to do it next).</summary>
    Reassign,
}

/// <summary>
/// A plan B card: "if this happens, then do that" (vision §7 advanced planning, §11 "activate an alternative plan").
/// Prepared on the planning screen; it fires by itself when its condition is met, or when the player orders it.
/// Each card is used at most once.
/// </summary>
public sealed record Contingency(
    TriggerKind Trigger,
    string? Crew,
    string? Objective,
    int? AtSecondOfDay,
    ResponseKind Response,
    string? ReassignObjective = null,
    string? ReassignTo = null)
{
    public string Describe(Func<string, string> title, SimClock clock)
    {
        string when = Trigger switch
        {
            TriggerKind.ClubAlarmed => "If the club becomes alarmed",
            TriggerKind.CrewCaught => Crew is null ? "If anyone is caught" : $"If {Crew} is caught",
            _ => $"If “{title(Objective!)}” is not done by {Time(clock)}",
        };
        string then = Response switch
        {
            ResponseKind.CallOff => "call it off: everyone gets out",
            ResponseKind.EveryoneLiesLow => "everyone lies low for a minute",
            _ => $"{ReassignTo} takes over “{title(ReassignObjective!)}”",
        };
        return $"{when}, {then}.";
    }

    private string Time(SimClock clock)
    {
        int s = AtSecondOfDay ?? 0;
        return $"{s / 3600:00}:{s / 60 % 60:00}";
    }

    public void AddToHash(ref StableHash h)
    {
        h.Add((int)Trigger);
        h.Add(Crew ?? "");
        h.Add(Objective ?? "");
        h.Add(AtSecondOfDay ?? -1);
        h.Add((int)Response);
        h.Add(ReassignObjective ?? "");
        h.Add(ReassignTo ?? "");
    }
}
