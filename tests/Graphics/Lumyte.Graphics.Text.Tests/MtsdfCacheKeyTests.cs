using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Xunit;

namespace Lumyte.Graphics.Text.Tests;

/// <summary>Checks compact source identities and conservative quantized MTSDF preparation keys.</summary>
public sealed class MtsdfCacheKeyTests
{
    /// <summary>The dictionary key has a fixed 16-byte unmanaged representation.</summary>
    [Fact]
    public void KeyContainsOnlySixteenBytes()
    {
        Assert.Equal(16, Unsafe.SizeOf<MtsdfCacheKey2D>());
        Assert.Equal(16, Marshal.SizeOf<MtsdfCacheKey2D>());
        Assert.False(RuntimeHelpers.IsReferenceOrContainsReferences<MtsdfCacheKey2D>());
    }

    /// <summary>Independent sources receive nonzero process identities even when constructed concurrently.</summary>
    [Fact]
    public void SourceIdentityIsStableAndUnique()
    {
        var sources = new Source[1024];
        Parallel.For(0, sources.Length, index => sources[index] = new());
        Assert.Equal(sources.Length, sources.Select(source => source.CacheId).Distinct().Count());
        Assert.All(sources, source => Assert.NotEqual(0ul, source.CacheId));
        Assert.True(MtsdfCacheKey2D.TryCreate(sources[0].CacheId, 64, 1, 1, out MtsdfCacheKey2D first));
        Assert.True(MtsdfCacheKey2D.TryCreate(sources[1].CacheId, 64, 1, 1, out MtsdfCacheKey2D second));
        Assert.NotEqual(first, second);
        Assert.Equal(first.SourceId, sources[0].CacheId);
    }

    /// <summary>Pure rotations and translation roundoff share the same resolution and distance bucket.</summary>
    [Fact]
    public void RotationAndTinyDistanceDifferencesReuseKeys()
    {
        Assert.True(MtsdfCacheKey2D.TryCreate(1, 64, 1, 2 / 1.03125f, out MtsdfCacheKey2D expected));
        for (int index = 0; index < 720; index++)
        {
            Matrix3x2 transform = Matrix3x2.CreateRotation(index * 0.017f) * Matrix3x2.CreateTranslation(index, -index);
            float density = MathF.Sqrt((transform.M11 * transform.M11) + (transform.M12 * transform.M12));
            float radius = MathF.BitIncrement(2 / 1.03125f);
            Assert.True(MtsdfCacheKey2D.TryCreate(1, 64, density, radius, out MtsdfCacheKey2D actual));
            Assert.Equal(expected, actual);
            Assert.True(actual.GenerationScale >= density);
            Assert.True(actual.GenerationRange >= Math.Max(8, (2 * radius * actual.GenerationScale) + 4));
        }
    }

    /// <summary>Quantization never understates density or halo range, including bucket edges.</summary>
    [Fact]
    public void GenerationUsesConservativeCanonicalValues()
    {
        for (int index = 1; index <= 4096; index++)
        {
            float density = index / 256f;
            float radius = index / 128f;
            Assert.True(MtsdfCacheKey2D.TryCreate(1, 0, density, radius, out MtsdfCacheKey2D key));
            Assert.True(key.GenerationScale >= density);
            Assert.True(key.GenerationScale <= density * 2);
            Assert.True(key.GenerationRange >= Math.Max(8, (2 * radius * key.GenerationScale) + 4));
        }

        Assert.True(MtsdfCacheKey2D.TryCreate(1, 64, 1, 1, out MtsdfCacheKey2D first));
        Assert.True(MtsdfCacheKey2D.TryCreate(1, 96, 1, 1, out MtsdfCacheKey2D block));
        Assert.True(MtsdfCacheKey2D.TryCreate(1, 64, 2, 1, out MtsdfCacheKey2D resolution));
        Assert.True(MtsdfCacheKey2D.TryCreate(1, 64, 1, 8, out MtsdfCacheKey2D range));
        Assert.NotEqual(first, block);
        Assert.NotEqual(first, resolution);
        Assert.NotEqual(first, range);
    }

    /// <summary>Unrepresentable requests use the existing path fallback instead of colliding with another key.</summary>
    /// <param name="density">The requested physical pixels per local unit.</param>
    /// <param name="radius">The requested local halo radius.</param>
    [Theory]
    [InlineData(0, 1)]
    [InlineData(-1, 1)]
    [InlineData(float.NaN, 1)]
    [InlineData(float.PositiveInfinity, 1)]
    [InlineData(float.MaxValue, 1)]
    [InlineData(1, -1)]
    [InlineData(1, float.PositiveInfinity)]
    [InlineData(1, float.MaxValue)]
    public void InvalidOrOverflowingRequestsAreNotAdmitted(float density, float radius)
        => Assert.False(MtsdfCacheKey2D.TryCreate(1, 0, density, radius, out _));

    private sealed class Source : UnicodeGlyphSource2D
    {
        public override IReadOnlyList<GlyphShape2D?> LoadRange(int firstScalar, int count) => new GlyphShape2D?[count];
    }
}
