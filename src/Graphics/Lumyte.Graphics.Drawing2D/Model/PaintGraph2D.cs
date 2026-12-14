using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Mathematics.Colors;

namespace Lumyte.Graphics.Drawing2D;

/// <summary>An immutable paint DAG, built through validated factories and borrowing referenced image resources.</summary>
public sealed class PaintGraph2D
{
    private const int MaximumDepth = 128;
    private const int MaximumExpandedNodes = 65536;
    private readonly int _depth;
    private readonly int _expandedNodes;

    private PaintGraph2D(PaintNode2D root, int depth = 1, int expandedNodes = 1)
    {
        if (depth > MaximumDepth || expandedNodes > MaximumExpandedNodes)
        {
            throw new ArgumentException("The paint graph exceeds the depth or expanded evaluation budget.");
        }

        Root = root;
        _depth = depth;
        _expandedNodes = expandedNodes;
    }

    /// <summary>Gets the immutable public node tree; shared child nodes preserve graph sharing.</summary>
    public PaintNode2D Root { get; }

    /// <summary>Creates a spatially constant straight-alpha sRGB paint.</summary>
    /// <param name="color">The finite color with components between zero and one.</param>
    /// <returns>The immutable paint graph.</returns>
    public static PaintGraph2D Solid(SRgba<float> color)
    {
        ModelValidation2D.Color(color, nameof(color));
        return new PaintGraph2D(new SolidPaintNode2D(color));
    }

    /// <summary>Creates a two-point gradient, normalized to the equivalent three-point definition.</summary>
    /// <param name="start">The finite start point.</param>
    /// <param name="end">The distinct finite end point.</param>
    /// <param name="stops">Nondecreasing finite color stops, copied in order.</param>
    /// <param name="extend">The extension rule.</param>
    /// <param name="interpolateSrgb">Interpolate straight-alpha sRGB, then decode once; false preserves linear-light interpolation.</param>
    /// <returns>The immutable paint graph.</returns>
    public static PaintGraph2D LinearGradient(Vector2 start, Vector2 end, ReadOnlySpan<ColorStop2D> stops, ExtendMode2D extend = ExtendMode2D.Pad, bool interpolateSrgb = false)
    {
        ModelValidation2D.Vector(start, nameof(start));
        ModelValidation2D.Vector(end, nameof(end));
        if (start == end)
        {
            throw new ArgumentException("Two-point gradients require distinct endpoints.", nameof(end));
        }

        Vector2 difference = end - start;
        return LinearGradient(start, end, start + new Vector2(-difference.Y, difference.X), stops, extend, interpolateSrgb);
    }

    /// <summary>Creates a full three-point COLRv1 linear gradient, preserving degenerate definitions.</summary>
    /// <param name="p0">The gradient origin.</param>
    /// <param name="p1">The point at gradient coordinate one.</param>
    /// <param name="p2">The direction defining the origin's perpendicular line.</param>
    /// <param name="stops">Nondecreasing finite color stops, copied in order.</param>
    /// <param name="extend">The extension rule.</param>
    /// <param name="interpolateSrgb">Interpolate straight-alpha sRGB, then decode once; false preserves linear-light interpolation.</param>
    /// <returns>The immutable paint graph.</returns>
    public static PaintGraph2D LinearGradient(Vector2 p0, Vector2 p1, Vector2 p2, ReadOnlySpan<ColorStop2D> stops, ExtendMode2D extend, bool interpolateSrgb = false)
    {
        ModelValidation2D.Vector(p0, nameof(p0));
        ModelValidation2D.Vector(p1, nameof(p1));
        ModelValidation2D.Vector(p2, nameof(p2));
        ModelValidation2D.EnumValue(extend, nameof(extend));
        return new PaintGraph2D(new LinearPaintNode2D(p0, p1, p2, SnapshotStops(stops), extend) { InterpolateSrgb = interpolateSrgb });
    }

    /// <summary>Creates a full two-circle COLRv1 radial gradient.</summary>
    /// <param name="c0">The finite first center.</param>
    /// <param name="r0">The finite signed first radius.</param>
    /// <param name="c1">The finite second center.</param>
    /// <param name="r1">The finite signed second radius.</param>
    /// <param name="stops">Nondecreasing finite color stops, copied in order.</param>
    /// <param name="extend">The extension rule.</param>
    /// <param name="interpolateSrgb">Interpolate straight-alpha sRGB, then decode once; false preserves linear-light interpolation.</param>
    /// <returns>The immutable paint graph.</returns>
    public static PaintGraph2D RadialGradient(Vector2 c0, float r0, Vector2 c1, float r1, ReadOnlySpan<ColorStop2D> stops, ExtendMode2D extend, bool interpolateSrgb = false)
    {
        ModelValidation2D.Vector(c0, nameof(c0));
        ModelValidation2D.Vector(c1, nameof(c1));
        ModelValidation2D.Finite(r0, nameof(r0));
        ModelValidation2D.Finite(r1, nameof(r1));
        ModelValidation2D.EnumValue(extend, nameof(extend));
        return new PaintGraph2D(new RadialPaintNode2D(c0, r0, c1, r1, SnapshotStops(stops), extend) { InterpolateSrgb = interpolateSrgb });
    }

    /// <summary>Creates a concentric radial gradient with a zero-radius inner circle.</summary>
    /// <param name="center">The finite center.</param>
    /// <param name="radius">The finite positive outer radius.</param>
    /// <param name="stops">Nondecreasing finite color stops, copied in order.</param>
    /// <param name="extend">The extension rule.</param>
    /// <param name="interpolateSrgb">Interpolate straight-alpha sRGB, then decode once; false preserves linear-light interpolation.</param>
    /// <returns>The immutable paint graph.</returns>
    public static PaintGraph2D RadialGradient(Vector2 center, float radius, ReadOnlySpan<ColorStop2D> stops, ExtendMode2D extend = ExtendMode2D.Pad, bool interpolateSrgb = false)
    {
        ModelValidation2D.Positive(radius, nameof(radius));
        return RadialGradient(center, 0, center, radius, stops, extend, interpolateSrgb);
    }

    /// <summary>Creates a sweep gradient in radians, clockwise from positive X in Y-down coordinates.</summary>
    /// <param name="center">The finite center.</param>
    /// <param name="startAngle">The finite start angle.</param>
    /// <param name="endAngle">The finite end angle.</param>
    /// <param name="stops">Nondecreasing finite color stops, copied in order.</param>
    /// <param name="extend">The extension rule.</param>
    /// <returns>The immutable paint graph.</returns>
    public static PaintGraph2D SweepGradient(Vector2 center, float startAngle, float endAngle, ReadOnlySpan<ColorStop2D> stops, ExtendMode2D extend)
    {
        ModelValidation2D.Vector(center, nameof(center));
        ModelValidation2D.Finite(startAngle, nameof(startAngle));
        ModelValidation2D.Finite(endAngle, nameof(endAngle));
        ModelValidation2D.EnumValue(extend, nameof(extend));
        return new PaintGraph2D(new SweepPaintNode2D(center, startAngle, endAngle, SnapshotStops(stops), extend));
    }

    /// <summary>Creates a source-relative image pattern after validating and snapshotting its settings.</summary>
    /// <param name="pattern">The borrowed view and immutable sampling settings.</param>
    /// <returns>The immutable paint graph.</returns>
    public static PaintGraph2D ImagePattern(ImagePattern2D pattern)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        ModelValidation2D.ColorView(pattern.View, nameof(pattern));
        ModelValidation2D.Source(pattern.Source, pattern.View, nameof(pattern), integer: true);
        ModelValidation2D.EnumValue(pattern.Alpha, nameof(pattern));
        ModelValidation2D.EnumValue(pattern.TileX, nameof(pattern));
        ModelValidation2D.EnumValue(pattern.TileY, nameof(pattern));
        ModelValidation2D.EnumValue(pattern.Filter, nameof(pattern));
        ModelValidation2D.Matrix(pattern.PatternToLocal, nameof(pattern));
        if (!Matrix3x2.Invert(pattern.PatternToLocal, out Matrix3x2 inverse))
        {
            throw new ArgumentException("The pattern transform must be invertible.", nameof(pattern));
        }

        ModelValidation2D.Matrix(inverse, nameof(pattern));
        return new PaintGraph2D(new ImagePaintNode2D(pattern with { }));
    }

    /// <summary>Masks paint with an MSDF or MTSDF atlas region, retaining sharp corners under magnification.</summary>
    /// <param name="pattern">The borrowed linear RGBA atlas, integer source region and source-relative transform. Sampling is normalized to raw, linear-filtered channels with transparent extension.</param>
    /// <param name="distanceRange">The positive finite total encoded range in source texels; 0.5 is the contour and values above 0.5 are inside.</param>
    /// <param name="paint">The immutable paint in the same logical coordinates as the field.</param>
    /// <param name="mode">RGB median for MSDF, with alpha true-distance minification fallback for MTSDF.</param>
    /// <returns>The immutable masked paint graph, borrowing the atlas until GPU completion.</returns>
    public static PaintGraph2D DistanceField(ImagePattern2D pattern, float distanceRange, PaintGraph2D paint, DistanceFieldMode2D mode = DistanceFieldMode2D.Msdf)
        => CreateField(pattern, distanceRange, paint, mode);

    /// <summary>Multiplies paint by a precomputed coverage channel in a linear mask image.</summary>
    /// <param name="pattern">The borrowed Rg8Unorm, Rgba8Unorm or Rgba16Float atlas region.</param>
    /// <param name="channel">The channel containing coverage from zero to one.</param>
    /// <param name="paint">The immutable paint masked by the sampled coverage.</param>
    /// <param name="sampler">Optional borrowed sampler for prepared image rendering.</param>
    /// <param name="immutableContent">Whether the sampled region and padding remain unchanged until retirement.</param>
    /// <returns>The masked paint graph, borrowing the atlas through GPU completion.</returns>
    public static PaintGraph2D CoverageMask(ImagePattern2D pattern, CoverageChannel2D channel, PaintGraph2D paint, IGraphicsSampler? sampler = null, bool immutableContent = false)
    {
        ModelValidation2D.EnumValue(channel, nameof(channel));
        return CreateField(pattern, 1, paint, DistanceFieldMode2D.Mtsdf, channel, sampler, immutableContent);
    }

    /// <summary>Multiplies the completed child graph's premultiplied RGBA once.</summary>
    /// <param name="opacity">The finite multiplier between zero and one.</param>
    /// <param name="child">The immutable child graph.</param>
    /// <returns>The immutable paint graph.</returns>
    public static PaintGraph2D Opacity(float opacity, PaintGraph2D child)
    {
        ModelValidation2D.Unit(opacity, nameof(opacity));
        ArgumentNullException.ThrowIfNull(child);
        return Unary(new OpacityPaintNode2D(opacity, child.Root), child);
    }

    /// <summary>Composites isolated source and backdrop subgraphs in linear-light premultiplied RGBA.</summary>
    /// <param name="source">The immutable source paint.</param>
    /// <param name="backdrop">The immutable backdrop paint; it does not sample the render target.</param>
    /// <param name="mode">The COLR compositing operator.</param>
    /// <returns>An immutable paint graph which preserves operand order and graph isolation.</returns>
    public static PaintGraph2D Composite(PaintGraph2D source, PaintGraph2D backdrop, CompositeMode2D mode = CompositeMode2D.SrcOver)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(backdrop);
        ModelValidation2D.EnumValue(mode, nameof(mode));
        return new PaintGraph2D(
            new CompositePaintNode2D(source.Root, backdrop.Root, mode),
            Math.Max(source._depth, backdrop._depth) + 1,
            source._expandedNodes + backdrop._expandedNodes + 1);
    }

    /// <summary>Clips paint to an immutable path in the same local coordinate space.</summary>
    /// <param name="path">The immutable clipping path.</param>
    /// <param name="paint">The immutable child graph.</param>
    /// <param name="rule">The path fill rule.</param>
    /// <returns>The immutable paint graph.</returns>
    public static PaintGraph2D Clip(Path2D path, PaintGraph2D paint, FillRule2D rule = FillRule2D.NonZero)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(paint);
        ModelValidation2D.EnumValue(rule, nameof(rule));
        return Unary(new ClipPaintNode2D(path, rule, paint.Root), paint);
    }

    /// <summary>Transforms the complete child graph including its geometric clips.</summary>
    /// <param name="transform">The finite affine transform; singular transforms retain their geometry semantics.</param>
    /// <param name="child">The immutable child graph.</param>
    /// <returns>The immutable paint graph.</returns>
    public static PaintGraph2D Transform(Matrix3x2 transform, PaintGraph2D child)
    {
        ModelValidation2D.Matrix(transform, nameof(transform));
        ArgumentNullException.ThrowIfNull(child);
        return Unary(new TransformPaintNode2D(transform, child.Root), child);
    }

    /// <summary>Composites copied child references in order using source-over; an empty list is transparent.</summary>
    /// <param name="children">The immutable child graphs in painter order.</param>
    /// <returns>The immutable paint graph.</returns>
    public static PaintGraph2D Layers(ReadOnlySpan<PaintGraph2D> children)
    {
        var nodes = new PaintNode2D[children.Length];
        int depth = 1;
        int expanded = 1;
        for (int i = 0; i < children.Length; i++)
        {
            PaintGraph2D child = children[i];
            ArgumentNullException.ThrowIfNull(child, nameof(children));
            depth = Math.Max(depth, child._depth + 1);
            expanded = checked(expanded + child._expandedNodes);
            if (expanded > MaximumExpandedNodes)
            {
                throw new ArgumentException("The paint graph exceeds the expanded evaluation budget.", nameof(children));
            }

            nodes[i] = child.Root;
        }

        return new PaintGraph2D(new LayersPaintNode2D(Array.AsReadOnly(nodes)), depth, expanded);
    }

    /// <summary>Masks paint with an externally prepared distance image and an optional true-distance outset.</summary>
    /// <param name="pattern">The borrowed immutable atlas region.</param>
    /// <param name="distanceRange">The positive full encoded distance range in texels.</param>
    /// <param name="paint">The ordinary logical paint.</param>
    /// <param name="mode">The distance encoding.</param>
    /// <param name="options">The boundary, finite offset and optional borrowed linear sampler.</param>
    /// <returns>A generic prepared distance-image paint.</returns>
    public static PaintGraph2D DistanceField(ImagePattern2D pattern, float distanceRange, PaintGraph2D paint, DistanceFieldMode2D mode, DistanceFieldDrawOptions2D options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ModelValidation2D.EnumValue(options.Boundary, nameof(options));
        ModelValidation2D.Finite(options.OutsetTexels, nameof(options));
        if (options.Boundary == DistanceFieldBoundary2D.TrueDistance && mode != DistanceFieldMode2D.Mtsdf)
        {
            throw new NotSupportedException("True-distance outsets require an MTSDF image.");
        }

        return CreateField(pattern, distanceRange, paint, mode, null, options.Sampler, options.ImmutableContent, options.Boundary, options.OutsetTexels);
    }

    private static PaintGraph2D CreateField(
        ImagePattern2D pattern,
        float distanceRange,
        PaintGraph2D paint,
        DistanceFieldMode2D mode,
        CoverageChannel2D? channel = null,
        IGraphicsSampler? sampler = null,
        bool immutableContent = false,
        DistanceFieldBoundary2D boundary = default,
        float outsetTexels = 0)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        ArgumentNullException.ThrowIfNull(paint);
        ArgumentNullException.ThrowIfNull(pattern.View);
        ModelValidation2D.Positive(distanceRange, nameof(distanceRange));
        ModelValidation2D.EnumValue(mode, nameof(mode));
        if (sampler is not null)
        {
            ModelValidation2D.Sampler(sampler, nameof(sampler));
        }

        if (pattern.View.Info.Format is not TextureFormat.Rgba8Unorm and not TextureFormat.Rgba16Float
            && !(channel.HasValue && pattern.View.Info.Format == TextureFormat.Rg8Unorm))
        {
            throw new ArgumentException("Mask images require linear RGBA storage or, for coverage only, Rg8Unorm.", nameof(pattern));
        }

        var normalized = (ImagePaintNode2D)ImagePattern(pattern with
        {
            Alpha = AlphaRepresentation2D.Premultiplied,
            TileX = ImageTileMode2D.Decal,
            TileY = ImageTileMode2D.Decal,
            Filter = ImageFilter2D.Linear,
        }).Root;
        var mask = new DistanceFieldPaintNode2D(normalized.Pattern, distanceRange, mode, paint.Root)
        {
            CoverageChannel = channel,
            Boundary = boundary,
            NormalizedOutset = outsetTexels / distanceRange,
            Sampler = sampler,
            ImmutableSource = immutableContent,
        };
        return Unary(mask, paint);
    }

    private static PaintGraph2D Unary(PaintNode2D root, PaintGraph2D child) => new(root, child._depth + 1, child._expandedNodes + 1);

    private static IReadOnlyList<ColorStop2D> SnapshotStops(ReadOnlySpan<ColorStop2D> stops)
    {
        float previous = float.NegativeInfinity;
        foreach (ColorStop2D stop in stops)
        {
            ModelValidation2D.Finite(stop.Offset, nameof(stops));
            ModelValidation2D.Color(stop.Color, nameof(stops));
            if (stop.Offset < previous)
            {
                throw new ArgumentException("Color stops must be in nondecreasing offset order.", nameof(stops));
            }

            previous = stop.Offset;
        }

        return Array.AsReadOnly(stops.ToArray());
    }
}
