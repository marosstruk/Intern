using System;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Intern.Internal;

/// <summary>
/// Sizing and hash-conditioning helpers shared by every interner table.
/// </summary>
/// <remarks>
/// All tables use open addressing with linear probing over a power-of-two array. A stored hash of
/// <c>0</c> marks an empty slot, so every hash is forced to be non-zero. The slot index is taken from
/// the <em>high</em> bits of the hash (Fibonacci hashing), which tolerates weak user hash codes.
/// </remarks>
internal static class HashHelpers
{
    public const int MinCapacity = 16;
    public const int MaxCapacity = 1 << 30;

    /// <summary>
    /// Insert probe length above which a string table abandons the fast, non-randomized hash for the
    /// randomized one; protects against hash-flooding inputs.
    /// </summary>
    public const int MaxProbeLengthBeforeRandomizing = 64;

    private const uint GoldenRatio = 0x9E3779B9u;

    /// <summary>Conditions an arbitrary user hash code (Fibonacci multiply) and makes it non-zero.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static uint Condition(int hashCode) => NonZero((uint)hashCode * GoldenRatio);

    /// <summary>Makes an already well-mixed hash non-zero.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static uint NonZero(uint hash) => hash == 0 ? 1u : hash;

    /// <summary>Right-shift that maps a 32-bit hash onto an index into a table of <paramref name="length"/> slots.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int ShiftFor(int length) => BitOperations.LeadingZeroCount((uint)length) + 1;

    /// <summary>Whether a table of <paramref name="length"/> slots must grow before holding <paramref name="count"/> entries.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsOverloaded(int count, int length) => count > length >> 1;

    /// <summary>Smallest power-of-two capacity that holds <paramref name="count"/> entries at a load factor of at most 1/2.</summary>
    public static int CapacityFor(int count)
    {
        if (count <= MinCapacity / 2)
        {
            return MinCapacity;
        }

        ulong needed = (ulong)count * 2;
        if (needed > MaxCapacity)
        {
            ThrowCapacityExceeded();
        }

        return (int)BitOperations.RoundUpToPowerOf2((uint)needed);
    }

    public static void ThrowCapacityExceeded() =>
        throw new InvalidOperationException($"The interner cannot hold more than {MaxCapacity / 2} entries.");
}
