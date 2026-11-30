using System;
using System.Text;

namespace Intern.Benchmarks;

/// <summary>Identifier-like words of mixed length (4-40 chars), as seen when parsing JSON keys, CSV columns, or symbols.</summary>
internal static class Corpus
{
    public static string[] Words(int count, int seed = 42)
    {
        var random = new Random(seed);
        var words = new string[count];
        var builder = new StringBuilder();
        for (int i = 0; i < count; i++)
        {
            builder.Clear().Append("w").Append(i);
            int length = random.Next(4, 41);
            while (builder.Length < length)
            {
                builder.Append((char)random.Next('a', 'z' + 1));
            }

            words[i] = builder.ToString();
        }

        return words;
    }

    /// <summary>Copies of <paramref name="words"/> as char arrays, so lookups start from text that is not already a string.</summary>
    public static char[][] AsChars(string[] words) => Array.ConvertAll(words, w => w.ToCharArray());

    public static byte[][] AsUtf8(string[] words) => Array.ConvertAll(words, Encoding.UTF8.GetBytes);
}
