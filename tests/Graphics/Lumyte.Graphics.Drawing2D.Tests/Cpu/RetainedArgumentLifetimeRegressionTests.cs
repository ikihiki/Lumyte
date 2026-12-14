using Lumyte.Graphics.Abstractions;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Exercises physical whole-table dependencies after independent retained asset eviction.</summary>
public sealed partial class RetainedArgumentLifetimeRegressionTests
{
    /// <summary>Evicting one asset cannot leave a disposed buffer in another asset's table.</summary>
    /// <param name="assetLimit">The idle asset limit.</param>
    /// <param name="byteLimit">The independent finite memory limit.</param>
    /// <param name="residentAssets">The number of assets that fit the finite shared ownership budget.</param>
    /// <returns>The asynchronous test completion.</returns>
    [Theory]
    [InlineData(1, 67108864, 1)]
    [InlineData(512, 4112, 1)]
    public async Task PartialIdleEvictionPreservesEveryPhysicalBindingAsync(int assetLimit, long byteLimit, int residentAssets)
    {
        var device = new TrackedDevice();
        using var renderer = new Renderer2D(device, DrawingCommandRenderers2D.CreateDefault(), retentionOptions: new() { MaxCachedAssets = assetLimit, MaxCachedBytes = byteLimit, MaxFramesInFlight = 1 });
        using var texture = new DispatchTexture();
        using IGraphicsTextureView view = texture.CreateView();
        using var scene = new DrawingScene2D();
        for (int i = 0; i < 2; i++)
        {
            var canvas = new Canvas2D();
            canvas.Begin();
            canvas.FillRect(new(i, 0, 1, 1), new SRgba<float>(1, 0, 0, 1));
            scene.Insert(scene.Root, i, canvas.End());
        }

        using DrawingSceneReadLease2D source = scene.Borrow();
        for (int iteration = 0; iteration < 4; iteration++)
        {
            using PreparedDrawingFrame2D frame = await renderer.PrepareAsync(source, new() { View = view });
            await Assert.ThrowsAsync<InvalidOperationException>(async () => await renderer.PrepareAsync(source, new() { View = view }));
            using var commands = new ProfilingCommands();
            frame.Record(commands);

            // Native Wgpu resolves every registration, not just references reachable from this root.
            try
            {
                Assert.NotEmpty(commands.Events.OfType<TrackedTable>());
                foreach (TrackedTable table in commands.Events.OfType<TrackedTable>())
                {
                    table.ValidateBindings();
                }
            }
            catch
            {
                commands.Dispose();
                frame.AbortUnsubmitted();
                throw;
            }

            commands.Submit();
            frame.AttachSubmission(new CompletedSubmission());
            commands.Dispose();
            frame.Retire();
            Assert.Equal(0, renderer.RetentionStatistics.ActiveFrames);
            Assert.Equal(residentAssets, renderer.RetentionStatistics.CachedAssets);
            Assert.True(renderer.RetentionStatistics.CachedBytes <= byteLimit);
            Assert.True(renderer.RetentionStatistics.CachedBytes >= device.Buffers.Concat(device.RawBuffers).Where(buffer => !buffer.Disposed).Sum(buffer => (long)buffer.SizeInBytes));
            Assert.Equal(residentAssets, device.Buffers.Count(buffer => !buffer.Disposed && buffer.Memory != MemoryPreference.Upload));
        }

        Assert.Equal(residentAssets * 3, renderer.RetentionStatistics.ReusedRuns);
        renderer.Dispose();
        Assert.All(device.Buffers.Concat(device.RawBuffers), buffer => Assert.True(buffer.Disposed));
    }

    /// <summary>Zero-budget completion and unsubmitted abandonment release every shader allocation.</summary>
    /// <param name="complete">Whether to prove submission completion or abandon before recording.</param>
    /// <returns>The asynchronous test completion.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ZeroBudgetNeverRetainsHiddenBufferOwnersAsync(bool complete)
    {
        var device = new TrackedDevice();
        using var renderer = new Renderer2D(device, DrawingCommandRenderers2D.CreateDefault(), retentionOptions: new() { MaxCachedBytes = 0, MaxFramesInFlight = 1 });
        using var texture = new DispatchTexture();
        using IGraphicsTextureView view = texture.CreateView();
        using var scene = new DrawingScene2D();
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillRect(new(0, 0, 1, 1), new SRgba<float>(1, 0, 0, 1));
        scene.Insert(scene.Root, 0, canvas.End());
        using DrawingSceneReadLease2D source = scene.Borrow();
        for (int iteration = 0; iteration < 3; iteration++)
        {
            using PreparedDrawingFrame2D frame = await renderer.PrepareAsync(source, new() { View = view });
            Assert.Equal(2, device.Buffers.Count(buffer => !buffer.Disposed));
            if (complete)
            {
                using var commands = new ProfilingCommands();
                frame.Record(commands);
                commands.Submit();
                frame.AttachSubmission(new CompletedSubmission());
                commands.Dispose();
                frame.Retire();
            }
            else
            {
                frame.Dispose();
            }

            Assert.Equal(0, renderer.RetentionStatistics.ActiveFrames);
            Assert.Equal(0, renderer.RetentionStatistics.CachedAssets);
            Assert.Equal(0, renderer.RetentionStatistics.CachedBytes);
            Assert.All(device.Buffers.Concat(device.RawBuffers), buffer => Assert.True(buffer.Disposed));
        }
    }

    /// <summary>Duplicate registrations and inherited aliases cannot release a live sibling's slot.</summary>
    [Fact]
    public void RetirementCountsDistinctReservationUsersAndKeepsSiblingSlotsStable()
    {
        var device = new TrackedDevice();
        using var plan = new ArgumentTablePlan(device);
        using IGraphicsBuffer<uint> shared = device.CreateBuffer<uint>(new() { Count = 4, Usage = BufferUsage.ShaderRead });
        using IGraphicsBuffer<uint> unique = device.CreateBuffer<uint>(new() { Count = 4, Usage = BufferUsage.ShaderRead });
        using var texture = new DispatchTexture();
        using IGraphicsTextureView view = texture.CreateView();
        using IGraphicsTextureView uniqueView = texture.CreateView();
        using var sampler = new DispatchSampler();
        ShaderResources first = plan.CreateShaderResources();
        var alias = new ResourceAlias(first);
        ShaderResources sibling = first.CreateSibling();
        IGpuRef<uint>? a = null;
        IGpuRef<uint>? duplicate = null;
        IGpuRef<uint>? b = null;
        first.RegisterBuffer(shared.SliceElements(0, 4), reference => a = reference);
        alias.RegisterBuffer(shared.SliceElements(0, 4), reference => duplicate = reference);
        first.RegisterBuffer(unique.SliceElements(0, 4), _ => { });
        sibling.RegisterBuffer(shared.SliceElements(0, 4), reference => b = reference);
        first.RegisterTexture(view, _ => { });
        first.RegisterTexture(uniqueView, _ => { });
        sibling.RegisterTexture(view, _ => { });
        first.RegisterSampler(sampler, _ => { });
        sibling.RegisterSampler(sampler, _ => { });
        plan.Materialize();
        TrackedTable table = Assert.IsType<TrackedTable>(Assert.Single(plan.Tables));
        Assert.Same(a, duplicate);
        Assert.Same(a, b);
        uint sharedSlot = ((IShaderReference)b!).Slot;
        Assert.Equal(2, table.LiveBuffers);
        first.Retire();
        alias.Retire();
        first.Retire();
        Assert.False(first.IsReady);
        Assert.False(alias.IsReady);
        Assert.Throws<InvalidOperationException>(() => _ = plan.Reservations[0].Table);
        Assert.True(sibling.IsReady);
        Assert.Equal(1, table.LiveBuffers);
        Assert.Equal(1, table.LiveTextures);
        Assert.Equal(1, table.LiveSamplers);
        Assert.Equal(1, table.BufferReleases);
        Assert.Equal(sharedSlot, ((IShaderReference)b).Slot);
        Assert.Same(table, ((IShaderReference)b).Table);
        unique.Dispose();
        uniqueView.Dispose();
        table.ValidateBindings();
        Assert.False(((ITrackedBuffer)shared).Disposed);
        sibling.Retire();
        Assert.Equal(0, table.LiveBuffers);
        Assert.Equal(0, table.LiveTextures);
        Assert.Equal(0, table.LiveSamplers);
        Assert.Equal(2, table.BufferReleases);
        Assert.False(((ITrackedBuffer)shared).Disposed);
    }

    /// <summary>Partial native slot release quarantines recording and retries only pending releases.</summary>
    [Fact]
    public void RetirementRetriesFailedNativeReleaseWithoutRepeatingSuccessfulSlots()
    {
        var device = new TrackedDevice();
        using var plan = new ArgumentTablePlan(device);
        using IGraphicsBuffer<uint> first = device.CreateBuffer<uint>(new() { Count = 4, Usage = BufferUsage.ShaderRead });
        using IGraphicsBuffer<uint> second = device.CreateBuffer<uint>(new() { Count = 4, Usage = BufferUsage.ShaderRead });
        ShaderResources resources = plan.CreateShaderResources();
        resources.RegisterBuffer(first.SliceElements(0, 4), _ => { });
        resources.RegisterBuffer(second.SliceElements(0, 4), _ => { });
        Assert.Throws<InvalidOperationException>(resources.Retire);
        plan.Materialize();
        TrackedTable table = Assert.IsType<TrackedTable>(Assert.Single(plan.Tables));
        table.FailBufferRelease = 2;
        Assert.Throws<ArithmeticException>(resources.Retire);
        Assert.False(resources.IsReady);
        Assert.Throws<InvalidOperationException>(() => _ = plan.Reservations[0].Table);
        Assert.Equal(1, table.LiveBuffers);
        Assert.Equal(1, table.BufferReleases);
        resources.Retire();
        resources.Retire();
        Assert.Equal(0, table.LiveBuffers);
        Assert.Equal(2, table.BufferReleases);
        Assert.All(device.RawBuffers, buffer => Assert.False(buffer.Disposed));
    }

    /// <summary>A failed unregister cannot destroy registered storage or consume a frame slot.</summary>
    /// <returns>The asynchronous test completion.</returns>
    [Fact]
    public async Task BatchUnregisterFailureKeepsStorageOwnedUntilRetryAsync()
    {
        var device = new TrackedDevice();
        using var renderer = new Renderer2D(device, DrawingCommandRenderers2D.CreateDefault(), retentionOptions: new() { MaxCachedBytes = 0, MaxFramesInFlight = 1 });
        using var texture = new DispatchTexture();
        using IGraphicsTextureView view = texture.CreateView();
        using var scene = new DrawingScene2D();
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillRect(new(0, 0, 1, 1), new SRgba<float>(1, 0, 0, 1));
        scene.Insert(scene.Root, 0, canvas.End());
        using DrawingSceneReadLease2D source = scene.Borrow();
        using PreparedDrawingFrame2D frame = await renderer.PrepareAsync(source, new() { View = view });
        using var commands = new ProfilingCommands();
        frame.Record(commands);
        TrackedTable table = Assert.Single(commands.Events.OfType<TrackedTable>());
        table.FailBufferRelease = 1;
        commands.Submit();
        frame.AttachSubmission(new CompletedSubmission());
        commands.Dispose();
        Assert.Throws<ArithmeticException>(frame.Retire);
        Assert.Equal(0, renderer.RetentionStatistics.ActiveFrames);
        Assert.Equal(2, table.LiveBuffers);
        Assert.All(device.Buffers.Concat(device.RawBuffers), buffer => Assert.False(buffer.Disposed));
        renderer.Dispose();
        frame.Retire();
        frame.Dispose();
        Assert.All(device.Buffers.Concat(device.RawBuffers), buffer => Assert.True(buffer.Disposed));
        Assert.Equal(0, renderer.RetentionStatistics.ActiveFrames);
    }
}
