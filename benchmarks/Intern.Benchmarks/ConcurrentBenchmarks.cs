using System;
using System.Collections.Concurrent;
using System.Threading.Tasks;
using BenchmarkDotNet.Attributes;

namespace Intern.Benchmarks;

/// <summary>Hit-path throughput with every core interning at once.</summary>
[MemoryDiagnoser]
public class ConcurrentBenchmarks
{
    private char[][] _chars = null!;
    private StringInterner _strong = null!;
    private WeakStringInterner _weak = null!;
    private ConcurrentDictionary<string, string>.AlternateLookup<ReadOnlySpan<char>> _concurrent;

    [GlobalSetup]
    public void Setup()
    {
        string[] words = Corpus.Words(10_000);
        _chars = Corpus.AsChars(words);
        _strong = new StringInterner();
        _weak = new WeakStringInterner();
        var concurrent = new ConcurrentDictionary<string, string>(StringComparer.Ordinal);
        foreach (string word in words)
        {
            _strong.Intern(word);
            _weak.Intern(word);
            concurrent.TryAdd(word, word);
        }

        _concurrent = concurrent.GetAlternateLookup<ReadOnlySpan<char>>();
        GC.KeepAlive(words);
    }

    [Benchmark(Baseline = true)]
    public void StringInterner() => Parallel.For(0, Environment.ProcessorCount, worker =>
    {
        foreach (char[] word in _chars)
        {
            _strong.Intern(word);
        }
    });

    [Benchmark]
    public void WeakStringInterner() => Parallel.For(0, Environment.ProcessorCount, worker =>
    {
        foreach (char[] word in _chars)
        {
            _weak.Intern(word);
        }
    });

    [Benchmark]
    public void ConcurrentDictionary() => Parallel.For(0, Environment.ProcessorCount, worker =>
    {
        foreach (char[] word in _chars)
        {
            _concurrent.TryGetValue(word, out _);
        }
    });
}
