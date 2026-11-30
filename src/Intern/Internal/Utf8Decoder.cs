using System;
using System.Buffers;
using System.Text.Unicode;

namespace Intern.Internal;

internal static class Utf8Decoder
{
    /// <summary>Inputs up to this many bytes are transcoded on the stack.</summary>
    public const int StackThreshold = 256;

    /// <summary>Transcodes into <paramref name="destination"/>, which must hold at least <c>utf8.Length</c> chars, replacing invalid sequences with U+FFFD.</summary>
    public static int Decode(ReadOnlySpan<byte> utf8, Span<char> destination)
    {
        Utf8.ToUtf16(utf8, destination, out _, out int written, replaceInvalidSequences: true);
        return written;
    }

    public static char[] Rent(int length) => ArrayPool<char>.Shared.Rent(length);

    public static void Return(char[] buffer) => ArrayPool<char>.Shared.Return(buffer);
}
