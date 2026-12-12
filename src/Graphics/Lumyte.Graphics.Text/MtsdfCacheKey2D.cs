using System.Runtime.InteropServices;

namespace Lumyte.Graphics.Text;

// Context options fix the Unicode block size and generation algorithm; no managed owner enters the key.
[StructLayout(LayoutKind.Sequential, Size = 16)]
internal readonly record struct MtsdfCacheKey2D(ulong SourceId, uint FirstScalar, ushort Resolution, ushort DistanceRange)
{
    private const int ExponentBias = 149;
    private const float ResolutionMargin = 33f / 32f;
    private const ushort CoverageFlag = 0x8000;
    private const int CoverageBias = 8192;

    internal bool IsCoverage => (Resolution & CoverageFlag) != 0;

    internal float GenerationScale => IsCoverage
        ? MathF.Pow(2, ((Resolution & ~CoverageFlag) - CoverageBias) / 32f)
        : MathF.ScaleB(ResolutionMargin, Resolution - ExponentBias);

    internal float CoverageRadius => DistanceRange / 8f;

    // A nearest-quarter bucket is generated at its upper edge, never below the requested distance.
    internal float GenerationRange => (DistanceRange + 0.5f) * 0.25f;

    internal static bool TryCreateCoverage(ulong sourceId, int firstScalar, float density, float radiusPixels, out MtsdfCacheKey2D key)
    {
        key = default;
        if (sourceId == 0 || (uint)firstScalar > 0x10ffff || !float.IsFinite(density) || density <= 0
            || !float.IsFinite(radiusPixels) || radiusPixels < 0 || radiusPixels > 8)
        {
            return false;
        }

        int scale = (int)MathF.Round(32 * MathF.Log2(density)) + CoverageBias;
        if (scale is < 0 or >= CoverageFlag)
        {
            return false;
        }

        key = new(sourceId, (uint)firstScalar, (ushort)(scale | CoverageFlag), (ushort)MathF.Round(radiusPixels * 8));
        return float.IsFinite(key.GenerationScale) && key.GenerationScale > 0;
    }

    internal static bool TryCreate(ulong sourceId, int firstScalar, float density, float radius, out MtsdfCacheKey2D key)
    {
        key = default;
        if (sourceId == 0 || (uint)firstScalar > 0x10ffff || !float.IsFinite(density) || density <= 0 || !float.IsFinite(radius) || radius < 0)
        {
            return false;
        }

        int exponent = MathF.ILogB(density);
        float resolution = MathF.ScaleB(ResolutionMargin, exponent);
        if (resolution < density)
        {
            resolution = MathF.ScaleB(ResolutionMargin, ++exponent);
        }

        if (!float.IsFinite(resolution) || resolution <= 0)
        {
            return false;
        }

        float requiredRange = Math.Max(8, (2 * radius * resolution) + 4);
        float units = MathF.Round(requiredRange * 4);
        if (!float.IsFinite(units) || units > ushort.MaxValue)
        {
            return false;
        }

        key = new(sourceId, (uint)firstScalar, checked((ushort)(exponent + ExponentBias)), (ushort)units);
        return true;
    }
}
