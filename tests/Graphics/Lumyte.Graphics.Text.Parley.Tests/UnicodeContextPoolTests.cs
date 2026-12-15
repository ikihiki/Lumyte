using System.Text;
using Xunit;

namespace Lumyte.Graphics.Text.Parley.Tests;

/// <summary>Checks bounded, independently owned font registrations used by Unicode range workers.</summary>
[Trait("Execution", "Integration")]
public sealed class UnicodeContextPoolTests
{
    /// <summary>Different ranges and source options reuse one registration without changing any outline.</summary>
    [Fact]
    public void RangeMissesReuseRegistrationAndPreserveOutlines()
    {
        byte[] font = Font("DejaVuSans.ttf");
        using var pool = new ParleyUnicodeContextPool2D();
        var first = new ParleyUnicodeGlyphSource2D(font, new(), pool);
        var second = new ParleyUnicodeGlyphSource2D(font, new() { FontFeatures = [new("liga", 0)], Locale = "en" }, pool);
        Compare(first.LoadRange(64, 32), Uncached(font, new(), 64));
        Compare(first.LoadRange(96, 32), Uncached(font, new(), 96));
        Compare(second.LoadRange(160, 32), Uncached(font, new() { FontFeatures = [new("liga", 0)], Locale = "en" }, 160));
        Assert.Equal(1, pool.Snapshot.Registrations);
        Assert.Equal(2, pool.Snapshot.CacheHits);
        Assert.Equal(font.LongLength, pool.Snapshot.RetainedFontBytes);
        Assert.Equal(0, pool.Snapshot.ActiveContexts);
        Assert.Same(first.LoadRange(64, 32), first.LoadRange(64, 32));
        Assert.Equal(2, pool.Snapshot.CacheHits);
    }

    /// <summary>Font variations remain call-specific when their sources share a registration.</summary>
    [Fact]
    public void SharedContextPreservesVariableFontOptions()
    {
        byte[] font = Font("ParleyVariableOutline.ttf");
        using var pool = new ParleyUnicodeContextPool2D();
        var regular = new ParleyTextOptions2D { FontVariations = [new("wght", 400)] };
        var bold = new ParleyTextOptions2D { FontVariations = [new("wght", 900)] };
        var first = new ParleyUnicodeGlyphSource2D(font, regular, pool);
        var second = new ParleyUnicodeGlyphSource2D(font, bold, pool);
        Compare(first.LoadRange(64, 32), Uncached(font, regular, 64));
        Compare(second.LoadRange(64, 32), Uncached(font, bold, 64));
        Assert.Equal(1, pool.Snapshot.Registrations);
        Assert.Equal(1, pool.Snapshot.CacheHits);
    }

    /// <summary>Snapshots can request uncached ranges after their original shaping engine is disposed.</summary>
    [Fact]
    public void ParentDisposalDoesNotCloseOutlineSources()
    {
        UnicodeGlyphSource2D source;
        using (var engine = new ParleyTextEngine2D())
        {
            string family = TestFonts.Add(engine, "DejaVuSans.ttf");
            source = engine.CreateLayout("A", new() { FontFamily = family, NormalizeForMtsdf = true }).GlyphRun!.Glyphs[0].Unicode!.Value.Source;
        }

        byte[] font = Font("DejaVuSans.ttf");
        Compare(source.LoadRange(64, 32), Uncached(font, new(), 64));
        Compare(source.LoadRange(96, 32), Uncached(font, new(), 96));
    }

    /// <summary>Parallel range workers share a registration without sharing mutable native execution.</summary>
    /// <returns>Completion of the simultaneous range requests.</returns>
    [Fact]
    public async Task ParallelSourcesReuseARegisteredContextAsync()
    {
        byte[] font = Font("DejaVuSans.ttf");
        using var pool = new ParleyUnicodeContextPool2D(maximumContexts: 2);
        int[] ranges = [64, 96, 160, 192, 224, 256];
        IReadOnlyList<GlyphShape2D?>[] actual = await Task.WhenAll(ranges.Select(first => Task.Run(() => new ParleyUnicodeGlyphSource2D(font, new(), pool).LoadRange(first, 32))));
        for (int index = 0; index < ranges.Length; index++)
        {
            Compare(actual[index], Uncached(font, new(), ranges[index]));
        }

        Assert.Equal(1, pool.Snapshot.Registrations);
        Assert.Equal(ranges.Length - 1, pool.Snapshot.CacheHits);
        Assert.Equal(1, pool.Snapshot.Contexts);
        Assert.Equal(0, pool.Snapshot.ActiveContexts);
    }

    /// <summary>A zero retention budget preserves valid ranges and releases every temporary context.</summary>
    [Fact]
    public void ZeroRetentionBudgetUsesTemporaryContexts()
    {
        byte[] font = Font("DejaVuSans.ttf");
        using var pool = new ParleyUnicodeContextPool2D(maximumContexts: 1, maximumFontBytes: 0);
        var source = new ParleyUnicodeGlyphSource2D(font, new(), pool);
        Compare(source.LoadRange(64, 32), Uncached(font, new(), 64));
        Compare(source.LoadRange(96, 32), Uncached(font, new(), 96));
        Assert.Equal(2, pool.Snapshot.Registrations);
        Assert.Equal(0, pool.Snapshot.CacheHits);
        Assert.Equal(0, pool.Snapshot.Contexts);
        Assert.Equal(0, pool.Snapshot.RetainedFontBytes);
    }

    /// <summary>Both the count limit and the separate font-payload limit evict completed registrations.</summary>
    /// <param name="maximumContexts">The capacity, with the larger case constrained by bytes instead.</param>
    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void ContextCountAndFontPayloadAreBounded(int maximumContexts)
    {
        byte[] first = Font("DejaVuSans.ttf"), second = Font("LumyteSampleJapanese.ttf");
        using var pool = new ParleyUnicodeContextPool2D(maximumContexts: maximumContexts, maximumFontBytes: Math.Max(first.Length, second.Length));
        using (ParleyUnicodeContextPool2D.Lease lease = pool.Rent(first))
        {
            Assert.Equal(1, pool.Snapshot.ActiveContexts);
        }

        using (ParleyUnicodeContextPool2D.Lease lease = pool.Rent(second))
        {
            Assert.Equal(1, pool.Snapshot.Contexts);
            Assert.Equal(second.LongLength, pool.Snapshot.RetainedFontBytes);
        }

        using (ParleyUnicodeContextPool2D.Lease lease = pool.Rent(first))
        {
            Assert.Equal(1, pool.Snapshot.Contexts);
            Assert.Equal(first.LongLength, pool.Snapshot.RetainedFontBytes);
        }

        Assert.Equal(3, pool.Snapshot.Registrations);
        Assert.Equal(2, pool.Snapshot.Evictions);
    }

    /// <summary>Cancelling a capacity wait leaves the active font registration valid and reusable.</summary>
    /// <returns>Completion of the cancelled waiter.</returns>
    [Fact]
    public async Task CancelledWaitDoesNotRetireAnActiveContextAsync()
    {
        byte[] font = Font("DejaVuSans.ttf"), other = Font("LumyteSampleJapanese.ttf");
        using var pool = new ParleyUnicodeContextPool2D(maximumContexts: 1);
        using var cancellation = new CancellationTokenSource();
        using ParleyUnicodeContextPool2D.Lease active = pool.Rent(font);
        using var entered = new ManualResetEventSlim();
        var waiter = Task.Run(() =>
        {
            entered.Set();
            using ParleyUnicodeContextPool2D.Lease unused = pool.Rent(other, cancellation.Token);
        });
        Assert.True(entered.Wait(TimeSpan.FromSeconds(10)));
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiter.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.Equal(1, pool.Snapshot.ActiveContexts);
        Assert.Equal(1, pool.Snapshot.Registrations);
        Assert.NotEmpty(active.Engine.CreateLayout("A", new() { FontFamily = active.Family }).Geometry);
        active.Dispose();
        using ParleyUnicodeContextPool2D.Lease reused = pool.Rent(font);
        Assert.Equal(1, pool.Snapshot.Registrations);
        Assert.Equal(1, pool.Snapshot.CacheHits);
    }

    /// <summary>Closing the cache cannot invalidate a worker lease, and its last return destroys the owner.</summary>
    [Fact]
    public void DisposalDefersActiveRetirementUntilReturn()
    {
        byte[] font = Font("DejaVuSans.ttf");
        using var pool = new ParleyUnicodeContextPool2D();
        using ParleyUnicodeContextPool2D.Lease active = pool.Rent(font);
        pool.Dispose();
        Assert.Equal(1, pool.Snapshot.Contexts);
        Assert.Throws<ObjectDisposedException>(() => pool.Rent(font));
        Assert.NotEmpty(active.Engine.CreateLayout("A", new() { FontFamily = active.Family }).Geometry);
        active.Dispose();
        Assert.Equal(0, pool.Snapshot.Contexts);
        Assert.Equal(0, pool.Snapshot.RetainedFontBytes);
        Assert.Throws<ObjectDisposedException>(() => active.Engine.CreateLayout("A"));
    }

    /// <summary>Use limits discard native caches without invalidating completed outlines.</summary>
    [Fact]
    public void ContextsRecycleAfterUseLimit()
    {
        byte[] font = Font("DejaVuSans.ttf");
        using var pool = new ParleyUnicodeContextPool2D(maximumUses: 2);
        var source = new ParleyUnicodeGlyphSource2D(font, new(), pool);
        IReadOnlyList<GlyphShape2D?> preserved = source.LoadRange(64, 32);
        source.LoadRange(96, 32);
        Assert.Equal(0, pool.Snapshot.Contexts);
        source.LoadRange(160, 32);
        Assert.Equal(2, pool.Snapshot.Registrations);
        Assert.Same(preserved, source.LoadRange(64, 32));
        Compare(preserved, Uncached(font, new(), 64));
    }

    /// <summary>A failed range discards its borrowed context even before the normal use limit.</summary>
    [Fact]
    public void FailedRangeDoesNotPoisonAReusedContext()
    {
        byte[] font = Font("DejaVuSans.ttf");
        using var pool = new ParleyUnicodeContextPool2D();
        var source = new ParleyUnicodeGlyphSource2D(font, new(), pool);
        source.LoadRange(64, 32);
        var invalid = new ParleyUnicodeGlyphSource2D(font, new() { Locale = "not a tag" }, pool);
        Assert.Throws<ArgumentException>(() => invalid.LoadRange(64, 32));
        Assert.Equal(0, pool.Snapshot.Contexts);
        Compare(source.LoadRange(96, 32), Uncached(font, new(), 96));
        Assert.Equal(2, pool.Snapshot.Registrations);
        Assert.Equal(0, pool.Snapshot.ActiveContexts);
    }

    /// <summary>Requests larger than Text's block limit preserve shapes without retaining their native caches.</summary>
    [Fact]
    public void LargeRangeDoesNotRetainItsContext()
    {
        byte[] font = Font("DejaVuSans.ttf");
        using var pool = new ParleyUnicodeContextPool2D();
        var source = new ParleyUnicodeGlyphSource2D(font, new(), pool);
        IReadOnlyList<GlyphShape2D?> shapes = source.LoadRange(0, 257);
        Assert.Equal(257, shapes.Count);
        Assert.Equal(Uncached(font, new(), 64)[1]!.Outline.Segments, shapes['A']!.Outline.Segments);
        Assert.Equal(0, pool.Snapshot.Contexts);
        Assert.Equal(0, pool.Snapshot.RetainedFontBytes);
        Assert.Same(shapes, source.LoadRange(0, 257));
        Assert.Equal(1, pool.Snapshot.Registrations);
    }

    /// <summary>Atlas cells must use isolated glyphs even when neighboring code points can join.</summary>
    /// <param name="fontName">One of the plain, color, or variable font fixtures.</param>
    /// <param name="first">First code point, including invalid or unsupported cases.</param>
    /// <param name="count">Number of consecutive cells to check.</param>
    [Theory]
    [InlineData("DejaVuSans.ttf", 0, 33)]
    [InlineData("DejaVuSans.ttf", 0x40, 32)]
    [InlineData("DejaVuSans.ttf", 0x620, 32)]
    [InlineData("DejaVuSans.ttf", 0x300, 16)]
    [InlineData("DejaVuSans.ttf", 0x1F600, 4)]
    [InlineData("DejaVuSans.ttf", 0xD7FF, 3)]
    [InlineData("ColorFontTest.ttf", 0xF0500, 1)]
    [InlineData("ParleyVariableOutline.ttf", 64, 5)]
    public void IsolatedGlyphsMatchStandaloneLayouts(string fontName, int first, int count)
    {
        byte[] font = Font(fontName);
        using var engine = new ParleyTextEngine2D();
        var settings = new ParleyTextOptions2D
        {
            FontFamily = engine.AddFont(font),
            FontSize = 32,
            Locale = "en",
            FontFeatures = [new("liga", 0)],
            FontVariations = fontName == "ParleyVariableOutline.ttf" ? [new("wght", 900)] : [],
        };
        using var pool = new ParleyUnicodeContextPool2D();
        var source = new ParleyUnicodeGlyphSource2D(font, settings with { FontSize = 12 }, pool);
        IReadOnlyList<GlyphShape2D?> actual = source.LoadRange(first, count);
        var expected = new GlyphShape2D?[count];
        for (int i = 0; i < count; i++)
        {
            if (!Rune.TryCreate(first + i, out Rune scalar) || Rune.IsControl(scalar))
            {
                continue;
            }

            ParleyTextLayout2D layout = engine.CreateDetailedLayout(scalar.ToString(), settings);
            if (layout.Glyphs.Count == 1 && layout.Glyphs[0].GlyphId != 0 && !layout.Glyphs[0].IsColor
                && layout.Layout.Geometry.Count == 1 && layout.Layout.Geometry[0].Glyph is { } glyph)
            {
                expected[i] = glyph.Shape;
            }
        }

        Compare(actual, expected);
    }

    /// <summary>Successive evictions must keep recently added ranges and discard the oldest.</summary>
    [Fact]
    public void FullRangeCacheRetainsNewlyAddedRanges()
    {
        using var pool = new ParleyUnicodeContextPool2D(maximumUses: 512);
        var source = new ParleyUnicodeGlyphSource2D(Font("DejaVuSans.ttf"), new(), pool);
        IReadOnlyList<GlyphShape2D?> oldest = source.LoadRange(32, 1);
        for (int scalar = 33; scalar < 288; scalar++)
        {
            source.LoadRange(scalar, 1);
        }

        IReadOnlyList<GlyphShape2D?> inserted = source.LoadRange(288, 1);
        source.LoadRange(289, 1);
        Assert.Same(inserted, source.LoadRange(288, 1));
        Assert.NotSame(oldest, source.LoadRange(32, 1));
    }

    private static byte[] Font(string name) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fonts", name));

    private static IReadOnlyList<GlyphShape2D?> Uncached(byte[] font, ParleyTextOptions2D options, int first)
    {
        using var pool = new ParleyUnicodeContextPool2D(maximumFontBytes: 0);
        return new ParleyUnicodeGlyphSource2D(font, options, pool).LoadRange(first, 32);
    }

    private static void Compare(IReadOnlyList<GlyphShape2D?> actual, IReadOnlyList<GlyphShape2D?> expected)
    {
        Assert.Equal(expected.Count, actual.Count);
        for (int index = 0; index < actual.Count; index++)
        {
            if (expected[index] is { } shape)
            {
                Assert.NotNull(actual[index]);
                Assert.Equal(shape.Rule, actual[index]!.Rule);
                Assert.Equal(shape.Outline.Segments, actual[index]!.Outline.Segments);
            }
            else
            {
                Assert.Null(actual[index]);
            }
        }
    }
}
