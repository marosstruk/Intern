using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Intern.Internal;

namespace Intern.Tests;

public class StringInternerTests
{
    [Fact]
    public void Intern_String_ReturnsFirstInstance()
    {
        var interner = new StringInterner();
        string first = TestData.Fresh("hello");

        Assert.Same(first, interner.Intern(first));
        Assert.Same(first, interner.Intern(TestData.Fresh("hello")));
        Assert.Equal(1, interner.Count);
    }

    [Fact]
    public void Intern_Null_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => new StringInterner().Intern((string)null!));
        Assert.Throws<ArgumentOutOfRangeException>(() => new StringInterner(-1));
    }

    [Fact]
    public void Intern_Span_AllocatesOnceAndSharesWithStrings()
    {
        var interner = new StringInterner();

        string fromSpan = interner.Intern("xxhelloxx".AsSpan(2, 5));
        Assert.Equal("hello", fromSpan);
        Assert.Same(fromSpan, interner.Intern("hello".AsSpan()));
        Assert.Same(fromSpan, interner.Intern(TestData.Fresh("hello")));
        Assert.Same(fromSpan, interner.Intern(new[] { 'h', 'e', 'l', 'l', 'o' }));
    }

    [Fact]
    public void Intern_Span_DoesNotAllocateOnHit()
    {
        var interner = new StringInterner();
        interner.Intern("warm");
        interner.Intern("warm".AsSpan());

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            interner.Intern("warm".AsSpan());
            interner.InternUtf8("warm"u8);
        }

        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
    }

    [Fact]
    public void Intern_EmptyString()
    {
        var interner = new StringInterner();

        Assert.Same(string.Empty, interner.Intern(ReadOnlySpan<char>.Empty));
        Assert.Same(string.Empty, interner.Intern(TestData.Fresh("")));
        Assert.Same(string.Empty, interner.InternUtf8(ReadOnlySpan<byte>.Empty));
    }

    [Theory]
    [InlineData("")]
    [InlineData("a")]
    [InlineData("ab")]
    [InlineData("abc")]
    [InlineData("abcd")]
    [InlineData("abcdefg")]
    [InlineData("abcdefgh")]
    [InlineData("abcdefghijklmnopqrstuvwxyz")]
    [InlineData("héllo wörld, ünïcödé ✓ 🚀")]
    public void InternUtf8_MatchesDecodedString(string value)
    {
        var interner = new StringInterner();
        byte[] utf8 = Encoding.UTF8.GetBytes(value);

        string interned = interner.InternUtf8(utf8);
        Assert.Equal(value, interned);
        Assert.Same(interned, interner.Intern(value.AsSpan()));
    }

    [Fact]
    public void InternUtf8_LongInput_UsesPooledBuffer()
    {
        var interner = new StringInterner();
        string value = string.Concat(Enumerable.Repeat("long ünïcödé text ", 100));
        byte[] utf8 = Encoding.UTF8.GetBytes(value);
        Assert.True(utf8.Length > Utf8Decoder.StackThreshold);

        string interned = interner.InternUtf8(utf8);
        Assert.Equal(value, interned);
        Assert.Same(interned, interner.InternUtf8(utf8));
    }

    [Fact]
    public void InternUtf8_InvalidBytes_ReplacedLikeEncodingUtf8()
    {
        var interner = new StringInterner();
        byte[] invalid = [0x61, 0xFF, 0x62, 0xC3];

        Assert.Equal(Encoding.UTF8.GetString(invalid), interner.InternUtf8(invalid));
    }

    [Fact]
    public void TryGetValue_DoesNotAdd()
    {
        var interner = new StringInterner();

        Assert.False(interner.TryGetValue("missing", out string? missing));
        Assert.Null(missing);
        Assert.False(interner.Contains("missing"));
        Assert.Equal(0, interner.Count);

        string value = interner.Intern(TestData.Fresh("present"));
        Assert.True(interner.TryGetValue("present", out string? found));
        Assert.Same(value, found);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(200_000)]
    public void Intern_ManyStrings_OfVaryingLength(int capacity)
    {
        var interner = new StringInterner(capacity);
        var values = new List<string>();
        for (int i = 0; i < 200_000; i++)
        {
            // Lengths from 0 to ~120 chars cover every branch of the hash.
            values.Add(i.ToString() + new string('x', i % 113));
        }

        foreach (string value in values)
        {
            Assert.Same(value, interner.Intern(value));
        }

        Assert.Equal(values.Count, interner.Count);
        foreach (string value in values)
        {
            Assert.Same(value, interner.Intern(value.AsSpan()));
        }
    }

    [Fact]
    public void FastHash_DependsOnEveryCharacterAndLength()
    {
        string baseline = new('a', 100);
        uint baseHash = StringHash.Fast(baseline);
        for (int i = 0; i < baseline.Length; i++)
        {
            char[] chars = baseline.ToCharArray();
            chars[i] = 'b';
            Assert.NotEqual(baseHash, StringHash.Fast(chars));
        }

        var seen = new HashSet<uint>();
        for (int length = 0; length <= 100; length++)
        {
            Assert.True(seen.Add(StringHash.Fast(new string('\0', length))), $"length {length}");
        }
    }

    [Fact]
    public void Intern_HashFlooding_SwitchesToRandomizedHashing()
    {
        var interner = new StringInterner();
        List<string> colliding = TestData.FastHashCollisions(200, bits: 10);

        foreach (string value in colliding)
        {
            Assert.Same(value, interner.Intern(value));
        }

        Assert.True(interner.IsRandomized);
        Assert.Equal(colliding.Count, interner.Count);
        foreach (string value in colliding)
        {
            Assert.Same(value, interner.Intern(TestData.Fresh(value)));
            Assert.Same(value, interner.InternUtf8(Encoding.UTF8.GetBytes(value)));
        }

        interner.Clear();
        Assert.True(interner.IsRandomized);
    }

    [Fact]
    public void Intern_OrdinaryInput_StaysOnFastHash()
    {
        var interner = new StringInterner();
        foreach (string value in TestData.Distinct(100_000))
        {
            interner.Intern(value);
        }

        Assert.False(interner.IsRandomized);
    }

    [Fact]
    public void Clear_And_Enumerate()
    {
        var interner = new StringInterner();
        string[] values = TestData.Distinct(500);
        foreach (string value in values)
        {
            interner.Intern(value);
        }

        Assert.Equal(values.Order(StringComparer.Ordinal), interner.Order(StringComparer.Ordinal));

        interner.Clear();
        Assert.Equal(0, interner.Count);
        Assert.Empty(interner);
    }

    [Fact]
    public async Task Intern_Concurrent_AllThreadsAgreeOnCanonicalInstances()
    {
        var interner = new StringInterner();
        string[] keys = TestData.Distinct(20_000);
        int threads = Math.Max(4, Environment.ProcessorCount);
        var results = new string[threads][];

        await Task.WhenAll(Enumerable.Range(0, threads).Select(t => Task.Run(() =>
        {
            var mine = new string[keys.Length];
            for (int i = 0; i < keys.Length; i++)
            {
                int k = (i + t * 997) % keys.Length;
                mine[k] = (i % 3) switch
                {
                    0 => interner.Intern(TestData.Fresh(keys[k])),
                    1 => interner.Intern(keys[k].AsSpan()),
                    _ => interner.InternUtf8(Encoding.UTF8.GetBytes(keys[k])),
                };
            }

            results[t] = mine;
        })));

        Assert.Equal(keys.Length, interner.Count);
        for (int k = 0; k < keys.Length; k++)
        {
            Assert.Equal(keys[k], results[0][k]);
            for (int t = 1; t < threads; t++)
            {
                Assert.Same(results[0][k], results[t][k]);
            }
        }
    }
}
