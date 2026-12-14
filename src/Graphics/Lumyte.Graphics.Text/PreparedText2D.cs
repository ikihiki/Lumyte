using Lumyte.Graphics.Drawing2D;

namespace Lumyte.Graphics.Text;

/// <summary>The immutable commands and logical metrics for prepared text.</summary>
/// <param name="Commands">Borrowed 2D commands in layout coordinates. Insert or retain before further recording or publication.</param>
/// <param name="Bounds">Ink bounds of the layout, before optional halo.</param>
/// <param name="AdvanceBounds">Typographic bounds, including whitespace.</param>
/// <param name="LineCount">Number of laid out lines.</param>
public readonly record struct PreparedText2D(DrawList2D Commands, Rect2D Bounds, Rect2D AdvanceBounds, int LineCount)
{
    /// <summary>Retains the commands of a borrowed style result across cache evictions.</summary>
    /// <returns>A caller-owned lease.</returns>
    public TextDrawingLease2D Retain()
    {
        if (Commands is null)
        {
            throw new InvalidOperationException("An empty text result has no commands to retain.");
        }

        return new(Commands);
    }
}
