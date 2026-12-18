using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;

namespace Lumyte.Documentation.Drawing2D.Browser;

// A small, closed set of vector primitives for animation lessons only. Use the
// actual C# recording, never a second implementation of the animation in JS.
internal readonly record struct MotionShape(bool Circle, float X, float Y, float Width, float Height, float Radius, string Fill)
{
    internal static MotionShape[] Record(DrawList2D list)
    {
        var shapes = new MotionShape[list.Count];
        for (int i = 0; i < shapes.Length; i++)
        {
            DrawingCommand2D command = list.DirectCommands[i];
            if (!command.State.Transform.IsIdentity || command.State.Clip.Elements.Count != 0)
            {
                throw new NotSupportedException("The motion preview requires unclipped logical coordinates.");
            }

            shapes[i] = command switch
            {
                FillCircleCommand2D circle => new(true, circle.Center.X, circle.Center.Y, 0, 0, circle.Radius, FillColor(circle.Paint)),
                FillRectCommand2D rect => Rectangle(rect.Rect, 0, rect.Paint),
                FillRoundedRectCommand2D rounded => Rectangle(rounded.Rect, rounded.Radius, rounded.Paint),
                _ => throw new NotSupportedException("Unsupported motion preview primitive."),
            };
        }

        return shapes;
    }

    internal static string FillColor(PaintGraph2D paint)
    {
        if (paint.Root is not SolidPaintNode2D solid)
        {
            throw new NotSupportedException("The vector preview requires solid colors.");
        }

        SRgba<float> color = solid.Color;
        return FormattableString.Invariant($"rgba({color.R * 255},{color.G * 255},{color.B * 255},{color.A})");
    }

    private static MotionShape Rectangle(Rect2D rect, float radius, PaintGraph2D paint) =>
        new(false, rect.X, rect.Y, rect.Width, rect.Height, radius, FillColor(paint));
}
