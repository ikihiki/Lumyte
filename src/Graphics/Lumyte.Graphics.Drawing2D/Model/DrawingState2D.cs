using System.Numerics;

namespace Lumyte.Graphics.Drawing2D;

/// <summary>An immutable drawing-state snapshot.</summary>
/// <param name="Transform">The local-to-root logical transform.</param>
/// <param name="Clip">The intersection of captured geometric clips.</param>
public sealed record DrawingState2D(Matrix3x2 Transform, ClipStack2D Clip)
{
    /// <summary>Gets a value indicating whether FillPath integrates shape coverage across subpixel samples; clips and paints retain their own sampling.</summary>
    public bool PathAntialias { get; init; } = true;

    /// <summary>Gets an optional stable logical identity for progressive preparation; it does not alter drawing semantics.</summary>
    public object? PreparationGroup { get; init; }

    /// <summary>Gets the finite invertible mapping from the preparation group's logical space to the root view.</summary>
    public Matrix3x2 PreparationTransform { get; init; } = Matrix3x2.Identity;

    internal PrecomputedDrawingContent2D? Precomputation { get; init; }
}
