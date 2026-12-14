using System.Numerics;
using System.Text;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Svg;
using Xunit;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Exercises real usvg parsing through existing 2D command and geometry compilation.</summary>
[Trait("Execution", "Integration")]
public sealed class SvgTests
{
    /// <summary>CSS, use, arcs, viewBox, fill rules and transforms survive the native boundary.</summary>
    [Fact]
    public void ParsesResolvedGeometryAndReplaysWithoutChangingState()
    {
        SvgDocument2D svg = Parse("""
            <svg xmlns="http://www.w3.org/2000/svg" width="40" height="20" viewBox="0 0 20 10">
            <style>.icon {fill:red;fill-rule:evenodd}</style>
            <defs><path id="p" class="icon" d="M1 1a2 2 0 0 1 4 0L5 5Z"/></defs>
            <use href="#p" x="2"/></svg>
            """);
        Assert.Equal(new Vector2(40, 20), svg.Size);
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.Translate(new(3, 4));
        svg.Draw(canvas);
        canvas.FillRect(new(0, 0, 1, 1), new Lumyte.Mathematics.Colors.SRgba<float>(0, 0, 0, 1));
        DrawList2D list = canvas.End();
        FillPathCommand2D path = Assert.IsType<FillPathCommand2D>(list.Commands[0]);
        Assert.Equal(FillRule2D.EvenOdd, path.Rule);
        Assert.Contains(path.Path.Segments, segment => segment.Verb == PathVerb2D.Cubic);
        Assert.Equal(new Matrix3x2(2, 0, 0, 2, 7, 4), path.State.Transform);
        Assert.Single(path.State.Clip.Elements);
        Assert.Empty(list.Commands[1].State.Clip.Elements);
        Assert.Equal(Matrix3x2.CreateTranslation(3, 4), list.Commands[1].State.Transform);
        Assert.Equal(1, Assert.IsType<SolidPaintNode2D>(path.Paint.Root).Color.R);
        List<PathFlattening2D.Contour> contours = PathFlattening2D.Flatten(path.Path, path.State.Transform);
        Assert.NotEmpty(contours);
        var program = new DrawingProgram2D(new ArgumentTablePlan(new ProfilingDevice()).CreateShaderResources(), new DrawingTargetInfo2D
        {
            Description = new TextureDesc { Width = 64, Height = 64, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment },
        });
        program.Compile(path);
        program.ValidateFiniteData();
        Assert.NotEmpty(program.Instructions);
        Assert.True(contours[0].Closed);
    }

    /// <summary>Solid strokes retain width, joins, caps and SVG paint order.</summary>
    [Fact]
    public void PreservesStrokeAndPaintOrder()
    {
        SvgDocument2D svg = Parse("<svg xmlns='http://www.w3.org/2000/svg' width='10' height='10'><path d='M1 1L8 8' fill='red' stroke='blue' stroke-width='2' stroke-linecap='round' stroke-linejoin='bevel' paint-order='stroke fill'/></svg>");
        var canvas = new Canvas2D();
        canvas.Begin();
        svg.Draw(canvas);
        DrawList2D list = canvas.End();
        StrokePathCommand2D stroke = Assert.IsType<StrokePathCommand2D>(list.Commands[0]);
        Assert.Equal(2, stroke.Style.Width);
        Assert.Equal(LineCap2D.Round, stroke.Style.Cap);
        Assert.Equal(LineJoin2D.Bevel, stroke.Style.Join);
        Assert.IsType<FillPathCommand2D>(list.Commands[1]);
        Assert.NotEmpty(PathFlattening2D.Stroke(PathFlattening2D.Flatten(stroke.Path, Matrix3x2.Identity), stroke.Style, stroke.State.Transform));
    }

    /// <summary>Dash splitting happens before the SVG transform and retains stroke style.</summary>
    [Fact]
    public void PreservesDashedStrokeGeometryAndCallerState()
    {
        SvgDocument2D svg = Parse("<svg xmlns='http://www.w3.org/2000/svg' width='40' height='20'><path d='M0 5H20' fill='none' stroke='red' stroke-width='2' stroke-linecap='round' stroke-dasharray='4 2' stroke-dashoffset='2' transform='scale(2 1)'/></svg>");
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.Translate(new(3, 4));
        svg.Draw(canvas);
        canvas.FillRect(new(0, 0, 1, 1), new Lumyte.Mathematics.Colors.SRgba<float>(0, 0, 0, 1));
        DrawList2D list = canvas.End();
        StrokePathCommand2D stroke = Assert.IsType<StrokePathCommand2D>(list.Commands[0]);
        Assert.Equal(2, stroke.Style.Width);
        Assert.Equal(LineCap2D.Round, stroke.Style.Cap);
        Assert.Equal(new Matrix3x2(2, 0, 0, 1, 3, 4), stroke.State.Transform);
        Assert.Equal(4, stroke.Path.Segments.Count(segment => segment.Verb == PathVerb2D.Move));
        Assert.NotEmpty(PathFlattening2D.Stroke(PathFlattening2D.Flatten(stroke.Path, Matrix3x2.Identity), stroke.Style, stroke.State.Transform));
        Assert.Empty(list.Commands[1].State.Clip.Elements);
        Assert.Equal(Matrix3x2.CreateTranslation(3, 4), list.Commands[1].State.Transform);
    }

    /// <summary>Vector clips intersect, transform independently, and do not leak to siblings.</summary>
    [Fact]
    public void ReplaysNestedSinglePathClipsWithoutLeakingState()
    {
        SvgDocument2D svg = Parse("""
            <svg xmlns="http://www.w3.org/2000/svg" width="40" height="40">
            <defs>
            <clipPath id="a" transform="translate(2 3)"><path clip-rule="evenodd" d="M0 0H8V8H0Z M2 2H6V6H2Z"/></clipPath>
            <clipPath id="b"><circle cx="4" cy="4" r="4"/></clipPath>
            </defs>
            <g transform="translate(5 6)" clip-path="url(#a)">
            <rect width="10" height="10" clip-path="url(#b)"/></g>
            <rect width="2" height="2"/>
            </svg>
            """);
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.Translate(new(10, 20));
        svg.Draw(canvas);
        DrawList2D list = canvas.End();
        Assert.Equal(2, list.Commands.Count);
        Assert.Equal(3, list.Commands[0].State.Clip.Elements.Count);
        Assert.Single(list.Commands[1].State.Clip.Elements);
        ClipElement2D outer = list.Commands[0].State.Clip.Elements[1];
        Assert.Equal(FillRule2D.EvenOdd, outer.Rule);
        Assert.Equal(new Vector2(7, 9), outer.Path.Segments[0].P0);
        Assert.Equal(Matrix3x2.CreateTranslation(10, 20), outer.Transform);
    }

    /// <summary>Sibling clip contours remain a union with independent rules rather than cancelling or intersecting.</summary>
    [Fact]
    public void ImportsSiblingClipUnion()
    {
        SvgDocument2D svg = Parse("""
            <svg xmlns="http://www.w3.org/2000/svg" width="20" height="20">
            <defs><clipPath id="c">
            <path d="M1 1H9L1 9Z"/>
            <path clip-rule="evenodd" d="M1 1V9L9 1Z"/>
            </clipPath></defs>
            <rect width="20" height="20" clip-path="url(#c)"/>
            </svg>
            """);
        var canvas = new Canvas2D();
        canvas.Begin();
        svg.Draw(canvas);
        DrawList2D list = canvas.End();
        IReadOnlyList<ClipElement2D> clips = list.Commands[0].State.Clip.Elements;
        Assert.Equal(3, clips.Count);
        Assert.False(clips[1].UnionWithPrevious);
        Assert.True(clips[2].UnionWithPrevious);
        Assert.Equal(FillRule2D.EvenOdd, clips[2].Rule);
    }

    /// <summary>Resolved SVG gradients preserve transforms, spread, alpha and encoded-sRGB interpolation.</summary>
    [Fact]
    public void ImportsLinearAndRadialGradients()
    {
        SvgDocument2D svg = Parse("""
            <svg xmlns="http://www.w3.org/2000/svg" width="20" height="20">
            <defs>
            <linearGradient id="l" spreadMethod="reflect"><stop stop-color="red" stop-opacity=".5"/><stop offset="1" stop-color="blue"/></linearGradient>
            <radialGradient id="r" cx=".5" cy=".5" r=".5" fx=".25" fy=".25"><stop stop-color="black"/><stop offset="1" stop-color="white"/></radialGradient>
            </defs>
            <rect width="20" height="10" fill="url(#l)" fill-opacity=".5"/>
            <path d="M0 12L20 18" stroke="url(#r)" stroke-width="2" fill="none"/>
            </svg>
            """);
        var canvas = new Canvas2D();
        canvas.Begin();
        svg.Draw(canvas);
        DrawList2D list = canvas.End();
        TransformPaintNode2D linearTransform = Assert.IsType<TransformPaintNode2D>(Assert.IsType<FillPathCommand2D>(list.Commands[0]).Paint.Root);
        LinearPaintNode2D linear = Assert.IsType<LinearPaintNode2D>(linearTransform.Child);
        Assert.True(linear.InterpolateSrgb);
        Assert.Equal(ExtendMode2D.Reflect, linear.Extend);
        Assert.Equal(0.25f, linear.Stops[0].Color.A);
        Assert.Equal(0.5f, linear.Stops[^1].Color.A);
        TransformPaintNode2D radialTransform = Assert.IsType<TransformPaintNode2D>(Assert.IsType<StrokePathCommand2D>(list.Commands[1]).Paint.Root);
        Assert.True(Assert.IsType<RadialPaintNode2D>(radialTransform.Child).InterpolateSrgb);
    }

    /// <summary>Coincident linear endpoints paint the final stop including paint opacity.</summary>
    /// <param name="paintKind">The SVG paint attribute.</param>
    [Theory]
    [InlineData("fill")]
    [InlineData("stroke")]
    public void CoincidentGradientUsesLastStop(string paintKind)
    {
        SvgDocument2D svg = Parse($"<svg xmlns='http://www.w3.org/2000/svg' width='20' height='20'><defs><linearGradient id='g' x1='0' y1='0' x2='0' y2='0'><stop stop-color='red'/><stop offset='1' stop-color='blue' stop-opacity='.5'/></linearGradient></defs><rect width='20' height='20' {paintKind}='url(#g)' {paintKind}-opacity='.5'/></svg>");
        var canvas = new Canvas2D();
        canvas.Begin();
        svg.Draw(canvas);
        DrawList2D list = canvas.End();
        PaintGraph2D paint = paintKind == "fill"
            ? Assert.IsType<FillPathCommand2D>(list.Commands[0]).Paint
            : Assert.IsType<StrokePathCommand2D>(list.Commands[1]).Paint;
        TransformPaintNode2D transform = Assert.IsType<TransformPaintNode2D>(paint.Root);
        SolidPaintNode2D solid = Assert.IsType<SolidPaintNode2D>(transform.Child);
        Assert.Equal(new Lumyte.Mathematics.Colors.SRgba<float>(0, 0, 1, 0.25f), solid.Color);
    }

    /// <summary>External and boundary focal points are projected inside the SVG outer circle.</summary>
    /// <param name="focusX">The focal point x coordinate.</param>
    [Theory]
    [InlineData(10)]
    [InlineData(7)]
    public void RadialFocusIsConstrained(int focusX)
    {
        SvgDocument2D svg = Parse($"<svg xmlns='http://www.w3.org/2000/svg' width='20' height='20'><defs><radialGradient id='g' gradientUnits='userSpaceOnUse' cx='5' cy='5' r='2' fx='{focusX}' fy='5'><stop stop-color='red'/><stop offset='1' stop-color='blue'/></radialGradient></defs><rect width='20' height='20' fill='url(#g)'/></svg>");
        var canvas = new Canvas2D();
        canvas.Begin();
        svg.Draw(canvas);
        TransformPaintNode2D transform = Assert.IsType<TransformPaintNode2D>(Assert.IsType<FillPathCommand2D>(canvas.End().Commands[0]).Paint.Root);
        RadialPaintNode2D radial = Assert.IsType<RadialPaintNode2D>(transform.Child);
        Assert.InRange(Vector2.Distance(radial.C0, radial.C1), 1.99999f, 1.9999999f);
        Assert.Equal(new Vector2(5, 5), radial.C1);
    }

    /// <summary>Group alpha wraps the complete ordered vector source once, including outlined strokes and nested groups.</summary>
    [Fact]
    public void GroupOpacityWrapsCompletedVectorSource()
    {
        SvgDocument2D svg = Parse("""
            <svg xmlns="http://www.w3.org/2000/svg" width="20" height="20">
            <g opacity=".5"><rect width="12" height="12" fill="red"/>
            <g opacity=".5"><path d="M2 2L16 16" stroke="blue" stroke-width="3" stroke-dasharray="2 1"/></g>
            </g><rect x="18" width="2" height="2"/>
            </svg>
            """);
        var canvas = new Canvas2D();
        canvas.Begin();
        svg.Draw(canvas);
        DrawList2D list = canvas.End();
        Assert.Equal(2, list.Commands.Count);
        DrawPaintGraphCommand2D group = Assert.IsType<DrawPaintGraphCommand2D>(list.Commands[0]);
        Assert.Equal(0.5f, Assert.IsType<OpacityPaintNode2D>(group.Graph.Root).Opacity);
        Assert.IsType<FillPathCommand2D>(list.Commands[1]);
    }

    /// <summary>Unrepresentable normalized features fail rather than returning a partial drawing.</summary>
    /// <param name="content">The rejected content.</param>
    /// <param name="diagnostic">The explicit diagnostic fragment.</param>
    [Theory]
    [InlineData("<rect width='8' height='8' shape-rendering='crispEdges'/>", "shape-rendering")]
    [InlineData("<rect width='8' height='8' shape-rendering='optimizeSpeed'/>", "shape-rendering")]
    [InlineData("<path d='M0 0L8 8' vector-effect='non-scaling-stroke'/>", "vector-effect")]
    [InlineData("<defs><mask id='m'><rect width='4' height='4' fill='white'/></mask></defs><rect width='8' height='8' mask='url(#m)'/>", "mask")]
    [InlineData("<defs><filter id='f'><feGaussianBlur stdDeviation='1'/></filter></defs><rect width='8' height='8' filter='url(#f)'/>", "filter")]
    [InlineData("<rect width='8' height='8' style='mix-blend-mode:multiply'/>", "blend")]
    [InlineData("<rect width='8' height='8' color-interpolation='linearRGB'/>", "color-interpolation")]
    [InlineData("<style>.x {color-interpolation:linearRGB}</style>", "color-interpolation")]
    [InlineData("<text>hello</text>", "text")]
    [InlineData("<image href='https://example.invalid/image.png'/>", "image")]
    [InlineData("<image href='file:///etc/passwd'/>", "image")]
    [InlineData("<foreignObject/>", "foreignObject")]
    [InlineData("<script/>", "script")]
    public void RejectsUnsupported(string content, string diagnostic)
    {
        FormatException error = Assert.Throws<FormatException>(() => Parse($"<svg xmlns='http://www.w3.org/2000/svg' width='10' height='10'>{content}</svg>"));
        Assert.Contains(diagnostic, error.Message);
    }

    /// <summary>Malformed input, UTF-8 and budgets have deterministic failures.</summary>
    [Fact]
    public void RejectsInvalidInputAndReleasesNativeResults()
    {
        Assert.Throws<FormatException>(() => SvgDocument2D.Parse([]));
        Assert.Throws<FormatException>(() => SvgDocument2D.Parse([255]));
        Assert.Throws<ArgumentOutOfRangeException>(() => SvgDocument2D.Parse(new byte[(4 * 1024 * 1024) + 1]));
        for (int i = 0; i < 100; i++)
        {
            Assert.Throws<FormatException>(() => Parse("bad XML"));
        }

        Assert.Equal(new Vector2(10, 10), Parse("<svg xmlns='http://www.w3.org/2000/svg' width='10' height='10'/>").Size);
    }

    /// <summary>Parsed paths still respect the downstream transform-dependent geometry budget.</summary>
    [Fact]
    public void DownstreamGeometryBudgetRemainsExplicit()
    {
        var xml = new StringBuilder("<svg xmlns='http://www.w3.org/2000/svg' width='10' height='10'><path d='M0 0");
        for (int i = 0; i < 65537; i++)
        {
            xml.Append(i % 2 == 0 ? "L1 1" : "L2 1");
        }

        xml.Append("'/></svg>");
        SvgDocument2D svg = Parse(xml.ToString());
        var canvas = new Canvas2D();
        canvas.Begin();
        svg.Draw(canvas);
        FillPathCommand2D command = Assert.IsType<FillPathCommand2D>(Assert.Single(canvas.End().Commands));
        Assert.Throws<NotSupportedException>(() => PathFlattening2D.Flatten(command.Path, command.State.Transform));
    }

    private static SvgDocument2D Parse(string xml) => SvgDocument2D.Parse(Encoding.UTF8.GetBytes(xml));
}
