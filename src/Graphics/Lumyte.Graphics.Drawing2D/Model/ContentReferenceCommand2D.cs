using System.Numerics;

namespace Lumyte.Graphics.Drawing2D;

internal sealed record ContentReferenceCommand2D(IReadOnlyList<ContentReferenceCommand2D.Instance> Instances, DrawingState2D State) : DrawingCommand2D(State)
{
    internal readonly record struct Instance(DrawList2D Content, PrecomputedDrawingContent2D? Prepared, Matrix3x2 Transform);
}
