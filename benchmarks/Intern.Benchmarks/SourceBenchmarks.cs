using System;
using BenchmarkDotNet.Attributes;

namespace Intern.Benchmarks;

/// <summary>Interning hits from each input representation, against the runtime's own <see cref="string.Intern"/>.</summary>
[MemoryDiagnoser]
public class SourceBenchmarks
{
    private string[] _strings = null!;
    private char[][] _chars = null!;
    private byte[][] _utf8 = null!;
    private StringInterner _interner = null!;

    [GlobalSetup]
    public void Setup()
    {
        string[] words = Corpus.Words(10_000);
        _strings = Array.ConvertAll(words, w => new string(w.AsSpan()));
        _chars = Corpus.AsChars(words);
        _utf8 = Corpus.AsUtf8(words);
        _interner = new StringInterner();
        foreach (string word in words)
        {
            _interner.Intern(word);
            string.Intern(word);
        }
    }

    [Benchmark(Baseline = true)]
    public int FromString()
    {
        int sum = 0;
        foreach (string word in _strings)
        {
            sum += _interner.Intern(word).Length;
        }

        return sum;
    }

    [Benchmark]
    public int FromSpan()
    {
        int sum = 0;
        foreach (char[] word in _chars)
        {
            sum += _interner.Intern(word).Length;
        }

        return sum;
    }

    [Benchmark]
    public int FromUtf8()
    {
        int sum = 0;
        foreach (byte[] word in _utf8)
        {
            sum += _interner.InternUtf8(word).Length;
        }

        return sum;
    }

    [Benchmark]
    public int StringDotIntern()
    {
        int sum = 0;
        foreach (string word in _strings)
        {
            sum += string.Intern(word).Length;
        }

        return sum;
    }
}
