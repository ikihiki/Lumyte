using System.Numerics;

namespace Lumyte.Graphics.Drawing2D;

/// <summary>Controls a frame's view independently of immutable content preparation.</summary>
public sealed record DrawingFrameOptions2D
{
    /// <summary>Gets the finite invertible scene-to-logical-target transform.</summary>
    public Matrix3x2 ViewTransform { get; init; } = Matrix3x2.Identity;

    /// <summary>Gets the publication policy, defaulting to complete exact preparation.</summary>
    public DrawingFrameAvailability2D Availability { get; init; }

    /// <summary>Gets the explicit fallback policy for progressive frames.</summary>
    public DrawingFallbackPolicy2D Fallback { get; init; }

    /// <summary>Gets the positive cooperative CPU analysis budget.</summary>
    public double PreparationBudgetMilliseconds { get; init; } = 2;

    /// <summary>Gets the upload admission budget; zero allows CPU-only progress.</summary>
    public long MaximumUploadBytes { get; init; } = 4 * 1024 * 1024;

    internal void Validate()
    {
        ModelValidation2D.Matrix(ViewTransform, nameof(ViewTransform));
        if (!Matrix3x2.Invert(ViewTransform, out Matrix3x2 inverse) || !Finite(inverse))
        {
            throw new ArgumentException("The view must have a finite inverse.", nameof(ViewTransform));
        }

        ModelValidation2D.EnumValue(Availability, nameof(Availability));
        ModelValidation2D.EnumValue(Fallback, nameof(Fallback));
        if (Availability == DrawingFrameAvailability2D.Complete && Fallback != DrawingFallbackPolicy2D.OmitUnready)
        {
            throw new ArgumentException("Complete frames require exact preparation.", nameof(Fallback));
        }

        if (!double.IsFinite(PreparationBudgetMilliseconds) || PreparationBudgetMilliseconds <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(PreparationBudgetMilliseconds));
        }

        if (MaximumUploadBytes < 0 || (MaximumUploadBytes > 0 && MaximumUploadBytes < 256))
        {
            throw new ArgumentOutOfRangeException(nameof(MaximumUploadBytes), "Use zero or at least 256 bytes for element-aligned upload chunks.");
        }
    }

    private static bool Finite(Matrix3x2 matrix) => float.IsFinite(matrix.M11) && float.IsFinite(matrix.M12) && float.IsFinite(matrix.M21) && float.IsFinite(matrix.M22) && float.IsFinite(matrix.M31) && float.IsFinite(matrix.M32);
}
