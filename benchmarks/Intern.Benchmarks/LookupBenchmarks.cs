using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using BenchmarkDotNet.Attributes;

namespace Intern.Benchmarks;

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
