using System.Numerics;
using Lumyte.Graphics.Direct3D12;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Checks explicit asynchronous text preparation on the actual GPU device.</summary>
public sealed partial class SceneRasterizationGpuTests
{
    /// <summary>Try never generates, queued ranges survive concurrency limits, and cancellation preserves shared work.</summary>
    /// <returns>The completed CPU generation and GPU upload assertions.</returns>
    [MapGpuFact]
    [Trait("Execution", "Gpu")]
    public async Task QueuedTextRangesBecomeCompleteCommandsAsync()
    {
        using var device = Direct3D12Device.Create(new() { EnableDebugLayer = true });
        await using var text = new TextDrawingContext2D(device, new() { MaxConcurrentGenerations = 1, MaxCellSize = 32, MaxUploadBytesPerFrame = 1024 });
        var path = new PathBuilder2D();
        path.MoveTo(new(0, 0));
        path.LineTo(new(8, 0));
        path.LineTo(new(8, 8));
        path.LineTo(new(0, 8));
        path.Close();
        var shape = new GlyphShape2D(path.Build());
        using var gate = new ManualResetEventSlim();
        var source = new QueuedUnicodeSource(shape, gate);
        var run = new GlyphRun2D(Enumerable.Range(0, 4).Select(index => new GlyphPlacement2D(shape, Matrix3x2.CreateTranslation(index * 10, 0)) { Unicode = new(source, 64 + (index * 32)) }).ToArray(), PaintGraph2D.Solid(new(1, 1, 1, 1)));
        Assert.False(text.TryGetDrawing(run, out _));
        Assert.Equal(0, text.Statistics.PendingBlocks);
        Assert.Equal(0, text.Statistics.RunBuilds);
        Assert.Equal(0, source.Calls);
        text.Prepare(run);
        text.Prepare(run);
        Assert.Equal(4, text.Statistics.PendingBlocks);
        Assert.False(text.TryGetDrawing(run, out _));
        Assert.Equal(0, text.Statistics.UploadedBytes);
        using var cancelled = new CancellationTokenSource(TimeSpan.FromMilliseconds(20));
        try
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await text.GetDrawingAsync(run, cancellationToken: cancelled.Token));
            Assert.Equal(4, text.Statistics.PendingBlocks);
        }
        finally
        {
            gate.Set();
        }

        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        DrawList2D drawing = await text.GetDrawingAsync(run, cancellationToken: deadline.Token);
        Assert.True(text.TryGetDrawing(run, out DrawList2D? same));
        Assert.Same(drawing, same);
        Assert.Equal(4, text.Statistics.Generations);
        Assert.Equal(4, source.Calls);
        Assert.Equal(0, text.Statistics.PendingBlocks);
        Assert.True(text.Statistics.UploadedBytes > 0);
        Assert.Equal(4, drawing.Commands.OfType<FillRectCommand2D>().Count());
        Assert.All(drawing.Commands.OfType<FillRectCommand2D>(), command => Assert.IsType<DistanceFieldPaintNode2D>(command.Paint.Root));
        long generations = text.Statistics.Generations;
        Assert.Same(drawing, await text.GetDrawingAsync(run));
        Assert.Equal(generations, text.Statistics.Generations);
        var oversized = new GlyphRun2D([new(shape, Matrix3x2.CreateScale(100)) { Unicode = new(source, 192) }], run.Paint);
        Assert.True(text.TryGetDrawing(oversized, out _));
        Assert.Equal(0, text.Statistics.PendingBlocks);
    }

    private sealed class QueuedUnicodeSource(GlyphShape2D shape, ManualResetEventSlim gate) : UnicodeGlyphSource2D
    {
        private int _calls;

        internal int Calls => Volatile.Read(ref _calls);

        public override IReadOnlyList<GlyphShape2D?> LoadRange(int firstScalar, int count)
        {
            if (!gate.Wait(TimeSpan.FromSeconds(10)))
            {
                throw new InvalidOperationException("Generation gate timed out.");
            }

            Interlocked.Increment(ref _calls);
            var result = new GlyphShape2D?[count];
            result[0] = shape;
            return result;
        }
    }
}
