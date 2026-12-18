using Lumyte.Graphics.Abstractions;
using Lumyte.Resources;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Distinct color/signed-distance views share one pinned prepared namespace catalog.</summary>
public sealed partial class MapVisualTests
{
    private static async Task<MapSpriteAtlasOwner> PrepareMixedAtlasAsync(IGraphicDevice device, bool sdf)
    {
        const int Width = 12;
        const int Height = 10;
        var manifest = MapLibreSpriteManifest.Parse("{\"icon\":{\"x\":0,\"y\":0,\"width\":2,\"height\":2},\"mask\":{\"x\":2,\"y\":0,\"width\":10,\"height\":10,\"sdf\":true}}", Width, Height);
        byte[] pixels = new byte[Width * Height * 4];
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                int offset = ((y * Width) + x) * 4;
                if (x >= 2)
                {
                    double position = x - 2;
                    double distance = Math.Min(Math.Min(position + 0.5 - 2.5, 7.5 - (position + 0.5)), Math.Min(y + 0.5 - 2.5, 7.5 - (y + 0.5)));
                    pixels[offset + 3] = (byte)Math.Clamp(Math.Round((0.75 + (distance / 8)) * 255), 0, 255);
                }
                else if (y < 2)
                {
                    pixels[offset] = 255;
                    pixels[offset + 3] = 128;
                }
            }
        }

        using var source = MapLibreSpritePixels.Prepare(manifest, pixels, 1048576);
        using MapLibreSpritePixels cropped = source.CropFormat(sdf, 1048576);
        MapLibreSpriteManifest selected = cropped.Manifest;
        Assert.Equal(sdf ? 10 : 2, selected.Width);
        Assert.Equal(sdf ? 10 : 2, selected.Height);
        byte[] compact = new byte[checked((int)selected.RequiredRgbaBytes)];
        cropped.CopyAtlasTo(compact);
        source.Dispose();
        await using MapSpriteUpload upload = await MapSpriteUpload.StartAsync(device, selected, compact, compact.Length + selected.EstimatedMetadataBytes, 1048576, sdf ? new(8, 0.75f, 2) : null);
        return await upload.CompleteAsync();
    }

    private sealed class MixedSpriteStage : IResourceSourceStage<MapTileContent>
    {
        public ValueTask<MapTileContent> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            var bitmap = new MapTileFeature(1, MapGeometryType.Point, [new([new(400, 512)], false)], [new("kind", "icon")]);
            var field = new MapTileFeature(2, MapGeometryType.Point, [new([new(640, 512)], false)], [new("kind", "mask")]);
            return ValueTask.FromResult(new MapTileContent([new("poi", 1024, [bitmap, field])], "v1", 65536, 65536));
        }

        public ValueTask ReleaseAsync(MapTileContent resource) => ValueTask.CompletedTask;
    }
}
