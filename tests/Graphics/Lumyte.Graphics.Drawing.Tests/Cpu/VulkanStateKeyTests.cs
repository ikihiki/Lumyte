using System.Reflection;
using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.Graphics.Drawing.Tests;

/// <summary>Checks every state field participates in cache identity and snapshots detach caller collections.</summary>
public sealed partial class VulkanStateKeyTests
{
    /// <summary>Checks structural identity against independently changed public fields, including signed zero.</summary>
    [Fact]
    public void EveryStateFieldAndColorOrderAffectsIdentity()
    {
        var state = new GraphicsRenderStateDesc { Topology = PrimitiveTopology.TriangleStrip, StripIndexFormat = IndexFormat.Uint16, ColorTargets = new ColorBlendStateDesc[] { new(), new() { BlendEnable = true } } };
        object baseline = Key(state);
        Assert.NotEqual(baseline, Key(state with { StripIndexFormat = null }));
        Assert.NotEqual(baseline, Key(state with { ColorTargets = Array.Empty<ColorBlendStateDesc>() }));
        object equivalent = Key(state with { Rasterization = state.Rasterization with { }, DepthStencil = state.DepthStencil with { Front = state.DepthStencil.Front with { }, Back = state.DepthStencil.Back with { } }, ColorTargets = state.ColorTargets.Select(c => c with { Color = c.Color with { }, Alpha = c.Alpha with { } }).ToArray() });
        Assert.Equal(baseline, equivalent);
        Assert.Equal(baseline.GetHashCode(), equivalent.GetHashCode());
        Assert.NotEqual(baseline, Key(state with { ColorTargets = state.ColorTargets.Take(1).ToArray() }));
        var cache = new Dictionary<object, int> { [baseline] = 1 };
        cache[equivalent] = 2;
        Assert.Single(cache);
        Assert.Equal(2, cache[baseline]);
        int count = 0;
        foreach (GraphicsRenderStateDesc changed in Variants(state).Cast<GraphicsRenderStateDesc>())
        {
            object changedKey = Key(changed);
            Assert.NotEqual(baseline, changedKey);
            cache.Add(changedKey, count + 3);
            count++;
        }

        Assert.Equal(count + 1, cache.Count);
        Assert.True(count >= 30, $"Only {count} state mutations checked.");
        Assert.NotEqual(baseline, Key(state with { ColorTargets = state.ColorTargets.Reverse().ToArray() }));
        Assert.NotEqual(baseline, Key(state with { Rasterization = state.Rasterization with { DepthBiasSlope = -0.0f } }));
        Assert.NotEqual(baseline, Key(state with { Rasterization = state.Rasterization with { DepthBiasClamp = -0.0f } }));
    }

    /// <summary>Preserves immutable snapshot identity after a caller replaces a color target.</summary>
    [Fact]
    public void SnapshotDetachesCollectionAndRejectsNonfiniteBias()
    {
        ColorBlendStateDesc[] targets = [new()];
        var state = new GraphicsRenderStateDesc { ColorTargets = targets };
        object snapshot = Snapshot(state);
        object captured = snapshot.GetType().GetProperty("Key")!.GetValue(snapshot)!;
        GraphicsRenderStateDesc capturedDesc = Assert.IsType<GraphicsRenderStateDesc>(snapshot.GetType().GetProperty("Desc")!.GetValue(snapshot));
        targets[0] = new() { WriteMask = 0 };
        Assert.Equal(ColorWriteMask.All, capturedDesc.ColorTargets[0].WriteMask);
        Assert.Equal(captured, Key(new() { ColorTargets = new ColorBlendStateDesc[] { new() } }));
        Assert.NotEqual(captured, Key(state));
        Assert.Throws<TargetInvocationException>(() => Key(state with { Rasterization = new() { DepthBiasSlope = float.NaN } }));
        Assert.Throws<TargetInvocationException>(() => Key(state with { Rasterization = new() { DepthBiasClamp = float.PositiveInfinity } }));
    }
}
