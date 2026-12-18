using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;
using Lumyte.Tests;
using Xunit;

namespace Lumyte.Graphics.Svg.Tests;

/// <summary>Checks SVG lowering at the 2D boundary independently of the renderer and GPU backend.</summary>
public sealed class SvgDrawingTests
{
    /// <summary>SVG geometry carries the caller transform and root viewport clip to Drawing2D.</summary>
    [Fact]
    public void SolidSvgEmitsTransformedClippedRedGeometry()
    {
        var svg = SvgDocument2D.Parse("<svg xmlns='http://www.w3.org/2000/svg' width='16' height='16'><rect x='4' y='4' width='20' height='20' fill='red'/></svg>"u8);
        var canvas = new Fake2D();
        canvas.Begin();
        canvas.Translate(new(4, 4));
        svg.Draw(canvas);
        FillPathCommand2D command = Assert.IsType<FillPathCommand2D>(Assert.Single(canvas.End().ObservedCommands()));
        Assert.Equal(new Vector2(16), svg.Size);
        Assert.Equal(new Rect2D(4, 4, 20, 20), command.Path.ControlBounds);
        Assert.Equal(new SRgba<float>(1, 0, 0, 1), Assert.IsType<SolidPaintNode2D>(command.Paint.Root).Color);
        Assert.Equal(Matrix3x2.CreateTranslation(4, 4), command.State.Transform);
        ClipElement2D clip = Assert.Single(command.State.Clip.Elements);
        Assert.Equal(new Rect2D(0, 0, 16, 16), clip.Path.ControlBounds);
        Assert.Equal(Matrix3x2.CreateTranslation(4, 4), clip.Transform);
    }

    /// <summary>Replay restores caller state and preserves painter order across repeated SVG instances.</summary>
    [Fact]
    public void SvgReplayRestoresCallerClipAndTransform()
    {
        var svg = SvgDocument2D.Parse("<svg xmlns='http://www.w3.org/2000/svg' width='16' height='16'><rect width='8' height='8' fill='red'/></svg>"u8);
        var canvas = new Fake2D();
        canvas.Begin();
        canvas.Translate(new(3, 5));
        canvas.ClipRect(new(0, 0, 40, 40));
        svg.Draw(canvas);
        canvas.FillRect(new(20, 20, 2, 2), new SRgba<float>(0, 1, 0, 1));
        svg.Draw(canvas);
        DrawingCommand2D[] commands = canvas.End().ObservedCommands().ToArray();
        Assert.Equal(3, commands.Length);
        Assert.IsType<FillPathCommand2D>(commands[0]);
        FillRectCommand2D overlay = Assert.IsType<FillRectCommand2D>(commands[1]);
        Assert.Equal(new Rect2D(20, 20, 2, 2), overlay.Rect);
        Assert.Equal(new SRgba<float>(0, 1, 0, 1), Assert.IsType<SolidPaintNode2D>(overlay.Paint.Root).Color);
        Assert.Equal(Matrix3x2.CreateTranslation(3, 5), overlay.State.Transform);
        Assert.Single(overlay.State.Clip.Elements);
        Assert.Equal(2, commands[0].State.Clip.Elements.Count);
        Assert.Equal(2, commands[2].State.Clip.Elements.Count);
        Assert.Equal(commands[0].State.Transform, commands[2].State.Transform);
    }
}
