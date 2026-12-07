namespace Lumyte.Graphics.Drawing2D;

/// <summary>Describes screen execution separately from local-content readiness.</summary>
public sealed record DrawingTileStatistics2D
{
    /// <summary>Gets the total physical screen tiles.</summary>
    public long TotalTiles { get; init; }

    /// <summary>Gets fully prepared tiles; missing bounds conservatively mark the whole screen incomplete.</summary>
    public long CompleteTiles { get; init; }

    /// <summary>Gets the number of conservatively incomplete screen tiles.</summary>
    public long IncompleteTiles => TotalTiles - CompleteTiles;

    /// <summary>Gets the number of approximated groups; direct record execution evaluates current samples exactly.</summary>
    public int ApproximateGroups { get; init; }

    /// <summary>Gets tile-range references, including common ranges once.</summary>
    public long References { get; init; }

    /// <summary>Gets conservative tile-plan storage.</summary>
    public long PlanBytes { get; init; }

    /// <summary>Gets additional tile scratch bytes.</summary>
    public long ScratchBytes { get; init; }

    /// <summary>Gets intervals returned to ordinary full-target rendering.</summary>
    public int FallbackIntervals { get; init; }
}
