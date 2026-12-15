using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Checks whole-block atlas placement and bounded upload submissions.</summary>
public sealed partial class SceneRasterizationGpuTests
{
    private static GlyphRun2D CreateAtlasRun()
    {
        var shapes = new GlyphShape2D[4];
        for (int i = 0; i < shapes.Length; i++)
        {
            var path = new PathBuilder2D();
            path.MoveTo(new(0, 0));
            path.LineTo(new(6 + i, 0));
            path.LineTo(new(6 + i, 8));
            path.LineTo(new(0, 8));
            path.Close();
            shapes[i] = new(path.Build());
        }

        var source = new AtlasSource(shapes);
        return new(shapes.Select((shape, index) => new GlyphPlacement2D(shape, Matrix3x2.CreateTranslation(2 + (index * 14), 4)) { Unicode = new(source, 64 + (index * 32)) }).ToArray(), PaintGraph2D.Solid(new(1, 1, 1, 1)));
    }

    private sealed class AtlasSource(GlyphShape2D[] shapes) : UnicodeGlyphSource2D
    {
        public override IReadOnlyList<GlyphShape2D?> LoadRange(int firstScalar, int count)
        {
            var result = new GlyphShape2D?[count];
            result[0] = shapes[(firstScalar - 64) / 32];
            return result;
        }
    }
}
