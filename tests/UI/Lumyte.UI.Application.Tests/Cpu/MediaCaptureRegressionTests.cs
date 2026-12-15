using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.UI.Media;
using Xunit;
using static Lumyte.UI.Media.Compose;

namespace Lumyte.UI.Application.Tests;

/// <summary>Checks actual shared-flight preparation and amount-zero composition for resized media.</summary>
public sealed partial class MediaCaptureRegressionTests
{
    /// <summary>Checks the same image source retains its old endpoint drawing.</summary>
    /// <param name="stretch">The image placement policy.</param>
    /// <returns>The asynchronous verification.</returns>
    [Theory]
    [InlineData(ImageStretch.Uniform)]
    [InlineData(ImageStretch.UniformToFill)]
    [InlineData(ImageStretch.None)]
    public async Task ResizedImagePreservesOldDrawingAtFlightStartAsync(ImageStretch stretch)
    {
        using var texture = new Texture();
        using IGraphicsTextureView view = texture.CreateView();
        using var sampler = new Sampler();
        var source = new PreparedImage(new(view, sampler), new(20, 10), new(0, 0, 10, 10));
        await VerifyAsync(width => Image(source: source, stretch: stretch, width: width, height: 100, sharedElementKey: new UiSharedElementKey("media")));
    }

    /// <summary>Checks image, vector and glyph icons under tight non-square endpoint constraints.</summary>
    /// <param name="representation">The source representation.</param>
    /// <returns>The asynchronous verification.</returns>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task ResizedIconPreservesOldDrawingAtFlightStartAsync(int representation)
    {
        using var texture = new Texture();
        using IGraphicsTextureView view = texture.CreateView();
        using var sampler = new Sampler();
        var path = new PathBuilder2D();
        path.MoveTo(new(0, 0));
        path.LineTo(new(20, 0));
        path.LineTo(new(20, 10));
        path.Close();
        Path2D geometry = path.Build();
        var paint = PaintGraph2D.Solid(new(1, 0, 0, 1));
        var viewBox = new Rect2D(0, 0, 20, 10);
        IconSource source = representation switch
        {
            0 => IconSource.Image(new(new(view, sampler), new(20, 10), new(0, 0, 10, 10))),
            1 => IconSource.Vector(geometry, viewBox, paint),
            _ => IconSource.Glyph(TextLayout2D.FromDrawings("x", viewBox, viewBox, 1, [new TextGeometry2D(geometry, paint)]), viewBox),
        };
        await VerifyAsync(width => Icon(source: source, width: width, height: 100, sharedElementKey: new UiSharedElementKey("media")));
    }
}
