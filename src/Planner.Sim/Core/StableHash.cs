namespace Planner.Sim.Core;

/// <summary>FNV-1a 64-bit hashing. Unlike string.GetHashCode it gives the same value on every run and machine.</summary>
public struct StableHash
{
    private const ulong Offset = 14695981039346656037UL;
    private const ulong Prime = 1099511628211UL;

    private ulong _value;

    public static StableHash Create() => new() { _value = Offset };

    public ulong Value => _value;

    public void Add(byte b)
    {
        _value ^= b;
        _value *= Prime;
    }

    public void Add(long v)
    {
        for (int i = 0; i < 8; i++) Add((byte)(v >> (i * 8)));
    }

    public void Add(int v) => Add((long)v);

    public void Add(ulong v) => Add(unchecked((long)v));

    public void Add(bool v) => Add((byte)(v ? 1 : 0));

    public void Add(string s)
    {
        Add(s.Length);
        foreach (char c in s) { Add((byte)c); Add((byte)(c >> 8)); }
    }

    public static ulong Of(string s)
    {
        var h = Create();
        h.Add(s);
        return h.Value;
    }
}
