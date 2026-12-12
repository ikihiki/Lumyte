using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Benchmarks.Testing;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.Pipelines;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks packet run reuse and bounded reference metadata without GPU execution.</summary>
public sealed class DrawingPacketRoutingTests
{
    /// <summary>Camera changes reuse the compiled packet sequence and its stream/view declarations.</summary>
    [Fact]
    public void PlacementOnlyFramesReuseRunPlansAtTheExistingBudget()
    {
        using var fixture = new Fixture();
        fixture.Frame();
        Assert.Equal(2, fixture.State.CompilationCount);
        Assert.Equal(1, fixture.State.RunPlanBuildCount);
        long retained = fixture.Retained;
        fixture.Maximum = retained;
        for (int index = 0; index < 8; index++)
        {
            fixture.Viewport.SetCamera(new(index * 0.1, 0, 1));
            fixture.Frame();
        }

        Assert.Equal(2, fixture.State.CompilationCount);
        Assert.Equal(1, fixture.State.RunPlanBuildCount);
        Assert.Equal(8, fixture.State.RunPlanReuseCount);
        Assert.Equal(retained, fixture.Retained);
        Assert.InRange(fixture.State.CachedRunPlanBytes, 1, fixture.State.CachedPackets * 256L);
    }

    /// <summary>Visibility, painter order and replacement invalidate only the affected packet sequences.</summary>
    [Fact]
    public void MembershipChangesRefreshRunReferencesWithoutRecompilingStablePackets()
    {
        using var fixture = new Fixture();
        fixture.Frame();
        long compiled = fixture.State.CompilationCount;
        fixture.Scene.Move(fixture.Nodes[1], fixture.Viewport.Node, 0);
        fixture.Frame();
        Assert.Equal(2, fixture.State.RunPlanBuildCount);
        Assert.Equal(compiled, fixture.State.CompilationCount);
        fixture.Scene.SetVisible(fixture.Nodes[0], false);
        fixture.Frame();
        Assert.Equal(3, fixture.State.RunPlanBuildCount);
        fixture.Scene.SetVisible(fixture.Nodes[0], true);
        fixture.Frame();
        Assert.Equal(4, fixture.State.RunPlanBuildCount);
        fixture.Viewport.ReplaceContent(fixture.Nodes[0], fixture.Content(), new(0, 0, 4, 4));
        fixture.Frame();
        Assert.Equal(compiled + 1, fixture.State.CompilationCount);
        Assert.InRange(fixture.State.CachedRunPlanBytes, 1, fixture.State.CachedPackets * 256L);
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillRect(new(0, 0, 4, 4), PaintGraph2D.Solid(new(0, 1, 0, 0.5f)));
        fixture.Viewport.ReplaceContent(fixture.Nodes[0], canvas.End(), new(0, 0, 4, 4));
        fixture.Frame();
        Assert.Equal(1, fixture.State.CachedPackets);
        foreach (DrawingNodeId2D node in fixture.Nodes)
        {
            fixture.Scene.Remove(node);
        }

        fixture.Frame();
        Assert.Equal(0, fixture.State.CachedPackets);
        Assert.Equal(0, fixture.State.CachedRunPlans);
        Assert.Equal(0, fixture.State.CachedRunPlanBytes);
        fixture.Dispose();
        Assert.Equal(0, fixture.Retained);
    }

    /// <summary>Page membership and order changes retain the table and its immutable payloads.</summary>
    [Fact]
    public void CohortsSurviveVisibilityAndOrderChangesUntilContentReplacement()
    {
        using var fixture = new Fixture();
        fixture.Frame();
        Assert.Equal(1, fixture.State.CachedBatchCohorts);
        Assert.Equal(1, fixture.State.BatchBuildCount);
        long retained = fixture.State.RetainedBatchBytes;
        fixture.Scene.SetVisible(fixture.Nodes[0], false);
        fixture.Frame();
        fixture.Scene.SetVisible(fixture.Nodes[0], true);
        fixture.Scene.Move(fixture.Nodes[1], fixture.Viewport.Node, 0);
        fixture.Frame();
        Assert.Equal(1, fixture.State.BatchBuildCount);
        Assert.Equal(retained, fixture.State.RetainedBatchBytes);
        fixture.Viewport.ReplaceContent(fixture.Nodes[1], fixture.Content(), new(0, 0, 4, 4));
        fixture.Frame();
        Assert.Equal(2, fixture.State.BatchBuildCount);
        Assert.Equal(1, fixture.State.CachedBatchCohorts);
        foreach (DrawingNodeId2D node in fixture.Nodes)
        {
            fixture.Scene.Remove(node);
        }

        fixture.Frame();
        Assert.Equal(0, fixture.State.CachedBatchCohorts);
        Assert.Equal(0, fixture.State.RetainedBatchBytes);
    }

    /// <summary>Zero or small optional budgets preserve the original packet path.</summary>
    /// <param name="batchBytes">The optional cohort byte limit.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1024)]
    public void SmallBatchBudgetsFallBackWithoutLosingMandatoryPackets(long batchBytes)
    {
        using var fixture = new Fixture(batchBytes);
        fixture.Frame();
        Assert.Equal(2, fixture.State.CachedPackets);
        Assert.Equal(0, fixture.State.CachedBatchCohorts);
        Assert.Equal(0, fixture.State.BatchBuildCount);
        Assert.InRange(fixture.State.RetainedBatchBytes, 0, batchBytes);
        long retained = fixture.Retained;
        fixture.Maximum = retained;
        fixture.Viewport.SetCamera(new(0.25, 0.5, 1));
        fixture.Frame();
        Assert.Equal(retained, fixture.Retained);
        Assert.Equal(2, fixture.State.CompilationCount);
    }

    /// <summary>Old optional metadata can be reclaimed before mandatory packet preparation fails.</summary>
    [Fact]
    public void MandatoryPreparationReclaimsOptionalSourcesAtThePageOnlyBudget()
    {
        long pageOnly;
        using (var baseline = new Fixture(0))
        {
            baseline.Frame();
            pageOnly = baseline.Retained;
        }

        using var fixture = new Fixture();
        fixture.Maximum = pageOnly;
        fixture.Frame();
        Assert.Equal(2, fixture.State.CachedPackets);
        Assert.InRange(fixture.Retained, 0, pageOnly);
        Assert.Equal(0, fixture.State.CachedBatchCohorts);
    }

    /// <summary>Previously retained cohorts are reclaimed before preparing a newly visible packet.</summary>
    [Fact]
    public void MandatoryNewPacketReclaimsWarmCohortsAtThePageOnlyBudget()
    {
        long pageOnly;
        using (var baseline = new Fixture(0))
        {
            baseline.Frame();
            baseline.Viewport.Insert(2, baseline.Content(), new(0, 0, 4, 4));
            baseline.Frame();
            pageOnly = baseline.Retained;
        }

        using var fixture = new Fixture();
        fixture.Frame();
        Assert.Equal(1, fixture.State.CachedBatchCohorts);
        fixture.Maximum = pageOnly;
        fixture.Viewport.Insert(2, fixture.Content(), new(0, 0, 4, 4));
        fixture.Frame();
        Assert.Equal(3, fixture.State.CachedPackets);
        Assert.Equal(0, fixture.State.CachedBatchCohorts);
        Assert.InRange(fixture.Retained, 0, pageOnly);
    }

    private sealed class Fixture : IDisposable
    {
        private readonly CpuGraphicsDevice _device = new();
        private readonly DrawingPipelineResources2D _resources;
        private readonly IGraphicsTexture _target;
        private readonly IGraphicsTexture _atlas;
        private readonly IGraphicsTextureView _view;
        private readonly IGraphicsSampler _sampler;
        private readonly DrawingTarget2D _description;
        private readonly GraphicsRendererStorage _owner;
        private bool _disposed;

        internal Fixture(long? batchBytes = null)
        {
            _resources = new(_device);
            var description = new TextureDesc { Width = 32, Height = 32, Format = TextureFormat.Rgba16Float, Usage = TextureUsage.RenderAttachment };
            _target = _device.CreateTexture(description);
            _description = new() { Description = description, Image = new(_target, TextureState.ColorAttachment, new(PipelineStage.ColorOutput, ResourceAccess.ColorRead | ResourceAccess.ColorWrite)), LoadOp = AttachmentLoadOp.Load };
            _atlas = _device.CreateTexture(new() { Width = 8, Height = 8, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.Sampled });
            _view = _atlas.CreateView();
            _sampler = _device.CreateSampler(new() { MinFilter = FilterMode.Linear, MagFilter = FilterMode.Linear, MipmapFilter = FilterMode.Nearest, AddressU = AddressMode.ClampToEdge, AddressV = AddressMode.ClampToEdge, LodMaxClamp = 0 });
            _owner = new(Reserve, bytes => Retained -= bytes);
            State = new(_owner, new(DrawingPipelineComponents2D.Standard, [], []), batchBytes);
            Viewport = Scene.AddViewport(Scene.Root, 0, new(0, 0, 32, 32));
            Nodes = [Viewport.Insert(0, Content(), new(0, 0, 4, 4)), Viewport.Insert(1, Content(), new(0, 0, 4, 4))];
            Viewport.SetWorldOffset(Nodes[1], new(2, 1));
        }

        internal DrawingPacketCommandBuffer2D State { get; }

        internal DrawingScene2D Scene { get; } = new();

        internal DrawingViewport2D Viewport { get; }

        internal DrawingNodeId2D[] Nodes { get; }

        internal long Retained { get; private set; }

        internal long Maximum { get; set; } = long.MaxValue;

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            State.Dispose();
            _owner.Release();
            Scene.Dispose();
            _resources.Dispose();
            _sampler.Dispose();
            _view.Dispose();
            _atlas.Dispose();
            _target.Dispose();
            _device.Dispose();
        }

        internal DrawList2D Content()
        {
            var canvas = new Canvas2D();
            canvas.Begin();
            var pattern = new ImagePattern2D { View = _view, Source = new(0, 0, 4, 4), PatternToLocal = Matrix3x2.Identity };
            canvas.FillRect(new(0, 0, 4, 4), PaintGraph2D.DistanceField(pattern, 4, PaintGraph2D.Solid(new(1, 0, 0, 0.5f)), DistanceFieldMode2D.Mtsdf, new() { Sampler = _sampler, ImmutableContent = true }));
            return canvas.End();
        }

        internal void Frame()
        {
            using DrawingSceneReadLease2D read = Scene.Borrow();
            using var builder = new GraphicsPipelineBuilder(_device);
            State.Append(builder, new(Scene, ((IDrawingSceneSource2D)read).Entries), _description, _resources, _device.Caps, default);
        }

        private void Reserve(long bytes)
        {
            if (Retained + bytes > Maximum)
            {
                throw GraphicsResidentBudget.Exceeded();
            }

            Retained += bytes;
        }
    }
}
