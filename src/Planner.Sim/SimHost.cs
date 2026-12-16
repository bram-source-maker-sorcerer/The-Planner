using Planner.Sim.Core;

namespace Planner.Sim;

/// <summary>
/// Turns real time into simulation ticks: pause and speed (1×, 2×, 4×). Speed only changes how many
/// ticks run per real second, never what happens in a tick, so a mission plays out identically at any speed.
/// Pause and speed are viewing controls, not decisions, so they are not written to the mission's event log.
/// </summary>
public sealed class SimHost
{
    public static readonly int[] Speeds = [1, 2, 4];

    /// <summary>Upper bound on ticks per frame so a slow frame never causes a long freeze.</summary>
    public const int MaxTicksPerFrame = 20;

    private double _accumulator;

    public Simulation Sim { get; }
    public bool Paused { get; private set; }
    public int Speed { get; private set; } = 1;

    /// <summary>How far (0..1) real time has progressed toward the next tick; used to draw movement smoothly.</summary>
    public double Alpha => Math.Clamp(_accumulator * SimClock.TicksPerSecond, 0, 1);

    public SimHost(Simulation sim) => Sim = sim;

    public void SetPaused(bool paused)
    {
        if (paused == Paused) return;
        Paused = paused;
    }

    public void TogglePause() => SetPaused(!Paused);

    public void SetSpeed(int speed)
    {
        if (!Speeds.Contains(speed)) throw new ArgumentOutOfRangeException(nameof(speed));
        if (speed == Speed) return;
        Speed = speed;
    }

    /// <summary>Feed real elapsed seconds; returns how many ticks were simulated.</summary>
    public int Advance(double realSeconds)
    {
        if (Paused || realSeconds <= 0) return 0;
        _accumulator += realSeconds * Speed;
        double tickLength = 1.0 / SimClock.TicksPerSecond;
        int ran = 0;
        while (_accumulator >= tickLength && ran < MaxTicksPerFrame)
        {
            Sim.Step();
            _accumulator -= tickLength;
            ran++;
        }
        if (ran == MaxTicksPerFrame && _accumulator > tickLength) _accumulator = tickLength * 0.999;
        return ran;
    }
}
