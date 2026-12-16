using Planner.Sim.Core;

namespace Planner.Sim.Tests;

public static class CoreTests
{
    [Test]
    public static void SameSeedGivesSameNumbers()
    {
        var a = new SimRandom(1979);
        var b = new SimRandom(1979);
        for (int i = 0; i < 10_000; i++) Assert.Equal(a.NextUInt(), b.NextUInt(), $"roll {i}");
    }

    [Test]
    public static void DifferentSeedsGiveDifferentNumbers()
    {
        var a = new SimRandom(1);
        var b = new SimRandom(2);
        int same = 0;
        for (int i = 0; i < 1000; i++) if (a.NextUInt() == b.NextUInt()) same++;
        Assert.True(same < 3, $"{same} identical rolls between different seeds");
    }

    [Test]
    public static void ForkedStreamsDoNotDependOnOtherRolls()
    {
        var root1 = new SimRandom(7);
        var root2 = new SimRandom(7);
        for (int i = 0; i < 50; i++) root2.NextUInt(); // other systems rolling first must not matter
        var f1 = root1.Fork("guests");
        var f2 = root2.Fork("guests");
        for (int i = 0; i < 100; i++) Assert.Equal(f1.NextUInt(), f2.NextUInt(), $"fork roll {i}");
        var other = new SimRandom(7).Fork("patrols");
        Assert.True(new SimRandom(7).Fork("guests").NextUInt() != other.NextUInt(), "different keys give different streams");
    }

    [Test]
    public static void RangeStaysInBoundsAndCoversAllValues()
    {
        var r = new SimRandom(3);
        var seen = new int[6];
        for (int i = 0; i < 60_000; i++)
        {
            int v = r.Range(0, 6);
            Assert.True(v is >= 0 and < 6, $"value {v} out of range");
            seen[v]++;
        }
        foreach (int c in seen) Assert.True(c is > 9_000 and < 11_000, $"uneven distribution: {string.Join(",", seen)}");
    }

    [Test]
    public static void StableHashIsFixedAcrossRuns()
    {
        // Known value: if this ever changes, saved replays and seeds would no longer match.
        Assert.Equal(5881152219176637837UL, StableHash.Of("a"), "pinned hash of \"a\" (FNV-1a with length prefix)");
    }

    [Test]
    public static void ClockShowsGameTime()
    {
        var clock = new SimClock(SimClock.ParseTimeOfDay("21:00"));
        Assert.Equal("21:00", clock.TimeText(0), "start");
        Assert.Equal("21:01", clock.TimeText(600), "one minute = 600 ticks");
        Assert.Equal("21:14:05", clock.TimeTextWithSeconds(14 * 600 + 50), "seconds");
        Assert.Equal("00:00", new SimClock(SimClock.ParseTimeOfDay("23:59")).TimeText(600), "wraps at midnight");
    }

    [Test]
    public static void EventsCanOnlyBeCausedByEarlierEvents()
    {
        var log = new EventLog();
        var first = log.Add(0, EventKind.MissionStarted, -1, "start", "test");
        var second = log.Add(5, EventKind.Departed, 0, "go", "test", first.Id);
        Assert.Equal(first.Id, second.CausedBy, "link");
        bool threw = false;
        try { log.Add(6, EventKind.Arrived, 0, "bad", "test", 99); } catch (ArgumentOutOfRangeException) { threw = true; }
        Assert.True(threw, "a future cause is refused");
    }
}
