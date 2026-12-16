using Planner.Sim.Agents;
using Planner.Sim.Core;
using Planner.Sim.Planning;

namespace Planner.Sim.Tests;

/// <summary>WP-5: the player's orders during the mission and plan B cards (vision §11, decision D4).</summary>
public static class OrdersTests
{
    private static readonly MissionDefinition Mission = MissionLibrary.LoadMission("marina-club");
    private static Plan Basic() => PlanValidator.AutoAssign(Mission);
    private static int S(string hhmmss) { var p = hhmmss.Split(':'); return int.Parse(p[0]) * 3600 + int.Parse(p[1]) * 60 + (p.Length > 2 ? int.Parse(p[2]) : 0); }

    private static void RunUntil(Simulation sim, Func<Simulation, bool> condition, int maxTicks = 6000)
    {
        for (int i = 0; i < maxTicks && !condition(sim); i++) sim.Step();
        Assert.True(condition(sim), "condition reached");
    }

    [Test]
    public static void WaitHoldsTheWorkAndCarryOnResumesIt()
    {
        var sim = new Simulation(Mission, 4, Basic(), SimOptions.LogicOnly);
        var dutch = sim.FindAgent("Dutch")!;
        var t = sim.Objectives!;
        RunUntil(sim, s => t.IsStarted("open_office_door"));
        sim.Orders.Issue(new Order(OrderKind.Wait, "Dutch"));
        sim.Run(600);
        Assert.True(!t.IsDone("open_office_door"), "the lock work is on hold");
        Assert.True(dutch.Behaviour is PlanBehaviour { IsHoldingOnOrder: true }, "Dutch is waiting as ordered");
        Assert.True(sim.Log.Events.Any(e => e.Kind == EventKind.OrderReceived && e.Text.StartsWith("Dutch")), "Dutch acknowledged");
        sim.Orders.Issue(new Order(OrderKind.Continue, "Dutch"));
        RunUntil(sim, s => t.IsDone("open_office_door"));
        Assert.Equal(MissionOutcome.Success, sim.RunToEnd(PlanValidator.MaxTicks), "the job still succeeds after the hold");
    }

    [Test]
    public static void OrdersTravelFastByRadioAndSlowlyWithout()
    {
        var withRadio = new Simulation(Mission, 4, Basic(), SimOptions.LogicOnly);
        RunUntil(withRadio, s => s.Orders.RadioPost != null);
        withRadio.Orders.Issue(new Order(OrderKind.Wait, "Rosa", Seconds: 5));
        withRadio.Run(300);
        var sent = withRadio.Log.Events.First(e => e.Kind == EventKind.OrderSent);
        var got = withRadio.Log.Events.First(e => e.Kind == EventKind.OrderReceived);
        Assert.Equal((long)OrderSystem.RadioDelayTicks, got.Tick - sent.Tick, "radio delay");
        Assert.True(sent.Text.Contains("over the radio via Teddy"), "the channel is named");

        var plan = Basic();
        plan.Assign("watch_terrace", null);
        var noRadio = new Simulation(Mission, 4, plan, SimOptions.LogicOnly);
        noRadio.Run(100);
        Assert.True(noRadio.Orders.RadioPost == null, "no radio post without a lookout");
        noRadio.Orders.Issue(new Order(OrderKind.Wait, "Rosa", Seconds: 5));
        noRadio.Run(400);
        var sent2 = noRadio.Log.Events.First(e => e.Kind == EventKind.OrderSent);
        var got2 = noRadio.Log.Events.First(e => e.Kind is EventKind.OrderReceived or EventKind.OrderRefused);
        Assert.Equal((long)OrderSystem.SlowDelayTicks, got2.Tick - sent2.Tick, "word-of-mouth delay");
        Assert.True(noRadio.Orders.ChannelText.Contains("word of mouth"), "channel text explains");
    }

    [Test]
    public static void CrewFollowOrdersInCharacter()
    {
        int louRefused = 0, teddyRefused = 0, n = 200;
        for (ulong s = 0; s < (ulong)n; s++)
        {
            var sim = new Simulation(Mission, s, Basic(), SimOptions.LogicOnly);
            sim.Run(400);
            sim.Orders.Issue(new Order(OrderKind.Wait, "Lou", Seconds: 10));
            sim.Orders.Issue(new Order(OrderKind.Wait, "Teddy", Seconds: 10));
            sim.Run(300);
            louRefused += sim.Log.Events.Count(e => e.Kind == EventKind.OrderRefused && e.Text.StartsWith("Lou"));
            teddyRefused += sim.Log.Events.Count(e => e.Kind == EventKind.OrderRefused && e.Text.StartsWith("Teddy"));
        }
        Program.Notes.Add($"Order to wait over {n} nights: daring Lou ignored it {louRefused} times, cautious Teddy {teddyRefused} times");
        Assert.True(louRefused is > 10 and < 70, "daring Lou sometimes ignores an order to wait");
        Assert.Equal(0, teddyRefused, "cautious, loyal Teddy always waits");
    }

    [Test]
    public static void SkippingAnEssentialStepIsExplained()
    {
        var sim = new Simulation(Mission, 4, Basic(), SimOptions.LogicOnly);
        RunUntil(sim, s => s.Objectives!.IsStarted("open_office_door"));
        sim.Orders.Issue(new Order(OrderKind.Skip, "Dutch"));
        var outcome = sim.RunToEnd(PlanValidator.MaxTicks);
        Assert.True(sim.Log.Events.Any(e => e.Kind == EventKind.ObjectiveDropped && e.Text.Contains("Open the office door") && e.Text.Contains("skipped it on your order")), "the skip is logged");
        Assert.True(outcome is MissionOutcome.Stalled or MissionOutcome.Failed, "without the office door the ledger cannot be taken");
    }

    [Test]
    public static void DoNextChangesWhatTheCrewMemberDoes()
    {
        var plan = Basic();
        plan.Assign("signal_boat", "Lou");
        var sim = new Simulation(Mission, 4, plan, SimOptions.LogicOnly);
        sim.Run(20);
        sim.Orders.Issue(new Order(OrderKind.DoNext, "Lou", "signal_boat"));
        sim.RunToEnd(PlanValidator.MaxTicks);
        var t = sim.Objectives!;
        Assert.True(t.IsDone("signal_boat") && t.StartedTick("signal_boat") <= t.StartedTick("bring_boat"), "Lou signals first, as ordered");
    }

    [Test]
    public static void CallingItOffGetsEveryoneOut()
    {
        var sim = new Simulation(Mission, 4, Basic());
        sim.Run(900);
        sim.Orders.Issue(new Order(OrderKind.CallOff));
        var outcome = sim.RunToEnd(PlanValidator.MaxTicks);
        Assert.True(outcome is MissionOutcome.Aborted or MissionOutcome.Success, "called off (or finished just in time)");
        if (outcome == MissionOutcome.Aborted)
        {
            Assert.True(sim.OutcomeText.Contains("got away"), sim.OutcomeText);
            Assert.True(sim.Agents.Where(a => a.Role == AgentRole.Crew).All(a => !a.IsActive), "everyone has left or been caught");
            Assert.True(sim.Log.Events.Any(e => e.Kind == EventKind.GotAway && e.Text.Contains("on the boat")), "Lou leaves on the boat");
        }
    }

    [Test]
    public static void PlanBCallsItOffWhenTheClubIsAlarmed()
    {
        int fired = 0, aborted = 0;
        for (ulong s = 0; s < 60; s++)
        {
            var plan = Basic();
            plan.Assign("distract_bartender", null);
            plan.Assign("watch_terrace", null);
            plan.Contingencies.Add(new Contingency(TriggerKind.ClubAlarmed, null, null, null, ResponseKind.CallOff));
            var sim = new Simulation(Mission, s, plan);
            var outcome = sim.RunToEnd(PlanValidator.MaxTicks);
            var planB = sim.Log.Events.FirstOrDefault(e => e.Kind == EventKind.PlanB);
            if (planB is null) continue;
            fired++;
            Assert.True(planB.Text.Contains("If the club becomes alarmed"), planB.Text);
            Assert.True(sim.Log.Events.Any(e => e.Kind == EventKind.OrderSent && e.CausedBy == planB.Id), "plan B sends the order");
            if (outcome == MissionOutcome.Aborted) aborted++;
        }
        Program.Notes.Add($"Plan B 'if alarmed, call it off' on 60 careless nights: fired {fired} times, {aborted} ended as called off");
        Assert.True(fired > 10 && aborted > 5, "plan B fires and gets the crew out");
    }

    [Test]
    public static void PlanBCanHandWorkToSomeoneElse()
    {
        var plan = Basic();
        plan.Contingencies.Add(new Contingency(TriggerKind.NotDoneBy, null, "signal_boat", S("21:00:05"), ResponseKind.Reassign, "signal_boat", "Lou"));
        var sim = new Simulation(Mission, 4, plan, SimOptions.LogicOnly);
        sim.RunToEnd(PlanValidator.MaxTicks);
        Assert.Equal("Lou", sim.Objectives!.Plan.AssigneeOf("signal_boat"), "the signal is now Lou's job");
        Assert.True(sim.Log.Events.Any(e => e.Kind == EventKind.PlanB && e.Text.Contains("Lou takes over")), "logged in plain words");
    }

    [Test]
    public static void TooEarlyPlanBDeadlineIsFlagged()
    {
        var plan = Basic();
        plan.Contingencies.Add(new Contingency(TriggerKind.NotDoneBy, null, "take_ledger", S("21:01"), ResponseKind.CallOff));
        var check = PlanValidator.Check(Mission, plan, 1);
        Assert.True(!check.Ready && check.Issues.Any(i => i.Text.Contains("calls the job off even if nothing goes wrong")), "explained");
    }

    [Test]
    public static void WatchAgainReplaysOrdersExactly()
    {
        var first = new Simulation(Mission, 33, Basic());
        var sums = new List<ulong>();
        first.Stepped += s => sums.Add(s.Checksum());
        first.Run(500);
        first.Orders.Issue(new Order(OrderKind.Wait, "Dutch", Seconds: 15));
        first.Run(400);
        first.Orders.Issue(new Order(OrderKind.DoNext, "Teddy", "signal_boat"));
        first.Run(2000);

        var replay = new Simulation(Mission, 33, Basic(), replayOrders: first.Orders.Issued);
        var again = new List<ulong>();
        replay.Stepped += s => again.Add(s.Checksum());
        replay.Run(2900);
        for (int i = 0; i < sums.Count; i++) Assert.Equal(sums[i], again[i], $"tick {i + 1}");
    }
}
