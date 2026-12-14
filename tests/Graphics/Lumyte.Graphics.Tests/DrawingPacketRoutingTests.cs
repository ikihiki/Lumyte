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

    /// <summary>A compact run works even when the five ordinary arena allocations would exceed the budget.</summary>
    [Fact]
    public void CompactRunDoesNotReserveOrdinaryPages()
    {
        using var fixture = new Fixture { Maximum = 96 * 1024 };
        for (int index = 2; index < 8; index++)
        {
            fixture.Viewport.Insert(index, fixture.Content(), new(0, 0, 4, 4));
        }

        fixture.Frame();
        Assert.Equal(8, fixture.State.CachedPackets);
        Assert.Equal(8, fixture.State.CompilationCount);
        long retained = fixture.Retained;
        fixture.Maximum = retained;
        fixture.Viewport.SetCamera(new(0.25, 0, 1));
        fixture.Frame();
        Assert.Equal(1, fixture.State.RunPlanReuseCount);
        Assert.Equal(retained, fixture.Retained);
        fixture.Dispose();
        Assert.Equal(0, fixture.Retained);
    }

    /// <summary>Non-power-of-two records remain aligned, with one reclaimable spare after peaks.</summary>
    [Fact]
    public void ArenaReusesAlignedRangesAndReclaimsPeakStorage()
    {
        long bytes = 0;
        var storage = new GraphicsRendererStorage(size => bytes += size, size => bytes -= size);
        long initialBytes = bytes;
        using var arena = new DrawingBufferArena2D<MemoryStream>(storage, 144, 8192, 256, _ => new(), preferredBytes: 4608);
        using DrawingBufferArena2D<MemoryStream>.Range first = arena.Rent(1);
        using DrawingBufferArena2D<MemoryStream>.Range second = arena.Rent(1);
        Assert.Same(first.Page, second.Page);
        Assert.Equal(16UL, second.Offset);
        Assert.Equal(0UL, (second.Offset * 144) % 256);
        using DrawingBufferArena2D<MemoryStream>.Range peak = arena.Rent(32);
        using DrawingBufferArena2D<MemoryStream>.Range oversized = arena.Rent(33);
        Assert.Equal(3, arena.PageCount);
        oversized.Dispose();
        Assert.False(oversized.Page.Buffer.CanRead);
        first.Dispose();
        second.Dispose();
        peak.Dispose();
        Assert.Equal(1, arena.PageCount);
        Assert.Equal(initialBytes + 4608 + 128, bytes);
        using DrawingBufferArena2D<MemoryStream>.Range reused = arena.Rent(32);
        Assert.Same(first.Page, reused.Page);
        arena.TrimSpare();
        Assert.True(reused.Page.Buffer.CanRead);
        reused.Dispose();
        arena.TrimSpare();
        Assert.False(reused.Page.Buffer.CanRead);
        Assert.Equal(initialBytes, bytes);
        storage.Release();
        Assert.Equal(0, bytes);
    }

    /// <summary>Aborted allocations restore the recording budget. Late range disposal is safe.</summary>
    [Fact]
    public void ArenaRestoresBudgetOnFailureAndLateRelease()
    {
        long bytes = 0;
        var storage = new GraphicsRendererStorage(size => bytes += size, size => bytes -= size);
        long initialBytes = bytes;
        using var arena = new DrawingBufferArena2D<MemoryStream>(storage, 16, 128, 1, count => count > 4 ? throw new InvalidOperationException() : new(), preferredBytes: 64);
        Assert.Throws<NotSupportedException>(() => arena.Rent(9));
        Assert.Throws<InvalidOperationException>(() => arena.Rent(5));
        Assert.Equal(initialBytes, bytes);
        using DrawingBufferArena2D<MemoryStream>.Range live = arena.Rent(2);
        arena.Dispose();
        live.Dispose();
        Assert.Equal(initialBytes, bytes);
        Assert.Throws<ObjectDisposedException>(() => arena.Rent(1));
        storage.Release();
        Assert.Equal(0, bytes);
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

        internal Fixture()
        {
            _resources = new(_device);
            var description = new TextureDesc { Width = 32, Height = 32, Format = TextureFormat.Rgba16Float, Usage = TextureUsage.RenderAttachment };
            _target = _device.CreateTexture(description);
            _description = new() { Description = description, Image = new(_target, TextureState.ColorAttachment, new(PipelineStage.ColorOutput, ResourceAccess.ColorRead | ResourceAccess.ColorWrite)), LoadOp = AttachmentLoadOp.Load };
            _atlas = _device.CreateTexture(new() { Width = 8, Height = 8, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.Sampled });
            _view = _atlas.CreateView();
            _sampler = _device.CreateSampler(new() { MinFilter = FilterMode.Linear, MagFilter = FilterMode.Linear, MipmapFilter = FilterMode.Nearest, AddressU = AddressMode.ClampToEdge, AddressV = AddressMode.ClampToEdge, LodMaxClamp = 0 });
            _owner = new(Reserve, bytes => Retained -= bytes);
            State = new(_owner, new(DrawingPipelineComponents2D.Standard, [], []));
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
            canvas.FillRect(new(0, 0, 4, 4), PaintGraph2D.DistanceField(pattern, 4, PaintGraph2D.Solid(new(1, 0, 0, 0.5f)), DistanceFieldMode2D.Mtsdf, new DistanceFieldDrawOptions2D() { Sampler = _sampler, ImmutableContent = true }));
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
