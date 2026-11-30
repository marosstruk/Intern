using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Intern.Internal;

namespace Intern.Tests;

public class WeakStringInternerTests
{
    [Fact]
    public void Intern_AllOverloadsShareCanonicalInstance()
    {
        var interner = new WeakStringInterner();
        string first = interner.Intern("xxhelloxx".AsSpan(2, 5));

        Assert.Equal("hello", first);
        Assert.Same(first, interner.Intern(TestData.Fresh("hello")));
        Assert.Same(first, interner.Intern("hello".AsSpan()));
        Assert.Same(first, interner.InternUtf8("hello"u8));
        Assert.Equal(1, interner.Count);
        GC.KeepAlive(first);
    }

    [Fact]
    public void Intern_Null_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => new WeakStringInterner().Intern((string)null!));
        Assert.Throws<ArgumentOutOfRangeException>(() => new WeakStringInterner(-1));
    }

    [Fact]
    public void Intern_DoesNotAllocateOnHit()
    {
        var interner = new WeakStringInterner();
        string canonical = interner.Intern(TestData.Fresh("warm"));
        interner.Intern("warm".AsSpan());

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            interner.Intern("warm".AsSpan());
            interner.InternUtf8("warm"u8);
        }

        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
        GC.KeepAlive(canonical);
    }

    [Fact]
    public void InternUtf8_LongAndInvalidInput()
    {
        var interner = new WeakStringInterner();
        string value = string.Concat(Enumerable.Repeat("long ünïcödé text ", 100));
        byte[] utf8 = Encoding.UTF8.GetBytes(value);
        byte[] invalid = [0x61, 0xFF, 0x62, 0xC3];

        string interned = interner.InternUtf8(utf8);
        Assert.Equal(value, interned);
        Assert.Same(interned, interner.Intern(value));
        Assert.Equal(Encoding.UTF8.GetString(invalid), interner.InternUtf8(invalid));
        GC.KeepAlive(interned);
    }

    [Fact]
    public void TryGetValue_DoesNotAdd()
    {
        var interner = new WeakStringInterner();

        Assert.False(interner.TryGetValue("missing", out string? missing));
        Assert.Null(missing);
        Assert.False(interner.Contains("missing"));
        Assert.Equal(0, interner.Count);

        string value = interner.Intern(TestData.Fresh("present"));
        Assert.True(interner.TryGetValue("present", out string? found));
        Assert.Same(value, found);
        GC.KeepAlive(value);
    }

    [Fact]
    public void Intern_ReleasesUnreferencedStrings_AndKeepsReferencedOnes()
    {
        var interner = new WeakStringInterner();
        string kept = interner.Intern(TestData.Fresh("kept"));
        InternTemporaries(interner, 1000);

        TestData.FullCollect();

        Assert.False(interner.Contains("t0"));
        Assert.True(interner.TryGetValue("kept", out string? found));
        Assert.Same(kept, found);
        Assert.Equal(["kept"], interner.ToArray());

        // A GC during InternTemporaries lets later temporaries reuse earlier ones' slots, so count relative to now.
        int occupied = interner.Count;
        Assert.Equal(occupied - 1, interner.Prune());
        Assert.Equal(1, interner.Count);
        GC.KeepAlive(kept);
    }

    [Fact]
    public void Intern_ReusesCollectedSlots_SoCountStaysBounded()
    {
        var interner = new WeakStringInterner();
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
            var interner = new WeakStringInterner();
            InternTemporaries(interner, 100);
            return new WeakReference(interner);
        }
    }

    [Fact]
    public void Intern_HashFlooding_SwitchesToRandomizedHashing()
    {
        var interner = new WeakStringInterner();
        List<string> colliding = TestData.FastHashCollisions(200, bits: 10);

        foreach (string value in colliding)
        {
            Assert.Same(value, interner.Intern(value));
        }

        Assert.True(interner.IsRandomized);
        foreach (string value in colliding)
        {
            Assert.Same(value, interner.Intern(TestData.Fresh(value)));
        }

        interner.Clear();
        Assert.True(interner.IsRandomized);
        GC.KeepAlive(colliding);
    }

    [Fact]
    public void Clear_RecyclesHandles()
    {
        var interner = new WeakStringInterner();
        string[] values = TestData.Distinct(100);
        foreach (string value in values)
        {
            interner.Intern(value);
        }

        interner.Clear();
        Assert.Equal(0, interner.Count);
        Assert.Empty(interner);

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
    public async Task Intern_ConcurrentWithCollectionsAndPrunes()
    {
        var interner = new WeakStringInterner();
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
                string interned = (i % 3) switch
                {
                    0 => interner.Intern(TestData.Fresh(keys[k])),
                    1 => interner.Intern(keys[k].AsSpan()),
                    _ => interner.InternUtf8(Encoding.UTF8.GetBytes(keys[k])),
                };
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
            string canonical = interner.Intern(keys[k].AsSpan());
            for (int t = 0; t < threads; t++)
            {
                Assert.Same(canonical, results[t][k]);
            }
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void InternTemporaries(WeakStringInterner interner, int count)
    {
        Span<char> buffer = stackalloc char[16];
        for (int i = 0; i < count; i++)
        {
            buffer[0] = 't';
            i.TryFormat(buffer[1..], out int written);
            interner.Intern(buffer[..(written + 1)]);
        }
    }
}
