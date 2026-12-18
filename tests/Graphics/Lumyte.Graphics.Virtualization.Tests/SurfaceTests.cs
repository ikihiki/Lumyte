using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Benchmarks.Testing;
using Lumyte.Graphics.Drawing2D;
using Xunit;

namespace Lumyte.Graphics.Virtualization.Tests;

/// <summary>Checks placement-independent cache identity, stale work and frame-safe admission.</summary>
public sealed class SurfaceTests
{
    /// <summary>Changing placement preserves the image, but an old frame keeps its original geometry.</summary>
    [Fact]
    public void TranslationDoesNotInvalidateImages()
    {
        using var device = new CpuGraphicsDevice();
        using var surface = new DrawingVirtualSurface2D<string>(256);
        surface.Update([Request("a", 1, 0)]);
        Publish(device, surface, "a", 1);
        using DrawingVirtualFrame2D first = surface.AcquireFrame();
        surface.Update([Request("a", 1, 20)]);
        using DrawingVirtualFrame2D second = surface.AcquireFrame();
        Assert.Same(first.Images.Span[0].Image, second.Images.Span[0].Image);
        Assert.Equal(0, first.Images.Span[0].Destination.X);
        Assert.Equal(20, second.Images.Span[0].Destination.X);
        Assert.Equal(0, second.MissingCount);
    }

    /// <summary>Late work cannot replace newer content or hide a missing visible result.</summary>
    [Fact]
    public void StaleResultsStayProducerOwned()
    {
        using var device = new CpuGraphicsDevice();
        using var surface = new DrawingVirtualSurface2D<string>(256);
        surface.Update([Request("a", 2, 0)]);
        using DrawingImageReservation2D reservation = surface.TryReserve(256)!;
        using DrawingVirtualImage2D image = reservation.Publish(Texture(device));
        Assert.False(surface.TryPublish("a", 1, image));
        using DrawingVirtualFrame2D frame = surface.AcquireFrame();
        Assert.Equal(1, frame.MissingCount);
        Assert.Empty(frame.Images.ToArray());
        Assert.Equal(256, surface.ChargedBytes);
    }

    /// <summary>Eviction cannot erase pinned storage; admission resumes after the old frame completes.</summary>
    [Fact]
    public void RetiredFramesRemainInsideTheHardBudget()
    {
        using var device = new CpuGraphicsDevice();
        using var surface = new DrawingVirtualSurface2D<string>(256);
        surface.Update([Request("a", 1, 0)]);
        Publish(device, surface, "a", 1);
        using DrawingVirtualFrame2D frame = surface.AcquireFrame();
        surface.Update([Request("b", 1, 0)]);
        Assert.Null(surface.TryReserve(256));
        Assert.Equal(0, surface.Count);
        Assert.Equal(256, surface.ChargedBytes);
        frame.Dispose();
        Publish(device, surface, "b", 1);
        Assert.Equal(1, surface.Count);
        Assert.Equal(256, surface.ChargedBytes);
    }

    /// <summary>Active and fallback caches share a hard limit that also includes retired reads.</summary>
    [Fact]
    public void GenerationsShareProducerAndRetiredFrameCharges()
    {
        using var device = new CpuGraphicsDevice();
        var budget = new DrawingImageBudget2D(512);
        using var fallback = new DrawingVirtualSurface2D<string>(budget, 4, 256);
        using var active = new DrawingVirtualSurface2D<string>(budget, 4, 256);
        fallback.Update([Request("old", 1, 0)]);
        Publish(device, fallback, "old", 1);
        using DrawingVirtualFrame2D oldFrame = fallback.AcquireFrame();
        active.Update([Request("new", 2, 0)]);
        using DrawingImageReservation2D pending = active.TryReserve(256)!;
        Assert.Equal(512, budget.ChargedBytes);
        fallback.Dispose();
        Assert.Equal(512, budget.ChargedBytes);
        Assert.Null(budget.TryReserve(1));
        DrawingVirtualImage2D image = pending.Publish(Texture(device));
        Assert.True(active.TryPublish("new", 2, image));
        Assert.Equal(256, active.ResidentBytes);
        oldFrame.Dispose();
        Assert.Equal(256, budget.ChargedBytes);
        using DrawingImageReservation2D headroom = budget.TryReserve(256)!;
        Assert.Equal(512, budget.ChargedBytes);
    }

    private static DrawingVirtualRequest2D<string> Request(string key, long revision, float x)
        => new(key, revision, new(x, 0, 8, 8), new(0, 0, 100, 100));

    private static IGraphicsTexture Texture(CpuGraphicsDevice device)
        => device.CreateTexture(new() { Width = 8, Height = 8, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.Sampled });

    private static void Publish(CpuGraphicsDevice device, DrawingVirtualSurface2D<string> surface, string key, long revision)
    {
        using DrawingImageReservation2D reservation = surface.TryReserve(256)!;
        DrawingVirtualImage2D image = reservation.Publish(Texture(device));
        Assert.True(surface.TryPublish(key, revision, image));
    }
}
