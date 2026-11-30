using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

namespace Intern.Tests;

public class WeakInternerTests
{
    [Fact]
    public void Intern_ReturnsFirstLiveInstance()
    {
        var interner = new WeakInterner<string>();
        string first = TestData.Fresh("hello");

        Assert.Same(first, interner.Intern(first));
        Assert.Same(first, interner.Intern(TestData.Fresh("hello")));
        Assert.Equal(1, interner.Count);
        GC.KeepAlive(first);
    }

    [Fact]
    public void Intern_Null_Throws()
    {
        var interner = new WeakInterner<string>();

        Assert.Throws<ArgumentNullException>(() => interner.Intern(null!));
        Assert.Throws<ArgumentNullException>(() => interner.TryGetValue(null!, out _));
        Assert.Throws<ArgumentOutOfRangeException>(() => new WeakInterner<string>(-1));
    }

    [Fact]
    public void Intern_KeepsCanonicalWhileReferenced()
    {
        var interner = new WeakInterner<string>();
        string canonical = interner.Intern(TestData.Fresh("kept"));

        TestData.FullCollect();

        Assert.True(interner.TryGetValue(TestData.Fresh("kept"), out string? found));
        Assert.Same(canonical, found);
        GC.KeepAlive(canonical);
    }

    [Fact]
    public void Intern_ReleasesUnreferencedValues()
    {
        var interner = new WeakInterner<string>();
        InternTemporaries(interner, 1000);

        TestData.FullCollect();

        Assert.False(interner.Contains(TestData.Fresh("t0")));
        Assert.Empty(interner);
        string replacement = TestData.Fresh("t0");
        Assert.Same(replacement, interner.Intern(replacement));
        GC.KeepAlive(replacement);
    }

    [Fact]
    public void Prune_ReclaimsCollectedSlots()
    {
        var interner = new WeakInterner<string>();
        string[] kept = TestData.Distinct(100, "k");
        foreach (string value in kept)
        {
            interner.Intern(value);
        }

        InternTemporaries(interner, 1000);

        TestData.FullCollect();

        // A GC during InternTemporaries lets later temporaries reuse earlier ones' slots, so count relative to now.
        int occupied = interner.Count;
        Assert.InRange(occupied, 101, 1100);
        Assert.Equal(occupied - 100, interner.Prune());
        Assert.Equal(100, interner.Count);
        foreach (string value in kept)
        {
            Assert.Same(value, interner.Intern(TestData.Fresh(value)));
        }

        GC.KeepAlive(kept);
    }

    [Fact]
    public void Intern_ReusesCollectedSlots_SoCountStaysBounded()
    {
        var interner = new WeakInterner<string>();
        for (int round = 0; round < 20; round++)
        {
            InternTemporaries(interner, 5000);
            TestData.FullCollect();
        }

        Assert.True(interner.Count <= 2 * 5000, $"Count was {interner.Count}");
    }

    [Fact]
    public void Interner_ItselfCanBeCollected()
    {
        WeakReference reference = CreateAndDrop();

        TestData.FullCollect();

        Assert.False(reference.IsAlive);

        [MethodImpl(MethodImplOptions.NoInlining)]
        static WeakReference CreateAndDrop()
        {
            var interner = new WeakInterner<string>();
            InternTemporaries(interner, 100);
            return new WeakReference(interner);
        }
    }

    [Fact]
    public void Intern_WithCollidingHashes_StaysCorrect()
    {
        var interner = new WeakInterner<string>(new ConstantHashComparer());
        string[] values = TestData.Distinct(300);
        foreach (string value in values)
        {
            interner.Intern(value);
        }

        InternTemporaries(interner, 300);
        TestData.FullCollect();

        foreach (string value in values)
        {
            Assert.Same(value, interner.Intern(TestData.Fresh(value)));
        }

        GC.KeepAlive(values);
    }

    [Fact]
    public void Clear_RemovesEverything()
    {
        var interner = new WeakInterner<string>();
        string[] values = TestData.Distinct(100);
        foreach (string value in values)
        {
            interner.Intern(value);
        }

        interner.Clear();

        Assert.Equal(0, interner.Count);
        Assert.Empty(interner);
        string fresh = TestData.Fresh("s1");
        Assert.Same(fresh, interner.Intern(fresh));

        // Handles returned by Clear are recycled for new values.
        string[] more = TestData.Distinct(200, "m");
        foreach (string value in more)
        {
            Assert.Same(value, interner.Intern(value));
        }

        foreach (string value in more)
        {
            Assert.Same(value, interner.Intern(TestData.Fresh(value)));
        }

        GC.KeepAlive(values);
        GC.KeepAlive(more);
    }

    [Fact]
    public void Enumerate_YieldsLiveValues()
    {
        var interner = new WeakInterner<string>();
        string[] values = TestData.Distinct(500);
        foreach (string value in values)
        {
            interner.Intern(value);
        }

        Assert.Equal(values.Order(StringComparer.Ordinal), interner.Order(StringComparer.Ordinal));

        using IEnumerator<string> enumerator = ((IEnumerable<string>)interner).GetEnumerator();
        Assert.True(enumerator.MoveNext());
        enumerator.Reset();
        Assert.Equal(values.Length, Enumerable.Range(0, values.Length).Count(_ => enumerator.MoveNext()));
        GC.KeepAlive(values);
    }

    [Fact]
    public void AlternateLookup_Span()
    {
        var interner = new WeakInterner<string>();
        WeakInterner<string>.AlternateLookup<ReadOnlySpan<char>> spans = interner.GetAlternateLookup<ReadOnlySpan<char>>();

        string created = spans.Intern("hello world".AsSpan(0, 5));
        Assert.Equal("hello", created);
        Assert.Same(created, interner.Intern(TestData.Fresh("hello")));
        Assert.Same(created, spans.Intern("hello".AsSpan()));
        Assert.True(spans.TryGetValue("hello".AsSpan(), out string? found));
        Assert.Same(created, found);
        Assert.False(spans.Contains("nope".AsSpan()));
        Assert.Same(interner, spans.Interner);
        Assert.Same(StringComparer.Ordinal, interner.Comparer);
        GC.KeepAlive(created);
    }

    [Fact]
    public void AlternateLookup_CreatesOnlyOnMiss()
    {
        var comparer = new BoxComparer();
        var interner = new WeakInterner<Box>(comparer);
        WeakInterner<Box>.AlternateLookup<int> lookup = interner.GetAlternateLookup<int>();

        Box first = lookup.Intern(7);
        Assert.Same(first, lookup.Intern(7));
        Assert.Same(first, interner.Intern(new Box(7)));
        Assert.Equal(1, comparer.Created);
        GC.KeepAlive(first);
    }

    [Fact]
    public void AlternateLookup_IncompatibleComparer()
    {
        var interner = new WeakInterner<string>(new ConstantHashComparer());

        Assert.False(interner.TryGetAlternateLookup<ReadOnlySpan<char>>(out _));
        Assert.Throws<InvalidOperationException>(() => interner.GetAlternateLookup<ReadOnlySpan<char>>());
    }

    [Fact]
    public async Task Intern_ConcurrentWithCollectionsAndPrunes()
    {
        var interner = new WeakInterner<string>();
        string[] keys = TestData.Distinct(5_000);
        int threads = Math.Max(4, Environment.ProcessorCount);
        var results = new string[threads][];
        using var stop = new CancellationTokenSource();

        Task churn = Task.Run(() =>
        {
            while (!stop.IsCancellationRequested)
            {
                InternTemporaries(interner, 500);
                GC.Collect();
                interner.Prune();
            }
        });

        await Task.WhenAll(Enumerable.Range(0, threads).Select(t => Task.Run(() =>
        {
            var mine = new string[keys.Length];
            for (int i = 0; i < keys.Length * 4; i++)
            {
                int k = (i + t * 997) % keys.Length;
                string interned = interner.Intern(TestData.Fresh(keys[k]));
                Assert.Equal(keys[k], interned);
                mine[k] ??= interned;
            }

            results[t] = mine;
        })));

        stop.Cancel();
        await churn;

        // Every result was kept alive from the moment it was returned, so the canonical instance never changed.
        for (int k = 0; k < keys.Length; k++)
        {
            string canonical = interner.Intern(TestData.Fresh(keys[k]));
            for (int t = 0; t < threads; t++)
            {
                Assert.Same(canonical, results[t][k]);
            }
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void InternTemporaries(WeakInterner<string> interner, int count)
    {
        for (int i = 0; i < count; i++)
        {
            interner.Intern($"t{i}");
        }
    }
}
