using Lumyte.Graphics.Drawing2D;
using Lumyte.Maps.UI;
using Lumyte.Mathematics.Colors;
using Lumyte.Memory;
using Lumyte.Resources;
using Lumyte.Tests;
using Lumyte.UI;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Checks map lowering at the 2D boundary without a graphics device.</summary>
public sealed partial class SessionTests
{
    /// <summary>Background, polygon holes and ordered road passes are preserved before rasterization.</summary>
    /// <returns>The CPU drawing contract checks.</returns>
    [Fact]
    public async Task MapEmitsPolygonHolesAndOrderedRoadPassesAsync()
    {
        await using var memory = new MemoryManager();
        var stage = new Stage();
        stage.CompleteGeometry();
        await using var manager = new ResourceManager("gpu-map", new Source(), [stage], memory, new Runtime());
        var style = new MapStyle("test", "v1", new(0, 0, 0, 1), [new("water", new(0, 0, 1, 1)), new("roads", new(1, 0, 0, 1), new StrokeStyle2D { Width = 8 }), new("roads", new(1, 1, 1, 1), new StrokeStyle2D { Width = 4 })]);
        await using var session = new MapSession(manager, new Tiles(), style, new(), [new(1, 0, 0)]);
        session.SetCamera(new(-90, 66.51326044311186, 1));
        session.SetViewport(new(64, 64));
        await AdoptAsync(session);
        var canvas = new Fake2D();
        canvas.Begin();
        session.Record(canvas);
        DrawList2D list = canvas.End();

        Assert.Collection(
            list.ObservedCommands(),
            command =>
            {
                FillRectCommand2D background = Assert.IsType<FillRectCommand2D>(command);
                Assert.Equal(new Rect2D(0, 0, 64, 64), background.Rect);
                Assert.Equal(new SRgba<float>(0, 0, 0, 1), Assert.IsType<SolidPaintNode2D>(background.Paint.Root).Color);
            },
            command =>
            {
                FillPathCommand2D water = Assert.IsType<FillPathCommand2D>(command);
                Assert.Equal(new SRgba<float>(0, 0, 1, 1), Assert.IsType<SolidPaintNode2D>(water.Paint.Root).Color);
                Assert.Equal(2, water.Path.Segments.Count(segment => segment.Verb == PathVerb2D.Close));
                Assert.NotEmpty(water.State.Clip.Elements);
            },
            command => Road(command, 8, new(1, 0, 0, 1)),
            command => Road(command, 4, new(1, 1, 1, 1)));

        using var surface = new UiSurface(new MapView { Session = session, ClipToBounds = true });
        surface.SetViewport(new(64, 64));
        using UiDrawingScene2D scene = surface.CreateDrawingScene();
        scene.Update();
        Assert.Equal(1, scene.LastRecordingCount);
        scene.Update();
        Assert.Equal(0, scene.LastRecordingCount);
        var replay = new Fake2D();
        replay.Begin();
        surface.Record(replay);
        DrawingCommand2D[] repeated = replay.End().ObservedCommands().ToArray();
        Assert.Equal(list.Count, repeated.Length);
        Assert.Equal(list.ObservedCommands().Select(command => command.GetType()), repeated.Select(command => command.GetType()));
        Assert.Equal(
            list.ObservedCommands().OfType<StrokePathCommand2D>().Select(command => command.Style.Width),
            repeated.OfType<StrokePathCommand2D>().Select(command => command.Style.Width));

        static void Road(DrawingCommand2D command, float width, SRgba<float> color)
        {
            StrokePathCommand2D road = Assert.IsType<StrokePathCommand2D>(command);
            Assert.Equal(width, road.Style.Width);
            Assert.Equal(color, Assert.IsType<SolidPaintNode2D>(road.Paint.Root).Color);
            Assert.NotEmpty(road.Path.Segments);
            Assert.NotEmpty(road.State.Clip.Elements);
        }
    }
}
