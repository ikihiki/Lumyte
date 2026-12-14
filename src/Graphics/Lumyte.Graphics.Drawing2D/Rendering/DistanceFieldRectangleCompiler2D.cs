using System.Numerics;

namespace Lumyte.Graphics.Drawing2D;

internal static class DistanceFieldRectangleCompiler2D
{
    internal static DistanceFieldRectanglePage2D? Compile(DrawingPageAnalysis2D page)
    {
        if (!page.IsGlyph || page.Clips.Length != 1 || page.Records.Any(record => record.ClipId != 0))
        {
            return null;
        }

        var references = new Dictionary<int, DrawingPageReference2D>();
        foreach (DrawingPageReference2D reference in page.References)
        {
            if (!reference.Image || !references.TryAdd(reference.Descriptor, reference))
            {
                return null;
            }
        }

        var bindingIds = new Dictionary<DistanceFieldBindingSource2D, uint>();
        var bindings = new List<DistanceFieldBindingSource2D>();
        var records = new DistanceFieldRectangleRecord2D[page.Records.Length];
        for (int index = 0; index < records.Length; index++)
        {
            DrawRecord2D record = page.Records[index];
            int descriptor = checked((int)(page.Paints[record.PaintId].PayloadOffset16 / 8));
            ImagePaintData2D image = page.Images[descriptor];

            // The compact rectangle record has no field for an explicit feather.
            if (image.TileX > 3 || image.TileY > 3 || image.Filter > 1 || image.Alpha > 1 || image.FieldMode > 1 || image.Reserved1 != 0
                || !references.TryGetValue(descriptor, out DrawingPageReference2D reference))
            {
                return null;
            }

            var binding = new DistanceFieldBindingSource2D(reference.Texture, reference.Sampler);
            if (!bindingIds.TryGetValue(binding, out uint bindingIndex))
            {
                bindingIndex = checked((uint)bindings.Count);
                bindingIds.Add(binding, bindingIndex);
                bindings.Add(binding);
            }

            uint colorOffset = page.Paints[image.ChildId].PayloadOffset16;
            if (colorOffset >= page.Numeric.Length)
            {
                return null;
            }

            uint flags = image.TileX | (image.TileY << 2) | (image.Filter << 4) | (image.Alpha << 5)
                | (image.FieldMode << 6) | ((image.Reserved0 & 3) << 8);
            Vector4 inverseX = record.InverseX, inverseY = record.InverseY;
            inverseX.W = BitConverter.UInt32BitsToSingle(bindingIndex);
            inverseY.W = BitConverter.UInt32BitsToSingle(flags);
            records[index] = new(record.DeviceBounds, inverseX, inverseY, record.Shape0, image.InverseX, image.InverseY, image.Source, image.TextureSizeAndRange, page.Numeric[colorOffset]);
        }

        return new(records, bindings.ToArray());
    }
}
