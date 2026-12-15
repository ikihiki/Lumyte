using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.Graphics.Direct3D12.Tests;

/// <summary>Category-specific test cases.</summary>
public sealed partial class PipelineKeyTests
{
    /// <summary>Checks KeysAreUnmanagedAndBounded.</summary>
    [Fact]
    public void KeysAreUnmanagedAndBounded()
    {
        Assert.Equal(64, Size<RenderStateKey>());
        Assert.True(Size<PipelineVariantKey>() <= 72);
        for (int n = 0; n <= 8; n++)
        {
            var state = GraphicsRenderStateDesc.ForColorTargets(n);
            RenderStateKey key = PipelineValidation.State(state, _caps).Key;
            Assert.Equal(key, PipelineValidation.State(GraphicsRenderStateDesc.ForColorTargets(n), _caps).Key);
            Assert.Equal(key.GetHashCode(), new RenderStateKey(state).GetHashCode());
            if (n > 0)
            {
                Assert.NotEqual(key, new RenderStateKey(GraphicsRenderStateDesc.ForColorTargets(n - 1)));
            }
        }

        Assert.Throws<NotSupportedException>(() => PipelineValidation.State(GraphicsRenderStateDesc.ForColorTargets(9), _caps));
        Assert.Throws<NotSupportedException>(() => PipelineValidation.State(GraphicsRenderStateDesc.ForColorTargets(2), _caps with { MaxColorAttachments = 1 }));
        Assert.Throws<NotSupportedException>(() => PipelineVariantKey.Create(default, new TextureFormat[9], null));
    }

    /// <summary>Checks EveryDescriptorFieldIncludingInactiveValuesChangesIdentity.</summary>
    [Fact]
    public void EveryDescriptorFieldIncludingInactiveValuesChangesIdentity()
    {
        var baseline = GraphicsRenderStateDesc.ForColorTargets(1);
        foreach (GraphicsRenderStateDesc changed in Variants(baseline))
        {
            RenderStateKey original = new(baseline);
            RenderStateKey key = new(changed);
            Assert.NotEqual(original, key);
            Assert.Equal(key, new RenderStateKey(changed));
            Assert.Equal(key.GetHashCode(), new RenderStateKey(changed).GetHashCode());
        }
    }

    /// <summary>Checks SnapshotIsIndependentAndOrderIsSignificant.</summary>
    [Fact]
    public void SnapshotIsIndependentAndOrderIsSignificant()
    {
        var colors = new List<ColorBlendStateDesc> { new(), new() { BlendEnable = true } };
        RenderStateSnapshot snapshot = PipelineValidation.State(new() { ColorTargets = colors }, _caps);
        RenderStateKey original = snapshot.Key;
        colors.Reverse();
        Assert.NotEqual(original, new RenderStateKey(new() { ColorTargets = colors }));
        colors.Clear();
        Assert.Equal(2, snapshot.Desc.ColorTargets.Count);
        Assert.False(snapshot.Desc.ColorTargets[0].BlendEnable);
        Assert.Equal(original, new RenderStateKey(snapshot.Desc));
        var dictionary = new Dictionary<RenderStateKey, int>(new CollisionComparer());
        dictionary.Add(original, 1);
        RenderStateKey other = new(snapshot.Desc with { SampleMask = 0 });
        dictionary.Add(other, 2);
        Assert.Equal(1, dictionary[new(snapshot.Desc)]);
        Assert.Equal(2, dictionary[other]);
    }

    /// <summary>Checks FormatsCountsAndDepthPresenceAreExact.</summary>
    [Fact]
    public void FormatsCountsAndDepthPresenceAreExact()
    {
        PipelineVariantKey Key(TextureFormat[] formats, TextureFormat? depth = null) => PipelineVariantKey.Create(default, formats, depth);
        Assert.NotEqual(Key([]), Key([TextureFormat.Rgba8Unorm]));
        Assert.NotEqual(Key([TextureFormat.Rgba8Unorm, TextureFormat.R8Unorm]), Key([TextureFormat.R8Unorm, TextureFormat.Rgba8Unorm]));
        Assert.NotEqual(Key([]), Key([], TextureFormat.Rgba8Unorm));
        foreach (TextureFormat f in Enum.GetValues<TextureFormat>())
        {
            Assert.True((uint)f < 16);
            Assert.NotEqual(Key([], f), Key([f]));
        }

        for (int n = 0; n <= 8; n++)
        {
            var formats = new TextureFormat[n];
            PipelineVariantKey key = Key(formats);
            Assert.Equal(key, Key(new TextureFormat[n]));
            Assert.Equal(key.GetHashCode(), Key(new TextureFormat[n]).GetHashCode());
            if (n > 0)
            {
                formats[n - 1] = TextureFormat.R8Unorm;
                Assert.NotEqual(key, Key(formats));
            }
        }
    }

    /// <summary>Checks NonfiniteValuesStillFailAdmission.</summary>
    [Fact]
    public void NonfiniteValuesStillFailAdmission()
    {
        foreach (float value in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
        {
            Assert.Throws<ArgumentException>(() => PipelineValidation.State(new() { Rasterization = new() { DepthBiasSlope = value } }, _caps));
            Assert.Throws<ArgumentException>(() => PipelineValidation.State(new() { Rasterization = new() { DepthBiasClamp = value } }, _caps));
        }
    }

    /// <summary>Default key hashing agrees with an explicitly encoded all-zero key.</summary>
    [Fact]
    public void DefaultKeyPreservesHashInvariant()
    {
        var zero = new RenderStateKey(new()
        {
            Topology = PrimitiveTopology.PointList,
            Rasterization = new() { DepthClipEnable = false },
            DepthStencil = new() { DepthCompare = CompareFunction.Never, Front = new() { Compare = CompareFunction.Never }, Back = new() { Compare = CompareFunction.Never }, StencilReadMask = 0, StencilWriteMask = 0 },
            SampleMask = 0,
        });
        Assert.Equal(default, zero);
        Assert.Equal(default(RenderStateKey).GetHashCode(), zero.GetHashCode());
    }

    /// <summary>Every fixed target lane contributes, including the last lane at capacity.</summary>
    [Fact]
    public void EveryTargetLaneContributes()
    {
        for (int count = 1; count <= 8; count++)
        {
            var state = GraphicsRenderStateDesc.ForColorTargets(count);
            RenderStateKey key = new(state);
            for (int lane = 0; lane < count; lane++)
            {
                ColorBlendStateDesc[] colors = state.ColorTargets.ToArray();
                colors[lane] = colors[lane] with { BlendEnable = true, WriteMask = ColorWriteMask.None };
                Assert.NotEqual(key, new RenderStateKey(state with { ColorTargets = colors }));
            }
        }
    }

    /// <summary>Warm cache lookups do not allocate a formatted state or attachment key.</summary>
    [Fact]
    public void RepeatedVariantLookupDoesNotAllocate()
    {
        var state = new RenderStateKey(GraphicsRenderStateDesc.ForColorTargets(1));
        TextureFormat[] formats = [TextureFormat.Rgba8Unorm];
        var key = PipelineVariantKey.Create(state, formats, null);
        var variants = new Dictionary<PipelineVariantKey, int> { [key] = 7 };
        for (int i = 0; i < 100; i++)
        {
            _ = variants[PipelineVariantKey.Create(state, formats, null)];
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        int sum = 0;
        for (int i = 0; i < 10000; i++)
        {
            sum += variants[PipelineVariantKey.Create(state, formats, null)];
        }

        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(70000, sum);
        Assert.Equal(0, allocated);
    }
}
