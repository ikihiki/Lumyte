using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Bounded borrowed path-image factories and compact numeric/image remapping.</summary>
public sealed class PolylineImageTests
{
    /// <summary>Point snapshots normalize duplicates; image validation, precision bounds and degenerate paths reject.</summary>
    [Fact]
    public void SnapshotAndAdmission()
    {
        using var texture = new DispatchTexture();
        using IGraphicsTextureView view = texture.CreateView();
        var pattern = new ImagePattern2D { View = view, Source = new(1, 1, 2, 2), PatternToLocal = Matrix3x2.CreateScale(8) * Matrix3x2.CreateTranslation(3, -8), TileY = ImageTileMode2D.Clamp };
        Vector2[] points = [new(0, 0), new(0, 0), new(100, 0), new(100, 100)];
        var paint = PaintGraph2D.PolylineImagePattern(points, pattern);
        PolylineImagePaintNode2D node = Assert.IsType<PolylineImagePaintNode2D>(paint.Root);
        Array.Fill(points, Vector2.One);
        Assert.Equal(new Vector2[] { new(0, 0), new(100, 0), new(100, 100) }, node.Points);
        Assert.NotSame(pattern, node.Pattern);
        Assert.Same(view, node.Pattern.View);
        Assert.Throws<ArgumentOutOfRangeException>(() => PaintGraph2D.PolylineImagePattern(new Vector2[1026], pattern));
        Assert.Throws<ArgumentException>(() => PaintGraph2D.PolylineImagePattern([Vector2.Zero, Vector2.Zero], pattern));
        Assert.Throws<ArgumentOutOfRangeException>(() => PaintGraph2D.PolylineImagePattern([Vector2.Zero, new(1048577, 0)], pattern));
        Assert.Throws<ArgumentOutOfRangeException>(() => PaintGraph2D.PolylineImagePattern([new(-1000000, 0), new(1000000, 0)], pattern));
        Assert.Throws<ArgumentException>(() => PaintGraph2D.PolylineImagePattern([Vector2.Zero, Vector2.One], pattern with { PatternToLocal = default }));
        Assert.False(texture.Disposed);
    }

    /// <summary>Native instruction and compact leaf retain independent path transform, pattern inverse, metric and borrowed image.</summary>
    /// <param name="opacity">Wrap image in a composite graph.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CompactPathImage(bool opacity)
    {
        using var texture = new DispatchTexture();
        using IGraphicsTextureView view = texture.CreateView();
        var paint = PaintGraph2D.PolylineImagePattern([new(0, 0), new(100, 0), new(100, 100)], new() { View = view, Source = new(1, 1, 2, 2), PatternToLocal = Matrix3x2.CreateScale(8) * Matrix3x2.CreateTranslation(3, -8), TileY = ImageTileMode2D.Clamp });
        if (opacity)
        {
            paint = PaintGraph2D.Opacity(0.5f, paint);
        }

        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.Translate(new(2, 3));
        canvas.FillRect(new(0, 0, 200, 200), paint);
        DrawingCommand2D command = Assert.Single(canvas.End().Commands);
        var target = new DrawingTargetInfo2D { Description = new() { Width = 256, Height = 256, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment } };
        var clips = new ClipNormalizationCache2D(target);
        using var plan = new ArgumentTablePlan(new ProfilingDevice());
        var program = new DrawingProgram2D(plan.CreateShaderResources(), target, clips);
        uint root = program.Compile(command);
        program.ValidateFiniteData();
        DrawingInstruction node = Assert.Single(program.Instructions, item => item.Kind == 20);
        Assert.Equal(new Vector4(1, 0, -2, 0), node.T0);
        Assert.Equal(new Vector4(0.125f, 0, -0.375f, 0), program.Data[(int)node.First]);
        var page = new DrawRecordPage2D();
        NormalizedClip2D clip = clips.Get(command.State.Clip, Matrix3x2.Identity, command.State.Clip.Elements);
        Assert.False(page.FitsAddition(program, root, clip, default, 96, out _, out _));
        Assert.True(page.FitsAddition(program, root, clip, default, 4096, out _, out _));
        page.Add(command, program, root, new(0, 0, 256, 256), clip);
        DrawDirectoryEntry2D leaf = Assert.Single(page.Paints, item => item.Kind == 11);
        Vector4 metric = page.Numeric[(int)leaf.PayloadOffset16 + 2];
        Assert.Equal(2, metric.Y);
        Assert.Equal(200, metric.Z);
        Assert.True(metric.X + (metric.Y * 2) <= page.Numeric.Count);
        Vector4 mapping = page.Numeric[(int)leaf.PayloadOffset16 + 3];
        Assert.Equal(0u, BitConverter.SingleToUInt32Bits(mapping.X));
        uint matrix = BitConverter.SingleToUInt32Bits(mapping.Y);
        Assert.Equal(new Vector4(0.125f, 0, -0.375f, 0), page.Numeric[(int)matrix]);
        Assert.Single(page.Images);
        Assert.False(texture.Disposed);
    }
}
