namespace Planner.Sim.Core;

/// <summary>The mission clock. The simulation always advances in whole ticks of fixed length.</summary>
public sealed class SimClock
{
    public const int TicksPerSecond = 10;

    /// <summary>Game time of day at tick 0, in seconds after midnight (e.g. 21:00 = 75600).</summary>
    public int StartSecondOfDay { get; }

    public long Tick { get; private set; }

    public SimClock(int startSecondOfDay) => StartSecondOfDay = startSecondOfDay;

    public void Advance() => Tick++;

    public static int SecondsToTicks(double seconds) => (int)Math.Round(seconds * TicksPerSecond);

    public int SecondOfDayAt(long tick) => (int)((StartSecondOfDay + tick / TicksPerSecond) % 86400);

    /// <summary>"21:14" style clock text for a tick.</summary>
    public string TimeText(long tick)
    {
        int s = SecondOfDayAt(tick);
        return $"{s / 3600:00}:{s / 60 % 60:00}";
    }

    /// <summary>"21:14:05" style clock text for a tick.</summary>
    public string TimeTextWithSeconds(long tick)
    {
        int s = SecondOfDayAt(tick);
        return $"{s / 3600:00}:{s / 60 % 60:00}:{s % 60:00}";
    }

    public static int ParseTimeOfDay(string hhmm)
    {
        var parts = hhmm.Split(':');
        return int.Parse(parts[0]) * 3600 + int.Parse(parts[1]) * 60;
    }
}
