using Planner.Sim.Core;

namespace Planner.Sim.Planning;

/// <summary>
/// The player's plan: who does what, in which priority order, what waits for what, and optional start times.
/// Only the mission's objectives can be planned; the plan never contains movement instructions (vision §7, §10).
/// </summary>
public sealed class Plan
{
    private readonly Dictionary<string, string> _assignee = new();
    private readonly Dictionary<string, List<string>> _waitsFor = new();
    private readonly Dictionary<string, int> _notBefore = new();

    public const int MaxContingencies = 3;

    /// <summary>Plan B cards, in the order the player made them.</summary>
    public List<Contingency> Contingencies { get; } = new();

    /// <summary>Priority order of all objectives. A crew member works through their objectives in this order.</summary>
    public List<string> Order { get; } = new();

    public Plan(IEnumerable<string> objectiveIds) => Order.AddRange(objectiveIds);

    public Plan Clone()
    {
        var p = new Plan(Order);
        foreach (var (k, v) in _assignee) p._assignee[k] = v;
        foreach (var (k, v) in _waitsFor) p._waitsFor[k] = new List<string>(v);
        foreach (var (k, v) in _notBefore) p._notBefore[k] = v;
        p.Contingencies.AddRange(Contingencies);
        return p;
    }

    public string? AssigneeOf(string objectiveId) => _assignee.TryGetValue(objectiveId, out var a) ? a : null;

    public void Assign(string objectiveId, string? crewName)
    {
        if (crewName is null) _assignee.Remove(objectiveId);
        else _assignee[objectiveId] = crewName;
    }

    /// <summary>Dependencies the player added ("B waits for A"). Mission-defined ones live on the objective itself.</summary>
    public IReadOnlyList<string> WaitsFor(string objectiveId) =>
        _waitsFor.TryGetValue(objectiveId, out var l) ? l : [];

    public void AddWait(string objectiveId, string waitsForId)
    {
        if (objectiveId == waitsForId) return;
        if (!_waitsFor.TryGetValue(objectiveId, out var l)) _waitsFor[objectiveId] = l = new List<string>();
        if (!l.Contains(waitsForId)) l.Add(waitsForId);
    }

    public void RemoveWait(string objectiveId, string waitsForId)
    {
        if (_waitsFor.TryGetValue(objectiveId, out var l)) l.Remove(waitsForId);
    }

    /// <summary>Optional earliest start, as seconds after midnight (e.g. 21:30 = 77400).</summary>
    public int? NotBefore(string objectiveId) => _notBefore.TryGetValue(objectiveId, out var t) ? t : null;

    public void SetNotBefore(string objectiveId, int? secondOfDay)
    {
        if (secondOfDay is null) _notBefore.Remove(objectiveId);
        else _notBefore[objectiveId] = secondOfDay.Value;
    }

    public void MoveInOrder(string objectiveId, int delta)
    {
        int i = Order.IndexOf(objectiveId);
        int j = Math.Clamp(i + delta, 0, Order.Count - 1);
        if (i < 0 || i == j) return;
        Order.RemoveAt(i);
        Order.Insert(j, objectiveId);
    }

    public bool IsAssigned(string objectiveId) => _assignee.ContainsKey(objectiveId);

    public void AddToHash(ref StableHash h)
    {
        foreach (var id in Order)
        {
            h.Add(id);
            h.Add(AssigneeOf(id) ?? "");
            h.Add(NotBefore(id) ?? -1);
            foreach (var w in WaitsFor(id)) h.Add(w);
        }
        foreach (var c in Contingencies) c.AddToHash(ref h);
    }
}
