namespace Planner.Sim.Core;

/// <summary>
/// Seeded random numbers (PCG32). The same seed always produces the same sequence, on every machine.
/// Each purpose gets its own stream via <see cref="Fork"/>, so adding a new random roll in one system
/// never shifts the rolls of another system.
/// </summary>
public sealed class SimRandom
{
    private const ulong Multiplier = 6364136223846793005UL;

    private ulong _state;
    private readonly ulong _inc;

    public ulong Seed { get; }

    public SimRandom(ulong seed, ulong stream = 0x5851F42D4C957F2DUL)
    {
        Seed = seed;
        _inc = (stream << 1) | 1UL;
        _state = 0;
        NextUInt();
        _state += SplitMix(seed);
        NextUInt();
    }

    /// <summary>A new independent stream derived from this generator's seed and a stable key.</summary>
    public SimRandom Fork(string key) => new(SplitMix(Seed ^ StableHash.Of(key)), StableHash.Of("stream:" + key));

    public uint NextUInt()
    {
        ulong old = _state;
        _state = unchecked(old * Multiplier + _inc);
        uint xorShifted = (uint)(((old >> 18) ^ old) >> 27);
        int rot = (int)(old >> 59);
        return (xorShifted >> rot) | (xorShifted << ((-rot) & 31));
    }

    /// <summary>Integer in [minInclusive, maxExclusive).</summary>
    public int Range(int minInclusive, int maxExclusive)
    {
        if (maxExclusive <= minInclusive) return minInclusive;
        uint span = (uint)(maxExclusive - minInclusive);
        return minInclusive + (int)(((ulong)NextUInt() * span) >> 32);
    }

    /// <summary>True with the given chance in percent (0..100).</summary>
    public bool Chance(int percent) => Range(0, 100) < percent;

    public void AddToHash(ref StableHash h)
    {
        h.Add(_state);
        h.Add(_inc);
    }

    private static ulong SplitMix(ulong x)
    {
        unchecked
        {
            x += 0x9E3779B97F4A7C15UL;
            x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
            x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
            return x ^ (x >> 31);
        }
    }
}
