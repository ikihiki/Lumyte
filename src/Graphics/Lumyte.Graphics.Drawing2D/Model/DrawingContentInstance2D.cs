using System.Numerics;

namespace Lumyte.Graphics.Drawing2D;

/// <summary>Places immutable CPU content relative to the current canvas.</summary>
/// <param name="Content">The immutable borrowed content.</param>
/// <param name="Transform">The finite content-to-parent transform.</param>
public readonly record struct DrawingContentInstance2D(DrawList2D Content, Matrix3x2 Transform);
