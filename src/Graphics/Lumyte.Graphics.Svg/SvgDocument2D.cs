using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;

namespace Lumyte.Graphics.Svg;

/// <summary>An immutable, GPU-independent static SVG snapshot backed by existing 2D commands.</summary>
public sealed class SvgDocument2D
{
    private const int MaximumInputBytes = 4 * 1024 * 1024;
    private readonly DrawList2D _drawing;

    private SvgDocument2D(float width, float height, DrawList2D drawing)
    {
        Size = new(width, height);
        _drawing = drawing;
    }

    /// <summary>Gets the intrinsic viewport size in logical pixels (96 DPI).</summary>
    public Vector2 Size { get; }

    /// <summary>Parses UTF-8 XML with pinned usvg, rejecting unsupported normalized output.</summary>
    /// <param name="utf8">At most 4 MiB of uncompressed UTF-8 SVG. No files, network or fonts are loaded.</param>
    /// <returns>An independent managed snapshot; native storage is released before return.</returns>
    /// <exception cref="FormatException">Invalid SVG or an unsupported source element or normalized feature.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The input exceeds 4 MiB.</exception>
    public static unsafe SvgDocument2D Parse(ReadOnlySpan<byte> utf8)
    {
        if (utf8.Length > MaximumInputBytes)
        {
            throw new ArgumentOutOfRangeException(nameof(utf8), "SVG input exceeds 4 MiB.");
        }

        // An empty span has a null fixed pointer; diagnose it consistently with malformed XML.
        if (utf8.IsEmpty)
        {
            throw new FormatException("SVG input is empty.");
        }

        nint document;
        fixed (byte* input = utf8)
        {
            document = NativeMethods.ls_parse(input, (nuint)utf8.Length);
        }

        if (document == 0)
        {
            throw new FormatException("Native SVG parser rejected the input arguments.");
        }

        try
        {
            byte* error = NativeMethods.ls_error(document, out nuint errorLength);
            if (errorLength != 0)
            {
                throw new FormatException(Encoding.UTF8.GetString(new ReadOnlySpan<byte>(error, checked((int)errorLength))));
            }

            float* data = NativeMethods.ls_words(document, out nuint count);
            return Import(new ReadOnlySpan<float>(data, checked((int)count)));
        }
        finally
        {
            NativeMethods.ls_free(document);
        }
    }

    /// <summary>Replays under the caller's current transform and clip without changing their state.</summary>
    /// <param name="canvas">An active pure or RenderGraph canvas recording.</param>
    public void Draw(DrawingCanvas2D canvas)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        canvas.Replay(_drawing);
    }

    private static SvgDocument2D Import(ReadOnlySpan<float> words)
    {
        float width = words[0];
        float height = words[1];
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.ClipRect(new(0, 0, width, height));
        var groups = new Stack<(Canvas2D Parent, float Opacity, PaintGraph2D? Mask)>();
        var maskParents = new Stack<Canvas2D>();
        int index = 2;
        List<(Path2D Path, FillRule2D Rule)>? clipUnion = null;
        while (index < words.Length)
        {
            int operation = checked((int)words[index++]);
            if (operation == 11)
            {
                groups.Push((canvas, words[index++], null));
                canvas = new Canvas2D();
                canvas.Begin();
                continue;
            }

            if (operation == 12)
            {
                DrawList2D contents = canvas.End();
                (Canvas2D parent, float opacity, PaintGraph2D? mask) = groups.Pop();
                canvas = parent;
                PaintGraph2D graph = ComposeGroup(contents);
                if (mask is not null)
                {
                    graph = PaintGraph2D.Composite(graph, mask, CompositeMode2D.SrcIn);
                }

                canvas.DrawPaintGraph(PaintGraph2D.Opacity(opacity, graph));
                continue;
            }

            if (operation == 13)
            {
                maskParents.Push(canvas);
                canvas = new Canvas2D();
                canvas.Begin();
                continue;
            }

            if (operation == 14)
            {
                PaintGraph2D mask = ComposeGroup(canvas.End());
                canvas = maskParents.Pop();
                (Canvas2D parent, float opacity, _) = groups.Pop();
                groups.Push((parent, opacity, mask));
                continue;
            }

            if (operation == 3)
            {
                canvas.Save();
                continue;
            }

            if (operation == 4)
            {
                canvas.Restore();
                continue;
            }

            if (operation == 5)
            {
                clipUnion = [];
                continue;
            }

            if (operation == 6)
            {
                if (clipUnion!.Count == 0)
                {
                    canvas.ClipRect(new(0, 0, 0, 0));
                }
                else
                {
                    canvas.ClipPathUnion(clipUnion);
                }

                clipUnion = null;
                continue;
            }

            bool stroke = operation is 1 or 8 or 10;
            var transform = new Matrix3x2(words[index], words[index + 1], words[index + 2], words[index + 3], words[index + 4], words[index + 5]);
            index += 6;
            var color = new SRgba<float>(words[index], words[index + 1], words[index + 2], words[index + 3]);
            index += 4;
            FillRule2D rule = words[index++] == 0 ? FillRule2D.NonZero : FillRule2D.EvenOdd;
            StrokeStyle2D? style = null;
            if (stroke)
            {
                style = new()
                {
                    Width = words[index],
                    Cap = words[index + 1] switch { 0 => LineCap2D.Butt, 1 => LineCap2D.Round, _ => LineCap2D.Square },
                    Join = words[index + 2] switch { 0 => LineJoin2D.Miter, 1 => LineJoin2D.Round, _ => LineJoin2D.Bevel },
                    MiterLimit = words[index + 3],
                };
                index += 4;
            }

            var paint = PaintGraph2D.Solid(color);
            if (operation >= 7)
            {
                var c0 = new Vector2(words[index], words[index + 1]);
                float r0 = words[index + 2];
                var c1 = new Vector2(words[index + 3], words[index + 4]);
                float r1 = words[index + 5];
                index += 6;
                var gradientTransform = new Matrix3x2(words[index], words[index + 1], words[index + 2], words[index + 3], words[index + 4], words[index + 5]);
                index += 6;
                var extend = (ExtendMode2D)checked((int)words[index++]);
                int stopCount = checked((int)words[index++]);
                var stops = new ColorStop2D[stopCount];
                for (int stop = 0; stop < stopCount; stop++)
                {
                    stops[stop] = new(words[index], new SRgba<float>(words[index + 1], words[index + 2], words[index + 3], words[index + 4]));
                    index += 5;
                }

                if (operation is 7 or 8)
                {
                    paint = c0 == c1
                        ? PaintGraph2D.Solid(stops[^1].Color)
                        : PaintGraph2D.LinearGradient(c0, c1, stops, extend, interpolateSrgb: true);
                }
                else
                {
                    // SVG constrains the focus to the outer circle. Keep it just inside
                    // the boundary to avoid a degenerate two-circle equation on the GPU.
                    double dx = (double)c0.X - c1.X, dy = (double)c0.Y - c1.Y;
                    double distance = Math.Sqrt((dx * dx) + (dy * dy));
                    if (distance >= r1 && distance > 0)
                    {
                        double scale = (r1 * 0.999999) / distance;
                        c0 = new((float)(c1.X + (dx * scale)), (float)(c1.Y + (dy * scale)));
                    }

                    paint = PaintGraph2D.RadialGradient(c0, r0, c1, r1, stops, extend, interpolateSrgb: true);
                }

                paint = PaintGraph2D.Transform(gradientTransform, paint);
            }

            int segments = checked((int)words[index++]);
            var builder = new PathBuilder2D();
            for (int i = 0; i < segments; i++)
            {
                int verb = (int)words[index++];
                switch (verb)
                {
                    case 0:
                        builder.MoveTo(Point(words, ref index, operation == 2 ? transform : Matrix3x2.Identity));
                        break;
                    case 1:
                        builder.LineTo(Point(words, ref index, operation == 2 ? transform : Matrix3x2.Identity));
                        break;
                    case 2:
                        builder.QuadraticTo(Point(words, ref index, operation == 2 ? transform : Matrix3x2.Identity), Point(words, ref index, operation == 2 ? transform : Matrix3x2.Identity));
                        break;
                    case 3:
                        builder.CubicTo(Point(words, ref index, operation == 2 ? transform : Matrix3x2.Identity), Point(words, ref index, operation == 2 ? transform : Matrix3x2.Identity), Point(words, ref index, operation == 2 ? transform : Matrix3x2.Identity));
                        break;
                    case 4:
                        builder.Close();
                        break;
                    default:
                        throw new FormatException("Invalid native SVG path verb.");
                }
            }

            if (operation == 2)
            {
                clipUnion!.Add((builder.Build(), rule));
                continue;
            }

            canvas.Save();
            canvas.ConcatTransform(transform);
            if (style is null)
            {
                canvas.FillPath(builder.Build(), paint, rule);
            }
            else
            {
                canvas.StrokePath(builder.Build(), paint, style);
            }

            canvas.Restore();
        }

        return new(width, height, canvas.End());
    }

    // SVG normal groups have no destination-dependent blends. Their complete
    // isolated vector source can therefore be evaluated as one paint DAG.
    private static PaintGraph2D ComposeGroup(DrawList2D contents)
    {
        var children = new PaintGraph2D[contents.Commands.Count];
        for (int i = 0; i < children.Length; i++)
        {
            DrawingCommand2D command = contents.Commands[i];
            PaintGraph2D graph = command switch
            {
                FillPathCommand2D fill => PaintGraph2D.Clip(fill.Path, fill.Paint, fill.Rule),
                DrawPaintGraphCommand2D nested => nested.Graph,
                _ => throw new FormatException("Unsupported command in SVG opacity group."),
            };
            graph = PaintGraph2D.Transform(command.State.Transform, graph);
            IReadOnlyList<ClipElement2D> clips = command.State.Clip.Elements;
            for (int clip = 0; clip < clips.Count;)
            {
                List<PaintGraph2D> union = [];
                do
                {
                    ClipElement2D element = clips[clip++];
                    union.Add(PaintGraph2D.Transform(element.Transform, PaintGraph2D.Clip(
                        element.Path, PaintGraph2D.Solid(new SRgba<float>(1, 1, 1, 1)), element.Rule)));
                }
                while (clip < clips.Count && clips[clip].UnionWithPrevious);

                graph = PaintGraph2D.Composite(graph, PaintGraph2D.Layers(union.ToArray()), CompositeMode2D.SrcIn);
            }

            children[i] = graph;
        }

        return PaintGraph2D.Layers(children);
    }

    private static Vector2 Point(ReadOnlySpan<float> words, ref int index, Matrix3x2 transform)
    {
        var point = new Vector2(words[index], words[index + 1]);
        index += 2;
        return Vector2.Transform(point, transform);
    }

    private static unsafe class NativeMethods
    {
        [DllImport("lumyte_svg_usvg", CallingConvention = CallingConvention.Cdecl)]
        internal static extern nint ls_parse(byte* data, nuint length);

        [DllImport("lumyte_svg_usvg", CallingConvention = CallingConvention.Cdecl)]
        internal static extern float* ls_words(nint document, out nuint length);

        [DllImport("lumyte_svg_usvg", CallingConvention = CallingConvention.Cdecl)]
        internal static extern byte* ls_error(nint document, out nuint length);

        [DllImport("lumyte_svg_usvg", CallingConvention = CallingConvention.Cdecl)]
        internal static extern void ls_free(nint document);
    }
}
