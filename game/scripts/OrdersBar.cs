using Godot;
using Planner.Sim;
using Planner.Sim.Agents;
using Planner.Sim.Planning;

namespace ThePlanner;

/// <summary>
/// The player's orders during the mission (vision §11, decision D4): choose who, then a high-level order.
/// Orders travel through the channel (radio via the lookout, or slowly by word of mouth) and the crew follow them
/// in character. The bar shows how orders will travel right now.
/// </summary>
public partial class OrdersBar : PanelContainer
{
    private SimHost _host = null!;
    private Label _channel = null!;
    private OptionButton _who = null!;
    private OptionButton _next = null!;
    private OptionButton _planB = null!;
    private List<string> _nextIds = new();
    private List<int> _planBIndexes = new();
    private string _key = "";

    public void Init(SimHost host)
    {
        _host = host;
        AddThemeStyleboxOverride("panel", UiKit.Box(Palette.Panel, Palette.PanelBorder, 1, 6, 12, 8));
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 6);
        AddChild(col);

        var head = new HBoxContainer();
        head.AddThemeConstantOverride("separation", 12);
        head.AddChild(UiKit.Text("ORDERS", 14, Palette.Mustard));
        _channel = UiKit.Text("", 13, Palette.Cream.Darkened(0.2f));
        head.AddChild(_channel);
        col.AddChild(head);

        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 6);
        col.AddChild(row);
        row.AddChild(UiKit.Text("To:", 14, Palette.Cream));
        _who = UiKit.Choice(Names(), 0, _ => { });
        row.AddChild(_who);
        row.AddChild(UiKit.Button("Wait", () => Issue(new Order(OrderKind.Wait, Who()))));
        row.AddChild(UiKit.Button("Carry on", () => Issue(new Order(OrderKind.Continue, Who()))));
        row.AddChild(UiKit.Button("Skip this task", () => { if (Who() != null) Issue(new Order(OrderKind.Skip, Who())); }));
        _next = UiKit.Choice(["Do next…"], 0, i =>
        {
            if (i > 0 && Who() is { } w) Issue(new Order(OrderKind.DoNext, w, _nextIds[i - 1]));
            _next.Selected = 0;
        });
        row.AddChild(_next);
        _planB = UiKit.Choice(["Plan B…"], 0, i =>
        {
            if (i > 0) Issue(new Order(OrderKind.PlanB, PlanB: _planBIndexes[i - 1]));
            _planB.Selected = 0;
        });
        row.AddChild(_planB);
        row.AddChild(UiKit.Button("Call it off", () => Issue(new Order(OrderKind.CallOff)), 15, new Color("6b2a1c")));
    }

    private List<string> Names()
    {
        var list = new List<string> { "Everyone" };
        list.AddRange(_host.Sim.Agents.Where(a => a.Role == AgentRole.Crew).Select(a => a.Name));
        return list;
    }

    private string? Who() => _who.Selected <= 0 ? null : _who.GetItemText(_who.Selected);

    private void Issue(Order order)
    {
        if (_host.Sim.Outcome != MissionOutcome.InProgress) return;
        _host.Sim.Orders.Issue(order);
    }

    public void Refresh()
    {
        var sim = _host.Sim;
        _channel.Text = sim.Orders.ChannelText + (_host.Paused ? " · paused: orders go out when the clock runs" : "");
        if (sim.Objectives is not { } t) return;
        string key = string.Join(",", t.Objectives.Select(o => (int)t.StateOf(o.Id))) + "|" +
                     string.Join(",", Enumerable.Range(0, t.Plan.Contingencies.Count).Select(i => sim.Orders.PlanBUsed(i)));
        if (key == _key) return;
        _key = key;

        _next.Clear();
        _next.AddItem("Do next…");
        _nextIds = t.Plan.Order.Where(id => t.StateOf(id) is ObjectiveState.Waiting or ObjectiveState.Ready or ObjectiveState.NotInPlan).ToList();
        foreach (var id in _nextIds) _next.AddItem(t.Def(id).Title);
        _next.Selected = 0;

        _planB.Clear();
        _planB.AddItem(t.Plan.Contingencies.Count == 0 ? "No plan B" : "Plan B…");
        _planBIndexes = Enumerable.Range(0, t.Plan.Contingencies.Count).Where(i => !sim.Orders.PlanBUsed(i)).ToList();
        foreach (var i in _planBIndexes) _planB.AddItem(t.Plan.Contingencies[i].Describe(id => t.Def(id).Title, sim.Clock));
        _planB.Selected = 0;
    }
}
