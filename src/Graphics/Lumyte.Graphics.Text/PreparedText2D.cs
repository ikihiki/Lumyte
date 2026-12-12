using Lumyte.Graphics.Drawing2D;

namespace Lumyte.Graphics.Text;

/// <summary>The immutable commands and logical metrics for prepared text.</summary>
/// <param name="Commands">Ordinary reusable 2D commands in layout coordinates.</param>
/// <param name="Bounds">Ink bounds of the layout, before optional halo.</param>
/// <param name="AdvanceBounds">Typographic bounds, including whitespace.</param>
/// <param name="LineCount">Number of laid out lines.</param>
public readonly record struct PreparedText2D(DrawList2D Commands, Rect2D Bounds, Rect2D AdvanceBounds, int LineCount);
