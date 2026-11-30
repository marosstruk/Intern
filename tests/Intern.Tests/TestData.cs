using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Intern.Internal;

namespace Intern.Tests;

internal static class TestData
{
    /// <summary>A fresh, non-literal instance, so reference identity is never shared by accident.</summary>
    public static string Fresh(string value) => new(value.AsSpan());

    public static string[] Distinct(int count, string prefix = "s") =>
        Array.ConvertAll(Range(count), i => $"{prefix}{i}");

    /// <summary>Strings whose fast hashes share their top <paramref name="bits"/> bits, so they collide in any table of up to 2^bits slots.</summary>
    public static List<string> FastHashCollisions(int count, int bits)
    {
        var result = new List<string>(count);
        int shift = 32 - bits;
        for (int i = 0; result.Count < count; i++)
        {
            string candidate = $"c{i}";
            if (StringHash.Fast(candidate) >> shift == 0)
            {
                result.Add(candidate);
            }
        }

        return result;
    }

    /// <summary>Collects until finalizers have run and weak handles to unreachable objects are cleared.</summary>
    public static void FullCollect()
    {
        for (int i = 0; i < 3; i++)
        {
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
            GC.WaitForPendingFinalizers();
        }
    }

    private static int[] Range(int count)
    {
        var range = new int[count];
        for (int i = 0; i < count; i++)
        {
            range[i] = i;
        }

        return range;
    }
}

/// <summary>Every value collides, forcing long probe sequences.</summary>
internal sealed class ConstantHashComparer : IEqualityComparer<string>
{
    public bool Equals(string? x, string? y) => string.Equals(x, y, StringComparison.Ordinal);

    public int GetHashCode(string obj) => 42;
}

internal sealed class Box(int value) : IEquatable<Box>
{
    public int Value { get; } = value;

    public bool Equals(Box? other) => other is not null && other.Value == Value;

    public override bool Equals(object? obj) => Equals(obj as Box);

    public override int GetHashCode() => Value;
}

/// <summary>Interns boxes from their integer value, counting how many boxes it had to create.</summary>
internal sealed class BoxComparer : IEqualityComparer<Box>, IAlternateEqualityComparer<int, Box>
{
    public int Created;

    public bool Equals(Box? x, Box? y) => x?.Value == y?.Value;

    public int GetHashCode(Box obj) => obj.Value;

    public bool Equals(int alternate, Box other) => other.Value == alternate;

    public int GetHashCode(int alternate) => alternate;

    public Box Create(int alternate)
    {
        Created++;
        return new Box(alternate);
    }
}

internal static class NoInline
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Run(Action action) => action();
}
