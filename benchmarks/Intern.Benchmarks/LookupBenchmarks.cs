using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using BenchmarkDotNet.Attributes;

namespace Intern.Benchmarks;

// BenchmarkDotNet v0.15.8, macOS Tahoe 26.2, Apple M4 Pro (14 cores), .NET 10.0.3 Arm64 RyuJIT, ShortRun job
//
// | Method               | Words  | Mean         | Ratio | Allocated |
// |--------------------- |------- |-------------:|------:|----------:|
// | StringInterner       | 1000   |     6.330 us |  1.00 |         - |
// | WeakStringInterner   | 1000   |     5.988 us |  0.95 |         - |
// | GenericInterner      | 1000   |    13.161 us |  2.08 |         - |
// | ConcurrentDictionary | 1000   |     7.360 us |  1.16 |         - |
// | LockedDictionary     | 1000   |    12.193 us |  1.93 |         - |
// |                      |        |              |       |           |
// | StringInterner       | 100000 | 1,388.360 us |  1.00 |         - |
// | WeakStringInterner   | 100000 | 1,289.239 us |  0.93 |         - |
// | GenericInterner      | 100000 | 2,127.602 us |  1.53 |         - |
// | ConcurrentDictionary | 100000 | 2,353.738 us |  1.70 |         - |
// | LockedDictionary     | 100000 | 2,712.874 us |  1.95 |         - |

/// <summary>The hot path: interning text that is already interned, from a span (no string allocated).</summary>
[MemoryDiagnoser]
public class LookupBenchmarks
{
    private char[][] _chars = null!;
    private StringInterner _strong = null!;
    private WeakStringInterner _weak = null!;
    private Interner<string>.AlternateLookup<ReadOnlySpan<char>> _generic;
    private ConcurrentDictionary<string, string>.AlternateLookup<ReadOnlySpan<char>> _concurrent;
    private Dictionary<string, string>.AlternateLookup<ReadOnlySpan<char>> _dictionary;
    private readonly object _lock = new();

    [Params(1_000, 100_000)]
    public int Words { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        string[] words = Corpus.Words(Words);
        _chars = Corpus.AsChars(words);

        _strong = new StringInterner();
        _weak = new WeakStringInterner();
        var generic = new Interner<string>();
        var concurrent = new ConcurrentDictionary<string, string>(StringComparer.Ordinal);
        var dictionary = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string word in words)
        {
            _strong.Intern(word);
            _weak.Intern(word);
            generic.Intern(word);
            concurrent.TryAdd(word, word);
            dictionary.Add(word, word);
        }

        _generic = generic.GetAlternateLookup<ReadOnlySpan<char>>();
        _concurrent = concurrent.GetAlternateLookup<ReadOnlySpan<char>>();
        _dictionary = dictionary.GetAlternateLookup<ReadOnlySpan<char>>();
        GC.KeepAlive(words);
    }

    [Benchmark(Baseline = true)]
    public int StringInterner()
    {
        int sum = 0;
        foreach (char[] word in _chars)
        {
            sum += _strong.Intern(word).Length;
        }

        return sum;
    }

    [Benchmark]
    public int WeakStringInterner()
    {
        int sum = 0;
        foreach (char[] word in _chars)
        {
            sum += _weak.Intern(word).Length;
        }

        return sum;
    }

    [Benchmark]
    public int GenericInterner()
    {
        int sum = 0;
        foreach (char[] word in _chars)
        {
            sum += _generic.Intern(word).Length;
        }

        return sum;
    }

    [Benchmark]
    public int ConcurrentDictionary()
    {
        int sum = 0;
        foreach (char[] word in _chars)
        {
            sum += _concurrent.TryGetValue(word, out string? value) ? value.Length : 0;
        }

        return sum;
    }

    [Benchmark]
    public int LockedDictionary()
    {
        int sum = 0;
        foreach (char[] word in _chars)
        {
            lock (_lock)
            {
                sum += _dictionary.TryGetValue(word, out string? value) ? value.Length : 0;
            }
        }

        return sum;
    }
}
