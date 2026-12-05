using System.Numerics;
using System.Reflection;
using Lumyte.Graphics.Abstractions;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Immutable FillPath sampling snapshots across scopes, replay and both fill rules.</summary>
public sealed class PathAntialiasTests
{
    /// <summary>Defaults stay integrated; save/restore/reset and replay preserve explicitly captured sampling.</summary>
    [Fact]
    public void StateScopeAndReplay()
    {
        var canvas = new Canvas2D();
        Assert.Throws<InvalidOperationException>(() => canvas.SetPathAntialias(false));
        canvas.Begin();
        canvas.Save();
        canvas.SetPathAntialias(false);
        canvas.FillPath(Triangle(), new SRgba<float>(1, 0, 0, 1));
        canvas.Restore();
        canvas.FillPath(Triangle(), new SRgba<float>(0, 1, 0, 1));
        DrawList2D source = canvas.End();
        Assert.False(source.Commands[0].State.PathAntialias);
        Assert.True(source.Commands[1].State.PathAntialias);
        canvas.Begin();
        canvas.SetPathAntialias(false);
        canvas.Translate(new(3, 4));
        canvas.Replay(source);
        DrawList2D replay = canvas.End();
        Assert.False(replay.Commands[0].State.PathAntialias);
        Assert.True(replay.Commands[1].State.PathAntialias);
        Assert.Equal(new Vector2(3, 4), replay.Commands[0].State.Transform.Translation);
        canvas.Begin();
        canvas.FillPath(Triangle(), new SRgba<float>(1, 0, 0, 1));
        Assert.True(Assert.Single(canvas.End().Commands).State.PathAntialias);
    }

    /// <summary>Native path mode carries a separate hard-mask bit without overwriting winding or inverse transforms.</summary>
    /// <param name="rule">Nonzero or even-odd winding.</param>
    /// <param name="enabled">Integrated versus physical-center shape testing.</param>
    [Theory]
    [InlineData(FillRule2D.NonZero, false)]
    [InlineData(FillRule2D.NonZero, true)]
    [InlineData(FillRule2D.EvenOdd, false)]
    [InlineData(FillRule2D.EvenOdd, true)]
    public void CompiledPathMode(FillRule2D rule, bool enabled)
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.Translate(new(3, 4));
        canvas.SetPathAntialias(enabled);
        canvas.FillPath(Triangle(), new SRgba<float>(1, 0, 0, 1), rule);
        DrawingCommand2D command = Assert.Single(canvas.End().Commands);
        var target = new DrawingTargetInfo2D { Description = new TextureDesc { Width = 100, Height = 100, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment }, PixelScale = 2 };
        var program = new DrawingProgram2D(new ArgumentTablePlan(new ProfilingDevice()).CreateShaderResources(), target);
        _ = program.Compile(command);
        program.ValidateFiniteData();
        DrawingInstruction path = Assert.Single(program.Instructions, instruction => instruction.Kind == 4);
        Assert.Equal((uint)rule | (enabled ? 0u : 2u), path.Mode);
        Assert.Equal(new Vector4(0.5f, 0, -3, 0), path.T0);
        Assert.Equal(new Vector4(0, 0.5f, -4, 0), path.T1);
    }

    /// <summary>Retained scene transform rebasing does not reset the captured path sampling property.</summary>
    [Fact]
    public void RetainedTransformPreservesCoverage()
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.SetPathAntialias(false);
        canvas.FillPath(Triangle(), new SRgba<float>(1, 0, 0, 1));
        DrawList2D source = canvas.End();
        MethodInfo transform = typeof(Renderer2D).GetMethod("TransformPages", BindingFlags.Static | BindingFlags.NonPublic)!;
        var rebased = (DrawList2D)transform.Invoke(null, [new[] { source }, Matrix3x2.CreateTranslation(8, 9), Array.Empty<DrawingSceneClip2D>(), 0, int.MaxValue])!;
        Assert.False(Assert.Single(rebased.Commands).State.PathAntialias);
        Assert.Equal(new Vector2(8, 9), rebased.Commands[0].State.Transform.Translation);
        Assert.Equal(Matrix3x2.Identity, source.Commands[0].State.Transform);
    }

    private static Path2D Triangle()
    {
        var path = new PathBuilder2D();
        path.MoveTo(Vector2.Zero);
        path.LineTo(new(20, 0));
        path.LineTo(new(0, 20));
        path.Close();
        return path.Build();
    }
}
