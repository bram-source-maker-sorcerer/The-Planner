using Planner.Sim.Agents;
using Planner.Sim.World;

namespace Planner.Sim.Planning;

/// <summary>
/// A skill an objective asks for. Hard requirements cannot be done without the skill (an abstract lock tier);
/// soft requirements can, but a weaker crew member takes longer.
/// </summary>
public sealed record Requirement(string Trait, int Min, bool Hard)
{
    public int ValueOf(Traits t) => Trait.ToLowerInvariant() switch
    {
        "composure" => t.Composure,
        "social" => t.Social,
        "locks" => t.Locks,
        "awareness" => t.Awareness,
        "daring" => t.Daring,
        "loyalty" => t.Loyalty,
        _ => throw new FormatException($"Unknown trait '{Trait}'."),
    };

    public bool IsMetBy(Traits t) => ValueOf(t) >= Min;

    public string Label => $"{char.ToUpperInvariant(Trait[0])}{Trait[1..]} {Min}";
}

/// <summary>
/// A lasting effect of an objective on the world. "distract": the target stops watching while the work is under
/// way and for <c>Seconds</c> afterwards. "lookout": once done, the crew member at the post warns the others
/// over the radio when the watchman approaches.
/// </summary>
public sealed record ObjectiveEffect(string Kind, string? Target, int Seconds);

/// <summary>One thing that can be done during a mission, defined by the mission data (not by the player).</summary>
public sealed record ObjectiveDef(
    string Id,
    string Title,
    string Description,
    string Point,
    int WorkTicks,
    Requirement? Requirement,
    GridPos? OpensDoor,
    IReadOnlyList<string> Requires,
    string? SameAssigneeAs,
    bool Primary,
    ObjectiveEffect? Effect = null)
{
    /// <summary>How long this crew member takes. Stronger skill is quicker, weaker skill slower (soft requirements only).</summary>
    public int WorkTicksFor(Traits t)
    {
        if (Requirement is null) return WorkTicks;
        int v = Requirement.ValueOf(t);
        return Math.Max(1, WorkTicks * (Requirement.Min + 5) / Math.Max(1, v + 5));
    }
}

public enum ObjectiveState
{
    NotInPlan,
    Waiting,
    Ready,
    Active,
    Done,
    Dropped,
}
