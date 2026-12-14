using System.Numerics;
using Lumyte.Graphics.Drawing2D;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Verifies that implicit tiles never replace a nonconstant sixteen-sample mask.</summary>
public sealed partial class ScanlineCoveragePlanTests
{
    private static uint Location(ScanlineCoveragePlan2D plan, int shape, int x, int y)
    {
        int header = 2 + ((shape - (int)plan.Metadata[0]) * 4);
        uint start = plan.Metadata[header + 1], pitch = plan.Metadata[header + 2];
        if (plan.Metadata[header] == 0)
        {
            return start + ((uint)y * pitch) + ((uint)x / 2);
        }

        uint tile = plan.Metadata[start + (((uint)y / 8) * pitch) + ((uint)x / 8)];
        return tile >= ScanlineCoveragePlan2D.Empty ? tile : tile + (((uint)y & 7) * 4) + (((uint)x & 7) / 2);
    }

    private static uint Scalar(ScanlineCoveragePlan2D.Shape shape, int x, int y)
    {
        uint mask = 0;
        for (int sy = 0; sy < 4; sy++)
        {
            float py = y + ((sy + 0.5f) / 4);
            for (int sx = 0; sx < 4; sx++)
            {
                float px = x + ((sx + 0.5f) / 4);
                if (px < shape.Clip.X || px >= shape.Clip.Z || py < shape.Clip.Y || py >= shape.Clip.W)
                {
                    continue;
                }

                int winding = 0;
                foreach (Vector4 raw in shape.Edges)
                {
                    Vector4 edge = raw + new Vector4(shape.Shift, shape.Shift.X, shape.Shift.Y);
                    if (((edge.Y <= py && edge.W > py) || (edge.W <= py && edge.Y > py)) && edge.X + ((py - edge.Y) * (edge.Z - edge.X) / (edge.W - edge.Y)) <= px)
                    {
                        winding += edge.W > edge.Y ? 1 : -1;
                    }
                }

                if (shape.Rule == FillRule2D.EvenOdd ? (winding & 1) != 0 : winding != 0)
                {
                    mask |= 1u << ((sy * 4) + sx);
                }
            }
        }

        return mask;
    }

    private static Vector4[] Box(float left, float top, float right, float bottom) => [new(left, top, right, top), new(right, top, right, bottom), new(right, bottom, left, bottom), new(left, bottom, left, top)];
}
