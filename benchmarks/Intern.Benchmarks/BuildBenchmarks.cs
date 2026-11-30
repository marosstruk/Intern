using System;
using System.Collections.Concurrent;
using BenchmarkDotNet.Attributes;

namespace Intern.Benchmarks;

// BenchmarkDotNet v0.15.8, macOS Tahoe 26.2, Apple M4 Pro (14 cores), .NET 10.0.3 Arm64 RyuJIT, ShortRun job
//
// | Method               | Mean     | Ratio | Allocated | Alloc Ratio |
// |--------------------- |---------:|------:|----------:|------------:|
// | StringInterner       | 5.862 ms |  1.00 |  14.62 MB |        1.00 |
// | WeakStringInterner   | 7.174 ms |  1.23 |  14.12 MB |        0.97 |
// | ConcurrentDictionary | 7.169 ms |  1.23 |  17.64 MB |        1.21 |

/// <summary>The miss path: filling an empty interner from spans, allocating each distinct string once.</summary>
[MemoryDiagnoser]
public class BuildBenchmarks
{
    private char[][] _chars = null!;

    [GlobalSetup]
    public void Setup() => _chars = Corpus.AsChars(Corpus.Words(100_000));

    [Benchmark(Baseline = true)]
    public int StringInterner()
    {
        var interner = new StringInterner();
        foreach (char[] word in _chars)
        {
            interner.Intern(word);
        }

        return interner.Count;
    }

    [Benchmark]
    public int WeakStringInterner()
    {
        var interner = new WeakStringInterner();
        foreach (char[] word in _chars)
        {
            interner.Intern(word);
        }

        return interner.Count;
    }

    [Benchmark]
    public int ConcurrentDictionary()
    {
        var dictionary = new ConcurrentDictionary<string, string>(StringComparer.Ordinal);
        var lookup = dictionary.GetAlternateLookup<ReadOnlySpan<char>>();
        foreach (char[] word in _chars)
        {
            if (!lookup.TryGetValue(word, out _))
            {
                string value = new(word);
                dictionary.TryAdd(value, value);
            }
        }

        return dictionary.Count;
    }
}
