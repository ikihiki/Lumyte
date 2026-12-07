namespace Lumyte.Graphics.Drawing2D;

/// <summary>Bounds device-independent content analysis and its approximation profile.</summary>
public sealed record DrawingContentPrecomputationOptions2D
{
    /// <summary>Gets the expected physical pixels per content unit; rendering checks actual precision again.</summary>
    public float ExpectedMaximumPhysicalScale { get; init; } = 1;

    /// <summary>Gets the positive conservative CPU reservation for the resulting snapshot.</summary>
    public long MaxCpuBytes { get; init; } = 16 * 1024 * 1024;

    /// <summary>Gets a value indicating whether unsupported or over-budget path analysis may be deferred to exact host preparation.</summary>
    /// <remarks>Original commands and paths must still fit the reservation. Cancellation and input validation are never deferred.</remarks>
    public bool AllowDeferredGeometry { get; init; }
}
