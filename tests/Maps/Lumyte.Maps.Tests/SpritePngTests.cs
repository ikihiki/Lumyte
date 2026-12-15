using Lumyte.Maps.Images.Stb;
using StbImageNext;
using StbImageNext.Encoders;
using Xunit;

namespace Lumyte.Maps.Tests;

/// <summary>Real managed PNG decoding under atlas dimensions, capacity and cancellation constraints.</summary>
public sealed class SpritePngTests
{
    /// <summary>PNG roundtrip preserves all RGBA bytes including partially transparent pixels.</summary>
    [Fact]
    public void DecodePixels()
    {
        byte[] rgba = [255, 0, 0, 128, 0, 255, 0, 64, 0, 0, 255, 255, 255, 255, 255, 0];
        byte[] png = PngEncoder.EncodeToByteArray(rgba, 2, 2, ColorComponents.RedGreenBlueAlpha);
        var manifest = MapLibreSpriteManifest.Parse("""{"icon":{"x":1,"y":0,"width":1,"height":2}}""", 2, 2);
        using MapLibreSpritePixels pixels = MapLibreSpritePng.Decode(manifest, png, 8 * 1024 * 1024);
        Array.Clear(png);
        byte[] actual = new byte[16];
        pixels.CopyAtlasTo(actual);
        Assert.Equal(rgba, actual);
        byte[] region = new byte[8];
        pixels.CopySpriteTo("icon", region);
        Assert.Equal(new byte[] { 0, 255, 0, 64, 255, 255, 255, 0 }, region);
    }

    /// <summary>An independently encoded palette fixture expands indexed alpha into straight RGBA.</summary>
    [Fact]
    public void DecodePalette()
    {
        byte[] png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAIAAAABCAMAAADD/I+4AAAABlBMVEX/AAAA/wDSh+9xAAAAAnRSTlOA/2ASuv4AAAALSURBVHicY2BgBAAABAACv3o/SgAAAABJRU5ErkJggg==");
        var manifest = MapLibreSpriteManifest.Parse("{}", 2, 1);
        using MapLibreSpritePixels pixels = MapLibreSpritePng.Decode(manifest, png, 8 * 1024 * 1024);
        byte[] output = new byte[8];
        pixels.CopyAtlasTo(output);
        Assert.Equal(new byte[] { 255, 0, 0, 128, 0, 255, 0, 255 }, output);
    }

    /// <summary>Standard8-bit channel layouts convert to RGBA without changing channels or alpha.</summary>
    /// <param name="components">Input PNG channel layout.</param>
    /// <param name="count">Input channel count.</param>
    [Theory]
    [InlineData(ColorComponents.Grey, 1)]
    [InlineData(ColorComponents.GreyAlpha, 2)]
    [InlineData(ColorComponents.RedGreenBlue, 3)]
    public void DecodeChannelLayouts(ColorComponents components, int count)
    {
        byte[] input = Enumerable.Range(0, 4 * count).Select(i => (byte)(i * 17)).ToArray();
        byte[] png = PngEncoder.EncodeToByteArray(input, 2, 2, components);
        var manifest = MapLibreSpriteManifest.Parse("{}", 2, 2);
        using MapLibreSpritePixels pixels = MapLibreSpritePng.Decode(manifest, png, 8 * 1024 * 1024);
        byte[] output = new byte[16];
        pixels.CopyAtlasTo(output);
        for (int i = 0; i < 4; i++)
        {
            Assert.Equal(input[i * count], output[i * 4]);
            Assert.Equal(count < 3 ? input[i * count] : input[(i * count) + 1], output[(i * 4) + 1]);
            Assert.Equal(count < 3 ? input[i * count] : input[(i * count) + 2], output[(i * 4) + 2]);
            Assert.Equal(count == 2 ? input[(i * count) + 1] : (byte)255, output[(i * 4) + 3]);
        }
    }

    /// <summary>Dimensions, checksum, truncation, budgets and cancellation reject before usable output publication.</summary>
    [Fact]
    public void RejectsInvalidInputs()
    {
        byte[] png = PngEncoder.EncodeToByteArray(new byte[16], 2, 2, ColorComponents.RedGreenBlueAlpha);
        var manifest = MapLibreSpriteManifest.Parse("{}", 2, 2);
        var wrongSize = MapLibreSpriteManifest.Parse("{}", 3, 2);
        Assert.Throws<InvalidDataException>(() => MapLibreSpritePng.Decode(wrongSize, png, 8 * 1024 * 1024));
        Assert.Throws<ArgumentException>(() => MapLibreSpritePng.Decode(manifest, png, 1));
        byte[] corrupted = png.ToArray();
        corrupted[29] ^= 1;
        Assert.Throws<InvalidDataException>(() => MapLibreSpritePng.Decode(manifest, corrupted, 8 * 1024 * 1024));
        Assert.Throws<InvalidDataException>(() => MapLibreSpritePng.Decode(manifest, png[..^1], 8 * 1024 * 1024));
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        Assert.Throws<OperationCanceledException>(() => MapLibreSpritePng.Decode(manifest, png, 8 * 1024 * 1024, stop.Token));
    }
}
