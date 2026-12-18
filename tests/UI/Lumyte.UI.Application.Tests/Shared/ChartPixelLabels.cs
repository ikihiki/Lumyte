using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.UI.Media;

namespace Lumyte.UI.Application.Tests;

/// <summary>Checks composed hosted retained frames without a desktop.</summary>
public sealed partial class HostedRetainedCommandTests
{
    private sealed class ChartPixelLabels : ITextLayoutProvider
    {
        public TextLayout2D CreateLayout(string value, float maximumWidth, Lumyte.UI.Styling.TextStyle? style = null)
        {
            var bounds = new Rect2D(0, 0, Math.Min(value.Length * 2, maximumWidth), 4);
            return TextLayout2D.FromDrawings(value, bounds, bounds, 1, new TextDrawing2D[]
            {
                new TextPaintGeometry2D(PaintGraph2D.Solid(new(1, 0, 0, 1)), bounds),
            });
        }
    }
}
