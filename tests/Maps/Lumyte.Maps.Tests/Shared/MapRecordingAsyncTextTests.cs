using Lumyte.Graphics.Text;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Checks map placeholders and retained zoom transitions with delayed text assets.</summary>
public sealed partial class MapRecordingTests
{
    private sealed class SceneUnicodeSource(GlyphShape2D shape) : UnicodeGlyphSource2D
    {
        public override IReadOnlyList<GlyphShape2D?> LoadRange(int firstScalar, int count)
        {
            var result = new GlyphShape2D?[count];
            result[65 - firstScalar] = shape;
            return result;
        }
    }
}
