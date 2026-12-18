using Lumyte.Graphics.Abstractions;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Owned shaped outline generation and automatic run binding reach actual native rendering.</summary>
public sealed partial class MapVisualTests
{
    private static async Task<MapSpriteAtlasOwner> UploadOwnedDistanceAtlasAsync(IGraphicDevice device, MapLibreTextDistanceAtlas atlas)
    {
        await using MapSpriteUpload upload = await MapSpriteUpload.StartAsync(device, atlas, 256 * 1024 * 1024);
        return await upload.CompleteAsync();
    }
}
