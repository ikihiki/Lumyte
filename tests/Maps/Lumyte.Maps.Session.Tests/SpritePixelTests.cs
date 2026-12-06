using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Owned CPU atlas capacity, immutable copies, exact region extraction and shutdown.</summary>
public sealed class SpritePixelTests
{
    /// <summary>Cropped format copies preserve texels and layout after source disposal and reject missing formats.</summary>
    [Fact]
    public void CroppedFormatOwnershipAndBounds()
    {
        var manifest = MapLibreSpriteManifest.Parse("""{"icon":{"x":1,"y":1,"width":2,"height":2},"mask":{"x":4,"y":2,"width":2,"height":3,"sdf":true,"pixelRatio":2,"content":[0,1,2,3],"stretchY":[[1,3]]}}""", 8, 8);
        byte[] bytes = Enumerable.Range(0, 256).Select(value => (byte)value).ToArray();
        using var source = MapLibreSpritePixels.Prepare(manifest, bytes, 1048576);
        using MapLibreSpritePixels cropped = source.CropFormat(true, 1048576);
        Assert.Equal(24, cropped.ResidentPixelBytes);
        Assert.Equal(0, cropped.Manifest.Entries["mask"].Region.X);
        Assert.Equal(0, cropped.Manifest.Entries["mask"].Region.Y);
        Assert.Equal(manifest.Entries["mask"].Content, cropped.Manifest.Entries["mask"].Content);
        Assert.Equal(manifest.Entries["mask"].StretchY, cropped.Manifest.Entries["mask"].StretchY);
        Assert.Equal(1, cropped.Manifest.Entries["mask"].LogicalWidth);
        byte[] expected = new byte[24];
        source.CopySpriteTo("mask", expected);
        byte[] actual = new byte[24];
        cropped.CopyAtlasTo(actual);
        Assert.Equal(expected, actual);
        using MapLibreSpritePixels second = source.CropFormat(true, 1048576);
        Assert.Equal(cropped.ContentRevision, second.ContentRevision);
        Assert.Throws<InvalidOperationException>(() => source.CropFormat(true, 1));
        Assert.Throws<ArgumentException>(() => cropped.CropFormat(false, 1048576));
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        Assert.Throws<OperationCanceledException>(() => source.CropFormat(false, 1048576, cancelled.Token));
        source.Dispose();
        Assert.Throws<ObjectDisposedException>(() => source.CropFormat(true, 1048576));
        cropped.CopyAtlasTo(actual);
        Assert.Equal(expected, actual);
    }

    /// <summary>Input mutation cannot alter upload/extraction bytes; pixels and metadata both identify content.</summary>
    [Fact]
    public void OwnedAtlasAndRegions()
    {
        var manifest = MapLibreSpriteManifest.Parse("""{"icon":{"x":1,"y":0,"width":1,"height":2,"pixelRatio":2,"sdf":true}}""", 2, 2);
        byte[] rgba = [255, 0, 0, 128, 0, 255, 0, 64, 0, 0, 255, 255, 255, 255, 255, 0];
        using var pixels = MapLibreSpritePixels.Prepare(manifest, rgba, 100000);
        byte[] original = rgba.ToArray();
        Array.Clear(rgba);
        byte[] upload = new byte[16];
        pixels.CopyAtlasTo(upload);
        Assert.Equal(original, upload);
        byte[] cropped = new byte[8];
        pixels.CopySpriteTo("icon", cropped);
        Assert.Equal(new byte[] { 0, 255, 0, 64, 255, 255, 255, 0 }, cropped);
        Assert.Equal(16, pixels.ResidentPixelBytes);
        using var same = MapLibreSpritePixels.Prepare(manifest, original, 100000);
        Assert.Equal(pixels.ContentRevision, same.ContentRevision);
        using var changedPixels = MapLibreSpritePixels.Prepare(manifest, rgba, 100000);
        Assert.NotEqual(pixels.ContentRevision, changedPixels.ContentRevision);
        var other = MapLibreSpriteManifest.Parse("""{"icon":{"x":0,"y":0,"width":1,"height":2}}""", 2, 2);
        using var changedMetadata = MapLibreSpritePixels.Prepare(other, original, 100000);
        Assert.NotEqual(pixels.ContentRevision, changedMetadata.ContentRevision);
        pixels.Dispose();
        pixels.Dispose();
        Assert.Equal(0, pixels.ResidentPixelBytes);
        Assert.Single(pixels.Manifest.Entries);
        Assert.Throws<ObjectDisposedException>(() => pixels.CopyAtlasTo(upload));
        Assert.Throws<ObjectDisposedException>(() => pixels.CopySpriteTo("icon", cropped));
    }

    /// <summary>Invalid lengths, capacity, regions, names and cancellation reject without exposing owner storage.</summary>
    [Fact]
    public void PreparationAndReadLimits()
    {
        var manifest = MapLibreSpriteManifest.Parse("""{"icon":{"x":0,"y":0,"width":2,"height":2}}""", 2, 2);
        Assert.Throws<ArgumentException>(() => MapLibreSpritePixels.Prepare(manifest, new byte[15], 100000));
        Assert.Throws<ArgumentException>(() => MapLibreSpritePixels.Prepare(manifest, new byte[16], 16));
        using var pixels = MapLibreSpritePixels.Prepare(manifest, new byte[16], 100000);
        Assert.Throws<ArgumentException>(() => pixels.CopyAtlasTo(new byte[15]));
        Assert.Throws<ArgumentException>(() => pixels.CopySpriteTo("icon", new byte[15]));
        Assert.Throws<KeyNotFoundException>(() => pixels.CopySpriteTo("Icon", new byte[16]));
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        Assert.Throws<OperationCanceledException>(() => MapLibreSpritePixels.Prepare(manifest, new byte[16], 100000, stop.Token));
        Assert.Throws<OperationCanceledException>(() => pixels.CopyAtlasTo(new byte[16], stop.Token));
        Assert.Throws<OperationCanceledException>(() => pixels.CopySpriteTo("icon", new byte[16], stop.Token));
    }
}
