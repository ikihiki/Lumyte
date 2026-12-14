using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Drawing2D;

/// <summary>Renders a small foreground scene over a borrowed, sampleable tile in one submission.</summary>
public interface IDrawingTileCompositor2D : IDrawingTileRasterizer2D
{
    /// <summary>Samples the background without modifying it and draws the foreground into a new image.</summary>
    /// <param name="scene">Foreground commands in local pixels.</param>
    /// <param name="background">Same-device tile in sampled state, borrowed until completion.</param>
    /// <param name="format">Sampleable output format.</param>
    /// <param name="nextFrame">Submission admission callback.</param>
    /// <param name="cancellationToken">Cancels unpublished work.</param>
    /// <returns>The caller-owned composite in sampled state and its region count.</returns>
    Task<(IGraphicsTexture Image, int Regions)> RenderOverAsync(DrawingScene2D scene, IGraphicsTexture background, TextureFormat format, Func<CancellationToken, Task> nextFrame, CancellationToken cancellationToken = default);
}
