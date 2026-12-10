using System.Numerics;

namespace Lumyte.Graphics.Drawing2D;

/// <summary>Places reusable CPU analysis relative to the current canvas.</summary>
/// <param name="Content">The immutable CPU result.</param>
/// <param name="Transform">The finite content-to-parent transform.</param>
public readonly record struct PrecomputedDrawingContentInstance2D(PrecomputedDrawingContent2D Content, Matrix3x2 Transform);
