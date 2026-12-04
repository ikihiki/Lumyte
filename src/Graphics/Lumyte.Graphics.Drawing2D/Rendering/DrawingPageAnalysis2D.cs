using System.Numerics;

namespace Lumyte.Graphics.Drawing2D;

internal sealed record DrawingPageAnalysis2D(DrawRecord2D[] Records, DrawDirectoryEntry2D[] Paints, DrawDirectoryEntry2D[] Clips, Vector4[] Numeric, ImagePaintData2D[] Images, MaskDescriptor2D[] Masks, DrawingPageReference2D[] References, bool IsSimple, int PaintClosureBound);
