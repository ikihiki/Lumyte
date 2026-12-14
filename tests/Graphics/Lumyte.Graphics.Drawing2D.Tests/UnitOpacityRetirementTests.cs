using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Checks folded image programs retain the normal completion-safe frame ownership contract.</summary>
public sealed class UnitOpacityRetirementTests
{
    /// <summary>Borrowed images and internal pipelines survive pending work and release only at valid retirement.</summary>
    /// <param name="wrappers">The number of unit wrappers, including the bare-child control.</param>
    /// <returns>The asynchronous managed lifetime verification.</returns>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(4)]
    public async Task ImageFramesRequireCompletionAndCommandDisposalAsync(int wrappers)
    {
        // This managed fixture validates real WGSL reflection but never opens a native queue.
        var device = new ProfilingDevice
        {
            Caps = new() { MaxTextureDimension2D = 4096, MaxColorAttachments = 8, ShaderTarget = ShaderTarget.Wgsl, MaxBufferSize = 1UL << 30 },
        };
        using var renderer = new Renderer2D(device, DrawingCommandRenderers2D.CreateDefault());
        var lifetime = new List<string>();
        using var image = new DispatchTexture { Lifetime = lifetime };
        using IGraphicsTextureView imageView = image.CreateView();
        using var target = new DispatchTexture();
        using IGraphicsTextureView targetView = target.CreateView();
        var paint = PaintGraph2D.ImagePattern(new() { View = imageView, Source = new(0, 0, 16, 16) });
        for (int i = 0; i < wrappers; i++)
        {
            paint = PaintGraph2D.Opacity(1, paint);
        }

        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillRect(new(0, 0, 8, 8), paint);
        using var snapshot = new DrawingSnapshot2D(1, [new(default, canvas.End(), Matrix3x2.Identity, [], 1, 1)]);
        using PreparedDrawingFrame2D frame = await renderer.PrepareAsync(snapshot, new() { View = targetView });
        using var commands = new ProfilingCommands();
        frame.Record(commands);
        Assert.Throws<InvalidOperationException>(frame.Retire);
        commands.Submit();
        using var submission = new Submission();
        frame.AttachSubmission(submission);
        renderer.Dispose();
        Assert.Equal(0, device.DisposedPipelines);
        Assert.Empty(lifetime);
        Assert.Throws<InvalidOperationException>(frame.Retire);
        submission.Status = SubmissionStatus.Completed;
        Assert.Throws<InvalidOperationException>(frame.Retire);
        commands.Dispose();
        frame.Retire();
        Assert.True(device.DisposedPipelines > 0);
        Assert.Empty(lifetime);
        Assert.False(image.Disposed);
        int disposed = device.DisposedPipelines;
        frame.Dispose();
        renderer.Dispose();
        Assert.Equal(disposed, device.DisposedPipelines);
    }

    private sealed class Submission : IGraphicsSubmission
    {
        public SubmissionStatus Status { get; set; }

        public ValueTask WaitAsync(CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

        public void Dispose() => Status = SubmissionStatus.Disposed;
    }
}
