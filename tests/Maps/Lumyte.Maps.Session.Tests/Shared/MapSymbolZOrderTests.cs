using Lumyte.Graphics.Drawing2D;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Painter sorting is independent from collision placement and uses original symbol anchors.</summary>
public sealed partial class MapVisualTests
{
    private static FillPathCommand2D[] SymbolOrderFills(MapSession map)
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        map.Record(canvas);
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        return ((IReadOnlyList<DrawingCommand2D>)property.GetValue(canvas.End())!).OfType<FillPathCommand2D>().ToArray();
    }
}
