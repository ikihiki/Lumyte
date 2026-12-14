using System.Numerics;

namespace Lumyte.Graphics.Drawing2D;

internal sealed record DrawingPageAnalysis2D(DrawRecord2D[] Records, DrawDirectoryEntry2D[] Paints, DrawDirectoryEntry2D[] Clips, Vector4[] Numeric, ImagePaintData2D[] Images, MaskDescriptor2D[] Masks, DrawingPageReference2D[] References, bool IsSimple, int PaintClosureBound)
{
    internal bool IsGlyph { get; } = Masks.Length == 0 && Records.Length > 0 && Records.All(record => IsGlyphRecord(record, Paints, Images));

    private static bool IsGlyphRecord(DrawRecord2D record, DrawDirectoryEntry2D[] paints, ImagePaintData2D[] images)
    {
        if (record.Kind != 1 || record.PaintId >= paints.Length || paints[record.PaintId].Kind != 9)
        {
            return false;
        }

        uint descriptor = paints[record.PaintId].PayloadOffset16 / 8;
        return descriptor < images.Length && images[descriptor].Reserved0 is >= 4 and <= 7
            && images[descriptor].ChildId < paints.Length && paints[images[descriptor].ChildId].Kind == 1;
    }
}
