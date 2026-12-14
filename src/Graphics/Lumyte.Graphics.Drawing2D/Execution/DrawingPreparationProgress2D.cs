namespace Lumyte.Graphics.Drawing2D;

/// <summary>Reports CPU analysis readiness independently of GPU submission completion.</summary>
public sealed record DrawingPreparationProgress2D
{
    /// <summary>Gets the number of contents with reusable local analysis.</summary>
    public int ReadyGroups { get; init; }

    /// <summary>Gets the number of contents still waiting for analysis or admission.</summary>
    public int PendingGroups { get; init; }

    /// <summary>Gets the number of failed analyses.</summary>
    public int FailedGroups { get; init; }

    /// <summary>Gets conservative owned CPU bytes, including in-progress reservations.</summary>
    public long CpuBytes { get; init; }

    /// <summary>Gets the remaining confirmed copy bytes for this frame's admitted assets, including device copies.</summary>
    public long PendingUploadBytes { get; init; }

    /// <summary>Gets cumulative completed local analysis builds.</summary>
    public long Builds { get; init; }

    /// <summary>Gets the last slice's elapsed CPU preparation wall time.</summary>
    public double ElapsedMilliseconds { get; init; }

    /// <summary>Gets the maximum observed cooperative slice time.</summary>
    public double MaximumSliceMilliseconds { get; init; }

    /// <summary>Gets an admission or analysis error, without concealing partial publication.</summary>
    public string? Error { get; init; }
}
