using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Benchmarks.Testing;
using Lumyte.Graphics.Drawing2D;
using Lumyte.UI;
using Xunit;

namespace Lumyte.Graphics.Virtualization.Tests;

/// <summary>Checks shared accounting across producers, cache eviction and independently completed frames.</summary>
public sealed class ImageBudgetTests
{
    /// <summary>Eviction cannot release a frame's image or hide its charge.</summary>
    [Fact]
    public void FramePinsKeepRetiredImagesCharged()
    {
        using var device = new CpuGraphicsDevice();
        var budget = new DrawingImageBudget2D(256);
        using DrawingImageReservation2D reservation = budget.TryReserve(256)!;
        IGraphicsTexture texture = device.CreateTexture(new() { Width = 8, Height = 8, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.Sampled });
        using DrawingVirtualImage2D image = reservation.Publish(texture);
        IDisposable first = image.Pin();
        IDisposable second = image.Pin();
        image.Dispose();
        Assert.Null(budget.TryReserve(1));
        Assert.Equal(256, budget.ChargedBytes);
        Assert.Throws<ObjectDisposedException>(() => image.Pin());
        first.Dispose();
        first.Dispose();
        Assert.Equal(1, device.Counters.LiveResources);
        second.Dispose();
        second.Dispose();
        Assert.Equal(0, device.Counters.LiveResources);
        Assert.Equal(0, budget.ChargedBytes);
        using DrawingImageReservation2D replacement = budget.TryReserve(256)!;
        Assert.NotNull(replacement);
    }

    /// <summary>Frames copy placements and retain images independently of cache eviction and sibling frames.</summary>
    [Fact]
    public void FrameSnapshotsSurviveCacheEviction()
    {
        using var device = new CpuGraphicsDevice();
        var budget = new DrawingImageBudget2D(256);
        using DrawingImageReservation2D reservation = budget.TryReserve(256)!;
        using DrawingVirtualImage2D image = reservation.Publish(device.CreateTexture(new() { Width = 8, Height = 8, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.Sampled }));
        DrawingVirtualImagePlacement2D[] placements = [new(image, new(2, 3, 8, 8), new(0, 0, 20, 20))];
        using var first = new DrawingVirtualFrame2D(placements);
        using var second = new DrawingVirtualFrame2D(placements);
        placements[0] = default;
        image.Dispose();
        Assert.Equal(2, first.Images.Span[0].Destination.X);
        first.Dispose();
        Assert.Throws<ObjectDisposedException>(() => { _ = first.Images; });
        Assert.Equal(256, budget.ChargedBytes);
        Assert.Equal(8u, second.Images.Span[0].Image.Width);
        second.Dispose();
        Assert.Equal(0, budget.ChargedBytes);
        Assert.Equal(0, device.Counters.LiveResources);
    }

    /// <summary>UI placement transforms a pinned snapshot without taking over cache ownership.</summary>
    [Fact]
    public void UiFramesTransformPlacementAndReleaseOnlyAfterCompletion()
    {
        using var device = new CpuGraphicsDevice();
        var budget = new DrawingImageBudget2D(256);
        using DrawingImageReservation2D reservation = budget.TryReserve(256)!;
        using DrawingVirtualImage2D image = reservation.Publish(device.CreateTexture(new() { Width = 8, Height = 8, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.Sampled }));
        var drawing = new DrawingVirtualFrame2D([new(image, new(2, 3, 8, 8), new(0, 0, 20, 20))]);
        using var frame = new UiVirtualImageLayerFrame(drawing, Matrix3x2.CreateScale(2, 3) * Matrix3x2.CreateTranslation(5, 7));
        image.Dispose();
        Assert.Equal(new Rect2D(9, 16, 16, 24), frame.Images.Span[0].Destination);
        Assert.Equal(new Rect2D(5, 7, 40, 60), frame.Images.Span[0].Clip);
        Assert.Equal(256, budget.ChargedBytes);
        frame.Complete(default);
        Assert.Equal(0, budget.ChargedBytes);
        Assert.Equal(0, device.Counters.LiveResources);
    }

    /// <summary>Unpublished work returns its reservation once, without exceeding the combined bound.</summary>
    [Fact]
    public void ReservationsEnforceAdmissionBeforeAllocation()
    {
        var budget = new DrawingImageBudget2D(256);
        using DrawingImageReservation2D first = budget.TryReserve(192)!;
        using DrawingImageReservation2D second = budget.TryReserve(64)!;
        Assert.Null(budget.TryReserve(1));
        first.Dispose();
        first.Dispose();
        Assert.Equal(64, budget.ChargedBytes);
        using DrawingImageReservation2D replacement = budget.TryReserve(192)!;
        Assert.Equal(256, budget.ChargedBytes);
    }

    /// <summary>A failed frame retirement retains its pin and charge for a later destruction retry.</summary>
    [Fact]
    public void FailedImageDestructionKeepsTheFrameCharge()
    {
        using var device = new CpuGraphicsDevice();
        var budget = new DrawingImageBudget2D(256);
        using DrawingImageReservation2D reservation = budget.TryReserve(256)!;
        var texture = new ThrowOnceTexture(device.CreateTexture(new() { Width = 8, Height = 8, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.Sampled }));
        using DrawingVirtualImage2D image = reservation.Publish(texture);
        using var frame = new DrawingVirtualFrame2D([new(image, new(0, 0, 8, 8), new(0, 0, 8, 8))]);
        image.Dispose();
        Assert.Throws<InvalidOperationException>(() => frame.Dispose());
        Assert.Equal(256, budget.ChargedBytes);
        Assert.Equal(1, device.Counters.LiveResources);
        frame.Dispose();
        Assert.Equal(0, budget.ChargedBytes);
        Assert.Equal(0, device.Counters.LiveResources);
    }

    /// <summary>A returned reservation cannot accept ownership of a new native image.</summary>
    [Fact]
    public void CancelledReservationDoesNotTakeImageOwnership()
    {
        using var device = new CpuGraphicsDevice();
        var budget = new DrawingImageBudget2D(256);
        using DrawingImageReservation2D reservation = budget.TryReserve(256)!;
        reservation.Dispose();
        using IGraphicsTexture texture = device.CreateTexture(new() { Width = 8, Height = 8, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.Sampled });
        Assert.Throws<ObjectDisposedException>(() => reservation.Publish(texture));
        Assert.Equal(1, device.Counters.LiveResources);
        Assert.Equal(0, budget.ChargedBytes);
    }
}
