using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Intern.Internal;

/// <summary>
/// String hashing for the string interners.
/// </summary>
/// <remarks>
/// Tables start with <see cref="Fast"/>, a non-randomized wyhash-style hash that is several times faster
/// than <see cref="string.GetHashCode(ReadOnlySpan{char})"/> on short strings. Because it is not seeded per
/// process, an attacker can craft colliding inputs; when an insert sees an abnormally long probe sequence
/// the table is rebuilt with the randomized Marvin hash (<see cref="Randomized"/>), the same strategy
/// <see cref="System.Collections.Generic.Dictionary{TKey, TValue}"/> uses for string keys.
/// </remarks>
internal static class StringHash
{
    private const ulong P0 = 0xa0761d6478bd642f;
    private const ulong P1 = 0xe7037ed1a0b428db;
    private const ulong P2 = 0x8ebc6af09c88c6e3;
    private const ulong P3 = 0x589965cc75374cc3;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static uint Compute(ReadOnlySpan<char> value, bool randomized) =>
        randomized ? Randomized(value) : Fast(value);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static uint Randomized(ReadOnlySpan<char> value) => HashHelpers.NonZero((uint)string.GetHashCode(value));

    public static uint Fast(ReadOnlySpan<char> value)
    {
        ref byte p = ref Unsafe.As<char, byte>(ref MemoryMarshal.GetReference(value));
        nuint length = (nuint)value.Length * sizeof(char);
        ulong seed = P0;
        ulong a, b;

        if (length <= 16)
        {
            if (length >= 8)
            {
                a = Read64(ref p, 0);
                b = Read64(ref p, length - 8);
            }
            else if (length >= 4)
            {
                a = Read32(ref p, 0);
                b = Read32(ref p, length - 4);
            }
            else if (length != 0)
            {
                a = Unsafe.ReadUnaligned<ushort>(ref p);
                b = 0;
            }
            else
            {
                a = b = 0;
            }
        }
        else
        {
            nuint remaining = length;
            nuint offset = 0;
            if (remaining > 48)
            {
                ulong seed1 = seed, seed2 = seed;
                do
                {
                    seed = Mum(Read64(ref p, offset) ^ P1, Read64(ref p, offset + 8) ^ seed);
                    seed1 = Mum(Read64(ref p, offset + 16) ^ P2, Read64(ref p, offset + 24) ^ seed1);
                    seed2 = Mum(Read64(ref p, offset + 32) ^ P3, Read64(ref p, offset + 40) ^ seed2);
                    offset += 48;
                    remaining -= 48;
                }
                while (remaining > 48);

                seed ^= seed1 ^ seed2;
            }

            while (remaining > 16)
            {
                seed = Mum(Read64(ref p, offset) ^ P1, Read64(ref p, offset + 8) ^ seed);
                offset += 16;
                remaining -= 16;
            }

            a = Read64(ref p, offset + remaining - 16);
            b = Read64(ref p, offset + remaining - 8);
        }

        a ^= P1;
        b ^= seed;
        ulong hi = Math.BigMul(a, b, out ulong lo);
        ulong hash = Mum(lo ^ P0 ^ length, hi ^ P1);
        return HashHelpers.NonZero((uint)(hash ^ (hash >> 32)));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong Mum(ulong a, ulong b)
    {
        ulong hi = Math.BigMul(a, b, out ulong lo);
        return hi ^ lo;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong Read64(ref byte p, nuint offset) => Unsafe.ReadUnaligned<ulong>(ref Unsafe.Add(ref p, offset));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong Read32(ref byte p, nuint offset) => Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref p, offset));
}
