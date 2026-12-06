using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Xunit;
using Graph = Lumyte.Graphics.Pipelines.GraphicsPipelineBuilder;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Blend admission keeps unsupported targets/adapters from allocating or silently using source-over.</summary>
public sealed class LayerBlendAdmissionTests
{
    /// <summary>Typed builtin analysis rejects a non-Sampled backdrop target before GPU allocation.</summary>
    [Fact]
    public void BlendRequiresSampledParent()
    {
        var canvas = new RenderGraphCanvas2D();
        canvas.Begin();
        canvas.BeginBlendLayer(new(0, 0, 16, 16), 0.5f, CompositeMode2D.Multiply);
        canvas.FillRect(new(0, 0, 16, 16), new Lumyte.Mathematics.Colors.SRgba<float>(1, 0, 0, 1));
        canvas.EndOpacityLayer();
        RenderGraphDrawList2D draw = canvas.End();
        var target = new DrawingTargetInfo2D { Description = new() { Width = 16, Height = 16, Format = TextureFormat.Rgba16Float, Usage = TextureUsage.RenderAttachment } };
        var capabilities = new DeviceCaps { MaxTextureDimension2D = 4096, MaxBufferSize = 1048576, MaxStorageBufferBindingSize = 1048576 };
        Assert.Throws<ArgumentException>(() => DrawingStages.InputStage(draw, target, capabilities));
        Assert.NotNull(DrawingStages.InputStage(draw, target with { Description = target.Description with { Usage = TextureUsage.RenderAttachment | TextureUsage.Sampled } }, capabilities));
    }

    /// <summary>The legacy callback adapter rejects blend modes before native preparation instead of ignoring them.</summary>
    /// <returns>Deterministic explicit unsupported-pipeline rejection.</returns>
    [Fact]
    public async Task LegacyBlendRejectsBeforeGpuAsync()
    {
        var device = new DispatchDevice();
        using var graph = new Graph(device);
        var canvas = new RenderGraphCanvas2D();
        canvas.Begin();
        canvas.BeginBlendLayer(new(0, 0, 16, 16), 1, CompositeMode2D.Screen);
        canvas.EndOpacityLayer();
        var description = new TextureDesc { Width = 16, Height = 16, Format = TextureFormat.Rgba16Float, Usage = TextureUsage.RenderAttachment | TextureUsage.Sampled };
        var target = new RenderTargetBinding2D { Texture = graph.CreateTexture(description), Description = description };
        using var renderer = new RenderGraphRenderer2D(DrawingCommandRenderers2D.CreateDefault(), canvas.End(), target, new(graph));
        await Assert.ThrowsAsync<NotSupportedException>(() => graph.Append2D(renderer).AsTask());
    }
}
