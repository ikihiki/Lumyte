using Lumyte.Graphics.Abstractions;

namespace Lumyte.Maps.Mvt;

/// <summary>Explicit glyph adapter to the shared bounded sprite GPU upload lifetime.</summary>
public sealed class MapLibreGlyphUpload : IAsyncDisposable
{
    private readonly MapSpriteUpload _upload;

    private MapLibreGlyphUpload(MapSpriteUpload upload)
    {
        _upload = upload;
    }

    /// <summary>Submits a bounded glyph copy without uploading during frame recording.</summary>
    /// <param name="device">Borrowed original device.</param>
    /// <param name="atlas">Immutable explicitly encoded CPU glyph atlas.</param>
    /// <param name="maxPreparationBytes">Source, staging, CPU copy and logical destination byte cap.</param>
    /// <param name="cancellationToken">Pre-submission stop signal.</param>
    /// <returns>Owned operation retaining in-flight resources.</returns>
    public static async Task<MapLibreGlyphUpload> StartAsync(IGraphicDevice device, MapLibreGlyphAtlas atlas, long maxPreparationBytes, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(atlas);
        MapSpriteUpload upload = await MapSpriteUpload.StartAsync(device, atlas.Manifest, atlas.Pixels.AsMemory(), atlas.RetainedBytes, maxPreparationBytes, atlas.Encoding, cancellationToken).ConfigureAwait(false);
        return new(upload);
    }

    /// <summary>Transfers destination ownership once after confirmed upload completion.</summary>
    /// <param name="cancellationToken">Cancels only the completion wait.</param>
    /// <returns>The existing consuming-submission-pinned atlas owner.</returns>
    public Task<MapSpriteAtlasOwner> CompleteAsync(CancellationToken cancellationToken = default) => _upload.CompleteAsync(cancellationToken);

    /// <summary>Drains GPU work before releasing untransferred resources; failed waits preserve retryable ownership.</summary>
    /// <returns>Confirmed cleanup completion.</returns>
    public ValueTask DisposeAsync() => _upload.DisposeAsync();
}
