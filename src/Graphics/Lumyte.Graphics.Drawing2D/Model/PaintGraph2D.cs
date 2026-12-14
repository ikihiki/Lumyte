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

    /// <summary>Creates a bounded gradient along the nearest segment's cumulative logical arclength.</summary>
    /// <param name="points">Two to1025 finite vertices; adjacent duplicates are normalized.</param>
    /// <param name="stops">Two to256 copied nondecreasing stops in [0,1], extended by endpoint colors.</param>
    /// <param name="interpolateSrgb">Interpolate straight-alpha sRGB, then decode once.</param>
    /// <returns>An immutable path-coordinate paint. Self-crossing ties prefer the earliest segment.</returns>
    public static PaintGraph2D PolylineGradient(ReadOnlySpan<Vector2> points, ReadOnlySpan<ColorStop2D> stops, bool interpolateSrgb = false)
    {
        if (points.Length is < 2 or > 1025 || stops.Length is < 2 or > 256)
        {
            throw new ArgumentOutOfRangeException(nameof(points));
        }

        var normalized = new List<Vector2>(points.Length);
        double total = 0;
        foreach (Vector2 point in points)
        {
            ModelValidation2D.Vector(point, nameof(points));
            if (MathF.Abs(point.X) > 1e12f || MathF.Abs(point.Y) > 1e12f)
            {
                throw new ArgumentOutOfRangeException(nameof(points));
            }

            if (normalized.Count > 0)
            {
                if (normalized[^1] == point)
                {
                    continue;
                }

                double dx = (double)point.X - normalized[^1].X;
                double dy = (double)point.Y - normalized[^1].Y;
                double length = Math.Sqrt((dx * dx) + (dy * dy));
                if (length < 0.0001 || length > 1e12 || total + length > 1e12)
                {
                    throw new ArgumentOutOfRangeException(nameof(points), "Polyline edge/total lengths must remain in the supported finite range.");
                }

                total += length;
            }

            normalized.Add(point);
        }

        if (normalized.Count < 2)
        {
            throw new ArgumentException("The polyline must contain a nonzero edge.", nameof(points));
        }

        IReadOnlyList<ColorStop2D> snapshot = SnapshotStops(stops);
        if (snapshot[0].Offset < 0 || snapshot[^1].Offset > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(stops));
        }

        return new PaintGraph2D(new PolylinePaintNode2D(Array.AsReadOnly(normalized.ToArray()), snapshot, interpolateSrgb));
    }

    /// <summary>Creates a borrowed image pattern along the nearest polyline, without per-segment draw overlap.</summary>
    /// <param name="points">Two to1025 copied finite vertices; duplicates normalize, coordinate/total distance magnitude limited to2^20 logical pixels.</param>
    /// <param name="pattern">Image descriptor; PatternToLocal maps texels to (cumulative distance, signed lateral distance).</param>
    /// <returns>Immutable bounded paint. This is nearest-line UV mapping, not an exact stroke-mesh or MapLibre importer.</returns>
    public static PaintGraph2D PolylineImagePattern(ReadOnlySpan<Vector2> points, ImagePattern2D pattern)
    {
        var image = (ImagePaintNode2D)ImagePattern(pattern).Root;
        var line = (PolylinePaintNode2D)PolylineGradient(points, [new(0, new(0, 0, 0, 1)), new(1, new(1, 1, 1, 1))]).Root;
        double total = 0;
        for (int i = 0; i < line.Points.Count; i++)
        {
            Vector2 point = line.Points[i];
            if (MathF.Abs(point.X) > 1048576 || MathF.Abs(point.Y) > 1048576)
            {
                throw new ArgumentOutOfRangeException(nameof(points));
            }

            if (i > 0)
            {
                total += Vector2.Distance(line.Points[i - 1], point);
            }
        }

        if (total > 1048576)
        {
            throw new ArgumentOutOfRangeException(nameof(points));
        }

        return new PaintGraph2D(new PolylineImagePaintNode2D(line.Points, image.Pattern));
    }

    /// <summary>Creates a bounded polyline gradient preserving explicit original source fractions.</summary>
    /// <param name="points">Two to1025 finite distinct adjacent vertices, in the base polyline factory range.</param>
    /// <param name="sourceProgress">Matching strictly increasing fractions in [0,1], distinct also after float conversion.</param>
    /// <param name="stops">Two to256 normalized copied color stops.</param>
    /// <param name="interpolateSrgb">Interpolate straight-alpha sRGB before decoding.</param>
    /// <returns>Paint with per-edge source interpolation; clipped subsets are never renormalized to0..1.</returns>
    public static PaintGraph2D PolylineGradient(ReadOnlySpan<Vector2> points, ReadOnlySpan<double> sourceProgress, ReadOnlySpan<ColorStop2D> stops, bool interpolateSrgb = false)
    {
        if (sourceProgress.Length != points.Length)
        {
            throw new ArgumentException("Source fractions must match polyline vertices.", nameof(sourceProgress));
        }

        PaintGraph2D basis = PolylineGradient(points, stops, interpolateSrgb);
        var node = (PolylinePaintNode2D)basis.Root;
        if (node.Points.Count != points.Length)
        {
            throw new ArgumentException("Source fractions require distinct adjacent geometry vertices.", nameof(points));
        }

        float previous = -1;
        foreach (double fraction in sourceProgress)
        {
            float value = (float)fraction;
            if (!double.IsFinite(fraction) || fraction < 0 || fraction > 1 || value <= previous)
            {
                throw new ArgumentOutOfRangeException(nameof(sourceProgress), "Source fractions must be finite and float-distinct in [0,1].");
            }

            previous = value;
        }

        return new PaintGraph2D(node with { SourceProgress = Array.AsReadOnly(sourceProgress.ToArray()) });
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

    /// <summary>Masks paint with a linear signed-distance atlas region at the default 0.5 contour.</summary>
    /// <param name="pattern">The borrowed linear RGBA atlas, integer source region and source-relative transform. Sampling is normalized to raw, linear-filtered channels with transparent extension.</param>
    /// <param name="distanceRange">The positive finite total encoded range in source texels; 0.5 is the contour and values above 0.5 are inside.</param>
    /// <param name="paint">The immutable paint in the same logical coordinates as the field.</param>
    /// <param name="mode">RGB median for MSDF, alpha minification fallback for MTSDF, or alpha-only distance.</param>
    /// <returns>The immutable masked paint graph, borrowing the atlas until GPU completion.</returns>
    public static PaintGraph2D DistanceField(ImagePattern2D pattern, float distanceRange, PaintGraph2D paint, DistanceFieldMode2D mode = DistanceFieldMode2D.Msdf)
        => DistanceField(pattern, distanceRange, paint, mode, 0.5f);

    /// <summary>Masks paint using linear distance channels with an explicitly declared encoded contour.</summary>
    /// <param name="pattern">Borrowed raw linear atlas region and source-relative transform.</param>
    /// <param name="distanceRange">Positive finite total distance range in source texels.</param>
    /// <param name="paint">Child paint, independent of the distance-channel values.</param>
    /// <param name="mode">RGB median, MTSDF or alpha-only distance selection.</param>
    /// <param name="contour">Finite encoded zero-distance value strictly between zero and one.</param>
    /// <returns>An immutable mask borrowing the atlas through GPU completion.</returns>
    public static PaintGraph2D DistanceField(ImagePattern2D pattern, float distanceRange, PaintGraph2D paint, DistanceFieldMode2D mode, float contour)
        => DistanceField(pattern, distanceRange, paint, mode, contour, 0);

    /// <summary>Masks child paint with an explicitly feathered linear distance field.</summary>
    /// <param name="pattern">Borrowed raw linear atlas and source-relative transform.</param>
    /// <param name="distanceRange">Positive finite encoded range in source texels.</param>
    /// <param name="paint">Independent child paint.</param>
    /// <param name="mode">Distance-channel interpretation.</param>
    /// <param name="contour">Encoded zero-distance value in(0,1).</param>
    /// <param name="feather">Finite transition half-width in source texels, from zero to256.</param>
    /// <returns>A distance mask retaining the wider of explicit feather and native antialiasing.</returns>
    public static PaintGraph2D DistanceField(ImagePattern2D pattern, float distanceRange, PaintGraph2D paint, DistanceFieldMode2D mode, float contour, float feather)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        ArgumentNullException.ThrowIfNull(paint);
        ArgumentNullException.ThrowIfNull(pattern.View);
        ModelValidation2D.Positive(distanceRange, nameof(distanceRange));
        if (!float.IsFinite(contour) || contour <= 0 || contour >= 1)
        {
            throw new ArgumentOutOfRangeException(nameof(contour));
        }

        if (!float.IsFinite(feather) || feather < 0 || feather > 256)
        {
            throw new ArgumentOutOfRangeException(nameof(feather));
        }

        ModelValidation2D.EnumValue(mode, nameof(mode));
        if (pattern.View.Info.Format is not TextureFormat.Rgba8Unorm and not TextureFormat.Rgba16Float)
        {
            throw new ArgumentException("Distance fields require linear Rgba8Unorm or Rgba16Float storage, without sRGB decoding.", nameof(pattern));
        }

        var normalized = (ImagePaintNode2D)ImagePattern(pattern with
        {
            Alpha = AlphaRepresentation2D.Premultiplied,
            TileX = ImageTileMode2D.Decal,
            TileY = ImageTileMode2D.Decal,
            Filter = ImageFilter2D.Linear,
        }).Root;
        return Unary(new DistanceFieldPaintNode2D(normalized.Pattern, distanceRange, mode, paint.Root) { Contour = contour, Feather = feather }, paint);
    }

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
