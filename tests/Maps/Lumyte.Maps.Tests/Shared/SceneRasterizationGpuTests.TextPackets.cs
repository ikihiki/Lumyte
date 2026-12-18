using Lumyte.Graphics.Text;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Checks text-owned external MTSDF packets through the real shared 2D pipeline.</summary>
public sealed partial class SceneRasterizationGpuTests
{
    private sealed class UnicodeSource(GlyphShape2D first, GlyphShape2D second) : UnicodeGlyphSource2D
    {
        public override IReadOnlyList<GlyphShape2D?> LoadRange(int firstScalar, int count)
        {
            var result = new GlyphShape2D?[count];
            for (int index = 0; index < count; index++)
            {
                result[index] = (firstScalar + index) switch { 0x41 => first, 0x42 => second, _ => null };
            }

            return Array.AsReadOnly(result);
        }
    }
}
