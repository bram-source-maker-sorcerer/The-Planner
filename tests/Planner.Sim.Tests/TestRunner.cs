using System.Diagnostics;
using System.Reflection;

namespace Planner.Sim.Tests;

/// <summary>Marks a public static method as a test.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class TestAttribute : Attribute;

public sealed class AssertionException(string message) : Exception(message);

public static class Assert
{
    public static void True(bool condition, string message)
    {
        if (!condition) throw new AssertionException(message);
    }

    public static void Equal<T>(T expected, T actual, string what)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new AssertionException($"{what}: expected {expected}, got {actual}");
    }
}

public static class Program
{
    /// <summary>Notes printed by tests (measurements) are collected for the package report.</summary>
    public static readonly List<string> Notes = new();

    public static int Main(string[] args)
    {
        string? filter = args.FirstOrDefault();
        var tests = typeof(Program).Assembly.GetTypes()
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Static))
            .Where(m => m.GetCustomAttribute<TestAttribute>() != null)
            .Where(m => filter == null || $"{m.DeclaringType!.Name}.{m.Name}".Contains(filter, StringComparison.OrdinalIgnoreCase))
            .OrderBy(m => m.DeclaringType!.Name).ThenBy(m => m.MetadataToken)
            .ToList();

        int passed = 0, failed = 0;
        var total = Stopwatch.StartNew();
        foreach (var m in tests)
        {
            string name = $"{m.DeclaringType!.Name}.{m.Name}";
            var sw = Stopwatch.StartNew();
            try
            {
                m.Invoke(null, null);
                passed++;
                Console.WriteLine($"PASS  {name} ({sw.ElapsedMilliseconds} ms)");
            }
            catch (TargetInvocationException e)
            {
                failed++;
                Console.WriteLine($"FAIL  {name}: {e.InnerException?.Message}");
                if (e.InnerException is not AssertionException) Console.WriteLine(e.InnerException);
            }
        }
        Console.WriteLine();
        foreach (var n in Notes) Console.WriteLine($"NOTE  {n}");
        Console.WriteLine($"{passed} passed, {failed} failed, {tests.Count} total in {total.ElapsedMilliseconds} ms");
        return failed == 0 ? 0 : 1;
    }
}
