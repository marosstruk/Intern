using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Intern.Tests;

public class InternerTests
{
    [Fact]
    public void Intern_ReturnsFirstInstanceForEqualValues()
    {
        var interner = new Interner<string>();
        string first = TestData.Fresh("hello");
        string second = TestData.Fresh("hello");

        Assert.Same(first, interner.Intern(first));
        Assert.Same(first, interner.Intern(second));
        Assert.Equal(1, interner.Count);
    }

    [Fact]
    public void Intern_DistinguishesDifferentValues()
    {
        var interner = new Interner<string>();

        Assert.Equal("a", interner.Intern("a"));
        Assert.Equal("b", interner.Intern("b"));
        Assert.Equal(2, interner.Count);
    }

    [Fact]
    public void Intern_Null_Throws()
    {
        var interner = new Interner<string>();

        Assert.Throws<ArgumentNullException>(() => interner.Intern(null!));
        Assert.Throws<ArgumentNullException>(() => interner.TryGetValue(null!, out _));
    }

    [Fact]
    public void Constructor_NegativeCapacity_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Interner<string>(-1));
    }

    [Fact]
    public void TryGetValue_DoesNotAdd()
    {
        var interner = new Interner<string>();

        Assert.False(interner.TryGetValue("missing", out _));
        Assert.False(interner.Contains("missing"));
        Assert.Equal(0, interner.Count);

        string value = interner.Intern(TestData.Fresh("present"));
        Assert.True(interner.TryGetValue(TestData.Fresh("present"), out string? actual));
        Assert.Same(value, actual);
        Assert.True(interner.Contains("present"));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(100_000)]
    public void Intern_ManyValues_GrowsAndKeepsCanonicalInstances(int capacity)
    {
        var interner = new Interner<string>(capacity);
        string[] values = TestData.Distinct(100_000);

        foreach (string value in values)
        {
            Assert.Same(value, interner.Intern(value));
        }

        Assert.Equal(values.Length, interner.Count);
        foreach (string value in values)
        {
            Assert.Same(value, interner.Intern(TestData.Fresh(value)));
        }
    }

    [Fact]
    public void Intern_UsesCustomComparer()
    {
        var interner = new Interner<string>(StringComparer.OrdinalIgnoreCase);
        string first = interner.Intern("Hello");

        Assert.Same(first, interner.Intern("HELLO"));
        Assert.Same(StringComparer.OrdinalIgnoreCase, interner.Comparer);
    }

    [Fact]
    public void Intern_WithCollidingHashes_StaysCorrect()
    {
        var interner = new Interner<string>(new ConstantHashComparer());
        string[] values = TestData.Distinct(500);

        foreach (string value in values)
        {
            interner.Intern(value);
        }

        foreach (string value in values)
        {
            Assert.Same(value, interner.Intern(TestData.Fresh(value)));
        }

        Assert.Equal(values.Length, interner.Count);
    }

    [Fact]
    public void Intern_ValueTypes()
    {
        var interner = new Interner<int>();
        for (int i = 0; i < 1000; i++)
        {
            Assert.Equal(i, interner.Intern(i));
            Assert.Equal(i, interner.Intern(i));
        }

        Assert.Equal(1000, interner.Count);
        Assert.Equal(EqualityComparer<int>.Default, interner.Comparer);
        Assert.True(interner.Contains(0));
    }

    [Fact]
    public void Clear_RemovesEverything()
    {
        var interner = new Interner<string>();
        foreach (string value in TestData.Distinct(100))
        {
            interner.Intern(value);
        }

        interner.Clear();

        Assert.Equal(0, interner.Count);
        Assert.Empty(interner);
        Assert.False(interner.Contains("s1"));
        string fresh = TestData.Fresh("s1");
        Assert.Same(fresh, interner.Intern(fresh));
    }

    [Fact]
    public void Enumerate_YieldsEveryValueOnce()
    {
        var interner = new Interner<string>();
        string[] values = TestData.Distinct(1000);
        foreach (string value in values)
        {
            interner.Intern(value);
        }

        Assert.Equal(values.OrderBy(v => v, StringComparer.Ordinal), interner.OrderBy(v => v, StringComparer.Ordinal));

        using IEnumerator<string> enumerator = ((IEnumerable<string>)interner).GetEnumerator();
        Assert.True(enumerator.MoveNext());
        enumerator.Reset();
        Assert.Equal(1000, Enumerable.Range(0, 1000).Count(_ => enumerator.MoveNext()));
        Assert.False(enumerator.MoveNext());
    }

    [Fact]
    public void AlternateLookup_Span_SharesCanonicalInstancesWithStrings()
    {
        var interner = new Interner<string>();
        Interner<string>.AlternateLookup<ReadOnlySpan<char>> spans = interner.GetAlternateLookup<ReadOnlySpan<char>>();

        string created = spans.Intern("hello world".AsSpan(0, 5));
        Assert.Equal("hello", created);
        Assert.Same(created, interner.Intern(TestData.Fresh("hello")));
        Assert.Same(created, spans.Intern("hello".AsSpan()));
        Assert.True(spans.TryGetValue("hello".AsSpan(), out string? found));
        Assert.Same(created, found);
        Assert.False(spans.Contains("nope".AsSpan()));
        Assert.Same(interner, spans.Interner);
    }

    [Fact]
    public void AlternateLookup_CreatesOnlyOnMiss()
    {
        var comparer = new BoxComparer();
        var interner = new Interner<Box>(comparer);
        Interner<Box>.AlternateLookup<int> lookup = interner.GetAlternateLookup<int>();

        Box first = lookup.Intern(7);
        Assert.Same(first, lookup.Intern(7));
        Assert.Same(first, interner.Intern(new Box(7)));
        Assert.Equal(1, comparer.Created);

        for (int i = 0; i < 1000; i++)
        {
            lookup.Intern(i);
        }

        Assert.Equal(1000, comparer.Created);
        Assert.Equal(1000, interner.Count);
    }

    [Fact]
    public void AlternateLookup_IncompatibleComparer()
    {
        var interner = new Interner<string>(new ConstantHashComparer());

        Assert.False(interner.TryGetAlternateLookup<ReadOnlySpan<char>>(out _));
        Assert.Throws<InvalidOperationException>(() => interner.GetAlternateLookup<ReadOnlySpan<char>>());
    }

    [Fact]
    public async Task Intern_Concurrent_AllThreadsAgreeOnCanonicalInstances()
    {
        var interner = new Interner<string>();
        string[] keys = TestData.Distinct(20_000);
        int threads = Math.Max(4, Environment.ProcessorCount);
        var results = new string[threads][];

        await Task.WhenAll(Enumerable.Range(0, threads).Select(t => Task.Run(() =>
        {
            var mine = new string[keys.Length];
            for (int i = 0; i < keys.Length; i++)
            {
                // Each thread walks the keys from a different offset and interns its own copies.
                int k = (i + t * 997) % keys.Length;
                mine[k] = interner.Intern(TestData.Fresh(keys[k]));
            }

            results[t] = mine;
        })));

        Assert.Equal(keys.Length, interner.Count);
        for (int k = 0; k < keys.Length; k++)
        {
            string canonical = results[0][k];
            Assert.Equal(keys[k], canonical);
            for (int t = 1; t < threads; t++)
            {
                Assert.Same(canonical, results[t][k]);
            }
        }
    }
}
