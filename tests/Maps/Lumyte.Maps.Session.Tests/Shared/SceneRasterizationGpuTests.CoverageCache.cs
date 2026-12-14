using System.Text.Json;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Checks persistent scanline masks against the original scratch renderer.</summary>
public sealed partial class SceneRasterizationGpuTests
{
    private static CoverageDiagnostic LastCoverageDiagnostic(string path)
    {
        using var document = JsonDocument.Parse(File.ReadLines(path).Last());
        JsonElement root = document.RootElement;
        return new(root.GetProperty("cacheHits").GetInt32(), root.GetProperty("computeBatches").GetInt32(), root.GetProperty("dispatches").GetInt32(), root.GetProperty("retainedBytes").GetInt64(), root.GetProperty("maskBytes").GetInt64(), root.GetProperty("cachedBatches").GetInt32(), root.GetProperty("retainedAssets").GetInt32(), root.GetProperty("cachedStrokeBytes").GetInt64(), root.GetProperty("strokeMaskHits").GetInt32(), root.GetProperty("strokeMaskPasses").GetInt32());
    }

    private static DrawList2D CoverageContent(float tint)
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.ClipRect(new(1.375f, 2.625f, 251.25f, 158.5f));
        var hole = new PathBuilder2D();
        AppendCoverageBox(hole, 4.125f, 4.375f, 251.875f, 158.625f);
        AppendCoverageBox(hole, 31.875f, 31.625f, 160.125f, 128.375f);
        canvas.FillPath(hole.Build(), new SRgba<float>(0.9f, 0.15f + tint, 0.1f, 0.65f), FillRule2D.EvenOdd);
        canvas.FillPath(CoverageBox(24.375f, 16.125f, 220.625f, 141.875f), new SRgba<float>(0.1f, 0.4f, 0.9f, 0.45f));
        var line = new PathBuilder2D();
        line.MoveTo(new(9.125f, 72.375f));
        line.LineTo(new(244.875f, 120.625f));
        canvas.StrokePath(line.Build(), new SRgba<float>(0.95f, 0.85f, 0.1f, 0.8f), new() { Width = 7.5f });
        var crossed = new PathBuilder2D();
        crossed.MoveTo(new(16.125f, 20.375f));
        crossed.LineTo(new(240.875f, 146.625f));
        crossed.LineTo(new(16.125f, 146.625f));
        crossed.LineTo(new(240.875f, 20.375f));
        crossed.Close();
        canvas.FillPath(crossed.Build(), new SRgba<float>(0.15f, 0.8f, 0.25f, 0.35f));
        return canvas.End();
    }

    private static Path2D CoverageDenseBox()
    {
        var path = new PathBuilder2D();
        AppendCoverageBox(path, 0, 0, 256, 256);

        // Opposing coincident edges leave the red rectangle unchanged while
        // conservatively marking every tile as a boundary tile. This keeps
        // the eviction fixture under pressure after constant-tile compression.
        for (int x = 0; x < 256; x += 8)
        {
            path.MoveTo(new(x, 0));
            path.LineTo(new(x, 256));
            path.Close();
        }

        return path.Build();
    }

    private static Path2D CoverageBox(float left, float top, float right, float bottom)
    {
        var path = new PathBuilder2D();
        AppendCoverageBox(path, left, top, right, bottom);
        return path.Build();
    }

    private static void AppendCoverageBox(PathBuilder2D path, float left, float top, float right, float bottom)
    {
        path.MoveTo(new(left, top));
        path.LineTo(new(right, top));
        path.LineTo(new(right, bottom));
        path.LineTo(new(left, bottom));
        path.Close();
    }

    private readonly record struct CoverageDiagnostic(int CacheHits, int ComputeBatches, int Dispatches, long RetainedBytes, long MaskBytes, int CachedBatches, int RetainedAssets, long CachedStrokeBytes, int StrokeMaskHits, int StrokeMaskPasses);
}
