using Lumyte.UI;
using Xunit;
using static Lumyte.UI.CoreCompose;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Checks UI recording against immutable Drawing2D command snapshots across the library boundary.</summary>
public sealed partial class UiRecordingTests
{
    /// <summary>Checks the same connected surface and canvas support sequential use from a worker thread.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Trait("Execution", "Integration")]
    [Fact]
    public async Task RecordingHasNoCreatorThreadAffinityAsync()
    {
        Lumyte.UI.CoreCompose.Definitions.Rectangle rectangle = Rectangle(fill: _red);
        using var surface = new UiSurface(rectangle);
        surface.SetViewport(new(10, 20));
        var canvas = new Canvas2D();
        await Task.Run(() =>
        {
            rectangle.Fill = _blue;
            canvas.Begin();
            surface.Record(canvas);
        });
        Assert.Equal(_blue, Color(Assert.IsType<FillRectCommand2D>(Assert.Single(canvas.End().Commands))));
    }
}
