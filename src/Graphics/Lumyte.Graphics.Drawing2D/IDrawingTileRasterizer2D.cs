using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Drawing2D;

/// <summary>Converts a complete tile-local scene to a single sampleable image on a serialized worker.</summary>
public interface IDrawingTileRasterizer2D
{
    /// <summary>Renders the entire scene, transferring ownership only after all GPU writes have completed.</summary>
    /// <param name="scene">Local pixel commands borrowed through completion.</param>
    /// <param name="width">Output width in pixels.</param>
    /// <param name="height">Output height in pixels.</param>
    /// <param name="format">Sampleable color format.</param>
    /// <param name="nextFrame">Await before each submission to pace work with presentation.</param>
    /// <param name="cancellationToken">Cancels unpublished work.</param>
    /// <returns>The caller-owned image and number of regions rendered.</returns>
    Task<(IGraphicsTexture Image, int Regions)> RenderAsync(DrawingScene2D scene, uint width, uint height, TextureFormat format, Func<CancellationToken, Task> nextFrame, CancellationToken cancellationToken = default);
}
