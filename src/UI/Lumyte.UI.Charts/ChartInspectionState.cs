using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;

namespace Lumyte.UI.Charts;

internal sealed class ChartInspectionState
{
    internal event Action? Changed;

    internal ChartSelection? Selection { get; private set; }

    internal Rect2D Plot { get; private set; }

    internal Vector2 Position { get; private set; }

    internal TextLayout2D? Label { get; private set; }

    internal void Update(ChartSelection? selection, Rect2D plot, Vector2 position, ChartInspection? options)
    {
        if (Selection == selection && Plot == plot && Position == position)
        {
            return;
        }

        TextLayout2D? label = selection is null || options is null ? null
            : options.Labels.CreateLayout(options.Format(selection), Math.Max(0, plot.Width - 16))
                ?? throw new InvalidOperationException("The text provider returned no snapshot.");
        Selection = selection;
        Plot = plot;
        Position = position;
        Label = label;
        Changed?.Invoke();
    }
}
