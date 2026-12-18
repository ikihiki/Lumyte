using Lumyte.Graphics.Abstractions;
using Lumyte.Tests.Graphics;
using Xunit;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Checks direct image recording without pretending that a recording device executes pixels.</summary>
public sealed class DirectImageCompositorTests
{
    /// <summary>Empty inherited clips still honor clear/load and never submit work themselves.</summary>
    /// <param name="load">The target load operation.</param>
    /// <param name="passes">The expected clear pass count.</param>
    [Theory]
    [InlineData(AttachmentLoadOp.Clear, 1)]
    [InlineData(AttachmentLoadOp.Load, 0)]
    public void EmptyClipPreservesLoadOperation(AttachmentLoadOp load, int passes)
    {
        using var device = new Fake3D();
        using var compositor = new DirectDrawingImageCompositor2D(device);
        using IGraphicsTexture texture = device.CreateTexture(new() { Width = 32, Height = 32, Format = TextureFormat.Rgba16Float, Usage = TextureUsage.RenderAttachment | TextureUsage.Sampled });
        using IGraphicsTextureView view = texture.CreateView();
        using IGraphicsTexture source = device.CreateTexture(new() { Width = 16, Height = 16, Format = TextureFormat.Rgba16Float, Usage = TextureUsage.Sampled });
        device.ResetCounters();
        using PreparedDraw2D drawing = compositor.Prepare(new() { View = view, LoadOp = load }, new DrawingImagePlacement2D[] { new(source, new(0, 0, 16, 16), new(0, 0, 16, 16)) }, new(0, 0, 0, 0));
        using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
        drawing.Record(commands);
        commands.Finish();
        Assert.Equal(passes, device.Counters.RenderPasses);
        Assert.Equal(0, device.Counters.Draws);
        Assert.Equal(0, device.Counters.Submissions);
    }

    /// <summary>Visible images record separately while clipped-out placements do not allocate bindings or draw.</summary>
    [Fact]
    public void VisibleImagesRetainBindingsUntilPreparedDrawingIsDisposed()
    {
        using var device = new Fake3D();
        using var compositor = new DirectDrawingImageCompositor2D(device);
        using IGraphicsTexture texture = device.CreateTexture(new() { Width = 32, Height = 32, Format = TextureFormat.Rgba16Float, Usage = TextureUsage.RenderAttachment | TextureUsage.Sampled });
        using IGraphicsTextureView view = texture.CreateView();
        using IGraphicsTexture source = device.CreateTexture(new() { Width = 16, Height = 16, Format = TextureFormat.Rgba16Float, Usage = TextureUsage.Sampled });
        long live = device.Counters.LiveResources;
        PreparedDraw2D drawing = compositor.Prepare(
            new() { View = view },
            new DrawingImagePlacement2D[]
            {
                new(source, new(0, 0, 16, 16), new(0, 0, 16, 16)),
                new(source, new(8, 8, 16, 16), new(0, 0, 32, 32)),
                new(source, new(50, 50, 16, 16), new(0, 0, 32, 32)),
            },
            new(0, 0, 32, 32));
        try
        {
            using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
            drawing.Record(commands);
            commands.Finish();
            Assert.Equal(2, device.Counters.Draws);
            Assert.Equal(0, device.Counters.Submissions);
        }
        finally
        {
            drawing.Dispose();
        }

        Assert.Equal(live, device.Counters.LiveResources);
    }
}
