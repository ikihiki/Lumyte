using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Mathematics.Colors;

namespace Lumyte.Graphics.Drawing2D;

internal sealed class DrawingProgram2D
{
    internal const int MaximumInstructions = 256;
    private readonly ShaderResources? _plan;
    private readonly bool _recordLowering;
    private readonly float _precision;
    private readonly List<IGpuRef<IGraphicsTextureView>?> _textures = [];
    private readonly List<IGpuRef<IGraphicsSampler>?> _samplers = [];
    private readonly List<IGraphicsTextureView> _textureInputs = [];
    private readonly List<IGraphicsSampler> _samplerInputs = [];
    private readonly Matrix3x2 _pixelTransform;
    private readonly DrawingTargetInfo2D _target;
    private readonly PathGeometryCache2D? _geometryCache;
    private readonly ClipNormalizationCache2D _clips;
    private readonly Dictionary<PaintNode2D, Dictionary<Matrix3x2, uint>> _paintCache = new(ReferenceEqualityComparer.Instance);

    private int _outerMaskAdmissionCells;
    private bool _indexGeometry;
    private PrecomputedDrawingContent2D? _precomputation;

    internal DrawingProgram2D(ShaderResources? plan, DrawingTargetInfo2D target, ClipNormalizationCache2D? clips = null, bool recordLowering = false, PathGeometryCache2D? geometryCache = null)
    {
        _plan = plan;
        _recordLowering = recordLowering;
        _target = target;
        _geometryCache = geometryCache;
        _precision = target.TessellationPrecision;
        _clips = clips ?? new(target);
        _pixelTransform = Matrix3x2.CreateScale(target.PixelScale) * Matrix3x2.CreateTranslation(-target.PixelOrigin);
    }

    internal List<DrawingInstruction> Instructions { get; } = [];

    internal NormalizedClip2D? Clip { get; private set; }

    internal List<Vector4> Data { get; } = [];

    internal GeometryDraw2D[]? GeometryDraws { get; private set; }

    internal int AdmissionDataCount => checked(Data.Count + _outerMaskAdmissionCells);

    internal HashSet<IGraphicsTextureView> Views { get; } = new(ReferenceEqualityComparer.Instance);

    internal HashSet<IGraphicsSampler> Samplers { get; } = new(ReferenceEqualityComparer.Instance);

    internal HashSet<IGraphicsTexture> Textures { get; } = new(ReferenceEqualityComparer.Instance);

    internal static Vector4 Linear(SRgba<float> color)
    {
        LRgba<float> linear = color.ToLinear<float>().PremultiplyLinear<float>();
        return new(linear.R, linear.G, linear.B, linear.A);
    }

    internal static bool TryRectangle(Path2D path, out Rect2D rectangle)
    {
        IReadOnlyList<PathSegment2D> segments = path.Segments;
        rectangle = default;
        if (segments.Count != 5 || segments[0].Verb != PathVerb2D.Move
            || segments[1].Verb != PathVerb2D.Line || segments[2].Verb != PathVerb2D.Line
            || segments[3].Verb != PathVerb2D.Line || segments[4].Verb != PathVerb2D.Close)
        {
            return false;
        }

        Vector2 a = segments[0].P0;
        Vector2 b = segments[1].P0;
        Vector2 c = segments[2].P0;
        Vector2 d = segments[3].P0;
        if (a.Y != b.Y || b.X != c.X || c.Y != d.Y || d.X != a.X
            || b.X <= a.X || c.Y <= a.Y)
        {
            return false;
        }

        float width = b.X - a.X;
        float height = c.Y - a.Y;

        // Reconstructed extents must preserve the original edge coordinates.
        if (!float.IsFinite(width) || !float.IsFinite(height)
            || a.X + width != b.X || a.Y + height != c.Y)
        {
            return false;
        }

        rectangle = new(a.X, a.Y, width, height);
        return true;
    }

    internal void PrepareGeometryDraws(DrawingCommand2D command, uint root, ScissorRect bounds)
        => GeometryDraws = _target.RetainVectorClips ? null : GeometryDraws2D.Build(this, root, command, bounds, _pixelTransform);

    internal void DisableGeometryOptimization(uint root)
    {
        GeometryDraws = null;
        DrawingInstruction terminal = Instructions[(int)root];
        if (terminal.Kind is 16 or 17)
        {
            terminal = Instructions[(int)terminal.First];
        }

        DrawingInstruction shape = Instructions[(int)terminal.First];
        if ((shape.Mode & GeometryIndex2D.Indexed) != 0)
        {
            Vector4 header = Data[(int)shape.First + 1];
            Instructions[(int)terminal.First] = shape with { First = shape.First + BitConverter.SingleToUInt32Bits(header.Z), Count = BitConverter.SingleToUInt32Bits(header.W), Mode = shape.Mode & ~GeometryIndex2D.Indexed };
        }
    }

    internal bool TryPaintIdentity(uint instruction, out PaintNode2D? node, out Matrix3x2 transform)
    {
        foreach ((PaintNode2D paint, Dictionary<Matrix3x2, uint> transforms) in _paintCache)
        {
            foreach ((Matrix3x2 captured, uint index) in transforms)
            {
                if (index == instruction)
                {
                    node = paint;
                    transform = captured;
                    return true;
                }
            }
        }

        node = null;
        transform = default;
        return false;
    }

    internal (IGraphicsTextureView? View, IGraphicsSampler? Sampler) InputIdentity(DrawingInstruction instruction)
        => (instruction.TextureIndex >= 0 ? _textureInputs[instruction.TextureIndex] : null, instruction.SamplerIndex >= 0 ? _samplerInputs[instruction.SamplerIndex] : null);

    internal void ResolveReferences(IGpuRef<IGraphicsTextureView> fallback, IGpuRef<IGraphicsSampler> nearest)
    {
        if (_plan is null || !_plan.IsReady)
        {
            throw new InvalidOperationException("Materialize the resource set before resolving instructions.");
        }

        for (int i = 0; i < Instructions.Count; i++)
        {
            DrawingInstruction instruction = Instructions[i];
            Instructions[i] = instruction with
            {
                Texture = instruction.TextureIndex >= 0 ? _textures[instruction.TextureIndex] ?? throw new InvalidOperationException("Texture reference is unresolved.") : instruction.Texture ?? fallback,
                Sampler = instruction.SamplerIndex >= 0 ? _samplers[instruction.SamplerIndex] ?? throw new InvalidOperationException("Sampler reference is unresolved.") : instruction.Sampler ?? nearest,
                TextureIndex = -1,
                SamplerIndex = -1,
            };
        }
    }

    internal uint Compile(DrawingCommand2D command)
    {
        _precomputation = command.State.Precomputation;
        _indexGeometry = command is FillPathCommand2D { Paint.Root: SolidPaintNode2D } or StrokePathCommand2D { Paint.Root: SolidPaintNode2D };
        NormalizedClip2D clip = _clips.Get(command.State.Clip, Matrix3x2.Identity, command.State.Clip.Elements);
        Clip = clip.Mask.Length == 0 ? clip : clip with { Mask = [] };
        if (Clip.Kind == NormalizedClipKind2D.Empty)
        {
            return Solid(default);
        }

        // Partitioned strokes carry their exact per-cell triangle lists. Building
        // another full grid first only allocates data that the record packer drops.
        if (_recordLowering && _indexGeometry && command is StrokePathCommand2D)
        {
            ScissorRect bounds = DrawingBounds2D.GetScissor(command, null, _target, null, false, false, Clip.Bounds);
            _indexGeometry = !GeometryDraws2D.CanPartition(bounds);
        }

        Matrix3x2 transform = command.State.Transform * _pixelTransform;
        if (!Invertible(transform))
        {
            return Solid(default);
        }

        uint shape;
        uint paint;
        switch (command)
        {
            case FillRectCommand2D c:
                shape = Rect(c.Rect, transform);
                paint = Paint(c.Paint.Root, transform);
                break;
            case FillRoundedRectCommand2D c:
                shape = Add(Node(2, transform) with { A = Vector(c.Rect), B = new(MathF.Min(c.Radius, MathF.Min(c.Rect.Width, c.Rect.Height) * 0.5f), 0, 0, 0) });
                paint = Paint(c.Paint.Root, transform);
                break;
            case FillCircleCommand2D c:
                shape = Add(Node(3, transform) with { A = new(c.Center, c.Radius, 0) });
                paint = Paint(c.Paint.Root, transform);
                break;
            case DrawLineCommand2D c:
                var path = new PathBuilder2D();
                path.MoveTo(c.Start);
                path.LineTo(c.End);
                shape = Stroke(path.Build(), c.Style, transform);
                paint = Paint(c.Paint.Root, transform);
                break;
            case FillPathCommand2D c:
                shape = Path(c.Path, c.Rule, transform, antialias: c.State.PathAntialias);
                paint = Paint(c.Paint.Root, transform);
                break;
            case StrokePathCommand2D c:
                shape = Stroke(c.Path, c.Style, transform);
                paint = Paint(c.Paint.Root, transform);
                break;
            case DrawImageCommand2D c:
                if (c.Image.Sampler.Desc.MaxAnisotropy != 1)
                {
                    throw new NotSupportedException("The default image renderer does not support anisotropic sampling.");
                }

                if (c.Source.Width == 0 || c.Source.Height == 0 || c.Destination.Width == 0 || c.Destination.Height == 0)
                {
                    return Solid(default);
                }

                shape = Rect(c.Destination, transform);
                Matrix3x2 imageTransform = Matrix3x2.CreateScale(c.Destination.Width / c.Source.Width, c.Destination.Height / c.Source.Height) * Matrix3x2.CreateTranslation(c.Destination.X, c.Destination.Y) * transform;
                (uint imageWidth, uint imageHeight) = c.Image.View.Texture.GetMipSize(c.Image.View.Info.BaseMipLevel);
                Matrix3x2 viewTransform = Matrix3x2.CreateTranslation(-c.Source.X, -c.Source.Y) * imageTransform;
                paint = Image(c.Image.View, new(0, 0, imageWidth, imageHeight), c.Image.Alpha, TileMode(c.Image.Sampler.Desc.AddressU), TileMode(c.Image.Sampler.Desc.AddressV), ImageFilter(c.Image.Sampler.Desc, imageTransform), viewTransform);
                break;
            case DrawCoverageMaskCommand2D c:
                shape = SampleMask(c.Mask.View, c.Mask.Sampler, c.Source, c.Destination, 13, 0, 0, transform);
                paint = Paint(c.Paint.Root, transform);
                break;
            case DrawDistanceFieldCommand2D c:
                shape = SampleMask(c.Field.View, c.Field.Sampler, c.Source, c.Destination, 14, (uint)c.Field.Encoding, c.Field.DistanceRange, transform);
                paint = Paint(c.Paint.Root, transform);
                break;
            case DrawMeshCommand2D c:
                uint first = (uint)Data.Count;
                foreach (uint index in c.Mesh.Indices)
                {
                    MeshVertex2D vertex = c.Mesh.Vertices[(int)index];
                    Data.Add(new(vertex.Position, vertex.Coverage, 0));
                }

                shape = Add(Node(5, transform) with { First = first, Count = (uint)c.Mesh.Indices.Count / 3, Mode = 1 });
                paint = Paint(c.Paint.Root, transform);
                break;
            case DrawPaintGraphCommand2D c:
                shape = Solid(Vector4.One);
                paint = Paint(c.Graph.Root, transform);
                break;
            default:
                throw new ArgumentException("Unknown drawing command.", nameof(command));
        }

        uint result = Multiply(shape, paint);

        return ApplyNormalizedClip(result, clip, scissorInstalled: true);
    }

    internal uint CompileClip(DrawingState2D state)
    {
        NormalizedClip2D clip = _clips.Get(state.Clip, Matrix3x2.Identity, state.Clip.Elements);
        Clip = clip.Mask.Length == 0 ? clip : clip with { Mask = [] };
        return ApplyNormalizedClip(Solid(Vector4.One), clip, scissorInstalled: true);
    }

    internal void ValidateFiniteData()
    {
        foreach (DrawingInstruction instruction in Instructions)
        {
            Check(instruction.T0);
            Check(instruction.T1);
            Check(instruction.A);
            Check(instruction.B);
            Check(instruction.C);
            Check(instruction.D);
        }

        foreach (Vector4 vector in Data)
        {
            Check(vector);
        }

        static void Check(Vector4 vector)
        {
            if (!float.IsFinite(vector.X) || !float.IsFinite(vector.Y) || !float.IsFinite(vector.Z) || !float.IsFinite(vector.W))
            {
                throw new NotSupportedException("Drawing geometry exceeds the finite shader coordinate range.");
            }
        }
    }

    private static Vector4 Vector(Rect2D rect) => new(rect.X, rect.Y, rect.Width, rect.Height);

    // The shader reads the channel from the low two bits and a bound sampler from bit 2.
    private static int PackMaskSampling(DistanceFieldPaintNode2D mask)
    {
        int mode = mask.CoverageChannel switch
        {
            CoverageChannel2D.Red => 2,
            CoverageChannel2D.Green => 3,
            _ => mask.Boundary == DistanceFieldBoundary2D.TrueDistance ? 1 : 0,
        };
        return mask.Sampler is null ? mode : mode | 4;
    }

    private static DrawingInstruction Node(uint kind, Matrix3x2 transform)
    {
        if (!Invertible(transform) || !Matrix3x2.Invert(transform, out Matrix3x2 inverse))
        {
            return new(default, default, default, default, default, default, 0, 0, 0, 0, null!, null!);
        }

        return new(new(inverse.M11, inverse.M21, inverse.M31, 0), new(inverse.M12, inverse.M22, inverse.M32, 0), default, default, default, default, kind, 0, 0, 0, null!, null!);
    }

    private static ImageTileMode2D TileMode(AddressMode mode) => mode switch
    {
        AddressMode.ClampToEdge => ImageTileMode2D.Clamp,
        AddressMode.Repeat => ImageTileMode2D.Repeat,
        AddressMode.MirrorRepeat => ImageTileMode2D.Mirror,
        _ => throw new ArgumentOutOfRangeException(nameof(mode)),
    };

    private static ImageFilter2D ImageFilter(SamplerDesc sampler, Matrix3x2 texelToPixel)
    {
        Matrix3x2.Invert(texelToPixel, out Matrix3x2 inverse);
        float footprint = MathF.Max(new Vector2(inverse.M11, inverse.M12).Length(), new Vector2(inverse.M21, inverse.M22).Length());
        FilterMode filter = footprint > 1 ? sampler.MinFilter : sampler.MagFilter;
        return filter == FilterMode.Nearest ? ImageFilter2D.Nearest : ImageFilter2D.Linear;
    }

    private static bool Invertible(Matrix3x2 transform) => Matrix3x2.Invert(transform, out Matrix3x2 inverse) && float.IsFinite(inverse.M11) && float.IsFinite(inverse.M12) && float.IsFinite(inverse.M21) && float.IsFinite(inverse.M22) && float.IsFinite(inverse.M31) && float.IsFinite(inverse.M32);

    private uint ApplyNormalizedClip(uint result, NormalizedClip2D clip, bool scissorInstalled)
    {
        if (clip.Kind == NormalizedClipKind2D.Empty)
        {
            return Solid(default);
        }

        if (clip.Kind == NormalizedClipKind2D.None || (scissorInstalled && clip.Kind == NormalizedClipKind2D.Scissor))
        {
            return result;
        }

        if (clip.Kind == NormalizedClipKind2D.Vector && _recordLowering && scissorInstalled)
        {
            _outerMaskAdmissionCells = clip.Mask.Length;
            return result;
        }

        if (clip.Kind == NormalizedClipKind2D.SampleMask)
        {
            uint first = (uint)Data.Count;
            if (Data.Count + clip.Mask.Length > 262144)
            {
                throw new NotSupportedException("Normalized clip and geometry exceed the 262144 vector payload budget.");
            }

            if (_recordLowering && scissorInstalled)
            {
                // The compact page stores this outer mask once in its independent
                // clip stream. Keep its old per-draw admission charge, not another
                // transient copy that the compact lowering will never consume.
                _outerMaskAdmissionCells = clip.Mask.Length;
            }
            else
            {
                Data.AddRange(clip.Mask);
            }

            return Add(Node(17, Matrix3x2.Identity) with { First = result, Count = first, A = new(clip.Bounds.X, clip.Bounds.Y, clip.Bounds.Width, clip.Bounds.Height) });
        }

        Vector4 samples = clip.Kind == NormalizedClipKind2D.Scissor
            ? new(clip.Bounds.X * 4, clip.Bounds.Y * 4, (clip.Bounds.X + clip.Bounds.Width) * 4, (clip.Bounds.Y + clip.Bounds.Height) * 4)
            : clip.Samples;
        return Add(Node(16, Matrix3x2.Identity) with { First = result, A = samples });
    }

    private uint Paint(PaintNode2D paint, Matrix3x2 transform, int depth = 0)
    {
        if (depth > 64)
        {
            throw new NotSupportedException("Paint graph exceeds the 64 level evaluation budget.");
        }

        if (!Invertible(transform))
        {
            return Solid(default);
        }

        if (_paintCache.TryGetValue(paint, out Dictionary<Matrix3x2, uint>? transforms) && transforms.TryGetValue(transform, out uint cached))
        {
            return cached;
        }

        uint result = CompilePaint(paint, transform, depth);
        if (transforms is null)
        {
            transforms = [];
            _paintCache.Add(paint, transforms);
        }

        transforms.Add(transform, result);
        return result;
    }

    private uint CompilePaint(PaintNode2D paint, Matrix3x2 transform, int depth)
    {
        switch (paint)
        {
            case SolidPaintNode2D node:
                return Solid(Linear(node.Color));
            case LinearPaintNode2D node:
                return Gradient(Node(6, transform) with { A = new(node.P0, node.P1.X, node.P1.Y), B = new(node.P2, 0, 0), Mode = (uint)node.Extend, C = new(node.InterpolateSrgb ? 1 : 0, 0, 0, 0) }, node.Stops, node.InterpolateSrgb);
            case PolylinePaintNode2D node:
                uint polylineFirst = (uint)Data.Count;
                double cumulative = 0;
                for (int index = 1; index < node.Points.Count; index++)
                {
                    Vector2 a = node.Points[index - 1], b = node.Points[index];
                    double dx = (double)b.X - a.X, dy = (double)b.Y - a.Y;
                    double length = Math.Sqrt((dx * dx) + (dy * dy));
                    Data.Add(new(a, b.X, b.Y));
                    float start = node.SourceProgress is null ? 0 : (float)node.SourceProgress[index - 1];
                    float delta = node.SourceProgress is null ? 0 : (float)node.SourceProgress[index] - start;
                    Data.Add(new((float)cumulative, (float)length, start, delta));
                    cumulative += length;
                }

                return Gradient(Node(19, transform) with { D = new(polylineFirst, node.Points.Count - 1, (float)cumulative, node.SourceProgress is null ? 0 : 1), C = new(node.InterpolateSrgb ? 1 : 0, 0, 0, 0) }, node.Stops, node.InterpolateSrgb);
            case RadialPaintNode2D node:
                return Gradient(Node(7, transform) with { A = new(node.C0, node.R0, 0), B = new(node.C1, node.R1, 0), Mode = (uint)node.Extend, C = new(node.InterpolateSrgb ? 1 : 0, 0, 0, 0) }, node.Stops, node.InterpolateSrgb);
            case SweepPaintNode2D node:
                return Gradient(Node(8, transform) with { A = new(node.Center, node.StartAngle, node.EndAngle), Mode = (uint)node.Extend }, node.Stops);
            case PolylineImagePaintNode2D node:
                ImagePattern2D lineImage = node.Pattern;
                if (!Invertible(transform))
                {
                    return Solid(default);
                }

                DrawingInstruction imageMapping = ImageInstruction(lineImage.View, lineImage.Source, lineImage.Alpha, lineImage.TileX, lineImage.TileY, lineImage.Filter, lineImage.PatternToLocal);
                uint matrixFirst = (uint)Data.Count;
                Data.Add(imageMapping.T0); Data.Add(imageMapping.T1);
                uint lineFirst = (uint)Data.Count;
                double lineDistance = 0;
                for (int i = 1; i < node.Points.Count; i++)
                {
                    Vector2 a = node.Points[i - 1], b = node.Points[i];
                    double distance = Vector2.Distance(a, b);
                    Data.Add(new(a, b.X, b.Y));
                    Data.Add(new((float)lineDistance, (float)distance, 0, 0));
                    lineDistance += distance;
                }

                DrawingInstruction localMapping = Node(20, transform);
                return Add(imageMapping with { Kind = 20, T0 = localMapping.T0, T1 = localMapping.T1, First = matrixFirst, D = new(lineFirst, node.Points.Count - 1, (float)lineDistance, 0) });
            case ImagePaintNode2D node:
                ImagePattern2D p = node.Pattern;
                return Image(p.View, p.Source, p.Alpha, p.TileX, p.TileY, p.Filter, p.PatternToLocal * transform);
            case DistanceFieldPaintNode2D node:
                ImagePattern2D field = node.Pattern;
                uint child = Paint(node.Child, transform, depth + 1);
                if (!Invertible(field.PatternToLocal * transform))
                {
                    return Solid(default);
                }

                return Add(ImageInstruction(field.View, field.Source, field.Alpha, field.TileX, field.TileY, field.Filter, field.PatternToLocal * transform) with
                {
                    Kind = 15,
                    First = child,
                    C = new((float)field.Filter, (float)field.Alpha, node.Feather, 0),
                    D = new(node.DistanceRange, (float)node.Mode, node.Contour - node.NormalizedOutset, PackMaskSampling(node)),
                    SamplerIndex = node.Sampler is { } sampler ? Request(sampler) : -1,
                });
            case OpacityPaintNode2D node:
                return node.Opacity == 1
                    ? Paint(node.Child, transform, depth + 1)
                    : Add(Node(10, Matrix3x2.Identity) with { First = Paint(node.Child, transform, depth + 1), A = new(node.Opacity) });
            case ClipPaintNode2D node:
                List<ClipElement2D> elements = [];
                PaintNode2D childPaint = node;
                Matrix3x2 captured = transform;
                int clipDepth = depth;
                while (childPaint is ClipPaintNode2D or TransformPaintNode2D)
                {
                    if (++clipDepth > 64)
                    {
                        throw new NotSupportedException("Paint graph exceeds the 64 level evaluation budget.");
                    }

                    if (childPaint is ClipPaintNode2D nested)
                    {
                        elements.Add(new(nested.Path, captured, nested.Rule));
                        childPaint = nested.Child;
                    }
                    else if (childPaint is TransformPaintNode2D transformed)
                    {
                        captured = transformed.Transform * captured;
                        if (!Invertible(captured))
                        {
                            return Solid(default);
                        }

                        childPaint = transformed.Child;
                    }
                }

                NormalizedClip2D normalized = _clips.Get(node, transform, elements, pixelSpace: true);
                return normalized.Kind == NormalizedClipKind2D.Empty ? Solid(default)
                    : ApplyNormalizedClip(Paint(childPaint, captured, clipDepth), normalized, scissorInstalled: false);
            case TransformPaintNode2D node:
                return Paint(node.Child, node.Transform * transform, depth + 1);
            case LayersPaintNode2D node:
                uint result = Solid(default);
                foreach (PaintNode2D layer in node.Children)
                {
                    result = Composite(Paint(layer, transform, depth + 1), result, CompositeMode2D.SrcOver);
                }

                return result;
            case CompositePaintNode2D node:
                return Composite(Paint(node.Source, transform, depth + 1), Paint(node.Backdrop, transform, depth + 1), node.Mode);
            default:
                throw new ArgumentException("Unknown paint node.", nameof(paint));
        }
    }

    private uint Path(Path2D path, FillRule2D rule, Matrix3x2 transform, bool rectangularClip = false, bool antialias = true)
    {
        // Nested UI rectangle clips need neither flattened edges nor geometry uploads.
        if (rectangularClip && TryRectangle(path, out Rect2D rectangle))
        {
            // Rect would overwrite the transparent kind-0 fallback with rectangle coordinates.
            return Invertible(transform) ? Rect(rectangle, transform) : Solid(default);
        }

        uint first = (uint)Data.Count;
        PrecomputedPath2D? prepared = _precision == 1 ? _precomputation?.Find(path, transform) : null;
        if (prepared is null)
        {
            PathFlattening2D.AppendFillEdges(path, transform, _precision, Matrix3x2.Identity, Data);
        }
        else
        {
            Data.AddRange(prepared.Edges);
        }

        uint count = (uint)Data.Count - first;
        uint mode = (uint)rule | (antialias ? 0u : 2u);
        if (_recordLowering && _indexGeometry && GeometryIndex2D.TryBuild(Data, (int)first, (int)count, mesh: false, out int cells))
        {
            count = (uint)cells;
            mode |= GeometryIndex2D.Indexed;
        }

        return Add(Node(4, transform) with { First = first, Count = count, Mode = mode });
    }

    private uint Stroke(Path2D path, StrokeStyle2D style, Matrix3x2 transform)
    {
        if (style.EdgeSoftness == 0)
        {
            uint first = (uint)Data.Count;
            bool analytic = _recordLowering
                && (path.OptimizationHints & PathOptimizationHints2D.PreferLowPreparationCost) != 0;
            Data.AddRange((_precision == 1 ? _geometryCache?.Stroke(path, style, transform, analytic, _precomputation) : null) ?? StrokeGeometry2D.Build(path, style, transform, analytic, _precision == 1 ? _precomputation : null, _precision));
            uint count = ((uint)Data.Count - first) / 3;
            uint mode = analytic ? StrokeGeometry2D.Analytic : 0;
            if (!analytic && _recordLowering && _indexGeometry && GeometryIndex2D.TryBuild(Data, (int)first, (int)count, mesh: true, out int cells))
            {
                count = (uint)cells;
                mode = GeometryIndex2D.Indexed;
            }

            return Add(Node(5, transform) with { First = first, Count = count, Mode = mode });
        }

        List<PathFlattening2D.Contour> contours = PathFlattening2D.Flatten(path, transform);
        if (style.EdgeSoftness == 0)
        {
            return Mask(style);
        }

        // One bounded weighted-union descriptor feeds both legacy and fixed-record renderers.
        // Apply paint once after coverage, so triangle seams and self-overlap do not darken alpha.
        uint headers = (uint)Data.Count;
        for (int index = 0; index < 16; index++)
        {
            Data.Add(Vector4.Zero);
        }

        for (int index = 0; index < 16; index++)
        {
            float low = index / 16f;
            float high = (index + 1) / 16f;
            float weight = (high * high * (3 - (2 * high))) - (low * low * (3 - (2 * low)));
            float width = style.Width + (2 * style.EdgeSoftness * (low + high - 1));
            if (width > 0)
            {
                uint first = (uint)Data.Count;
                List<Vector4> triangles = PathFlattening2D.Stroke(contours, style with { Width = width, EdgeSoftness = 0 }, transform);
                if ((long)AdmissionDataCount + triangles.Count > 262144)
                {
                    throw new NotSupportedException("Soft stroke geometry exceeds the numerical payload budget.");
                }

                Data.AddRange(triangles);
                Data[(int)headers + index] = new(first, ((uint)Data.Count - first) / 3, weight, 0);
            }
        }

        return Add(Node(18, transform) with { First = headers, Count = 16 });

        uint Mask(StrokeStyle2D selected)
        {
            uint first = (uint)Data.Count;
            Data.AddRange(PathFlattening2D.Stroke(contours, selected, transform));
            return Add(Node(5, transform) with { First = first, Count = ((uint)Data.Count - first) / 3 });
        }
    }

    private uint Rect(Rect2D rect, Matrix3x2 transform) => Add(Node(1, transform) with { A = Vector(rect) });

    private uint Solid(Vector4 color) => Add(Node(0, Matrix3x2.Identity) with { A = color });

    private uint Multiply(uint a, uint b) => Add(Node(11, Matrix3x2.Identity) with { First = a, Count = b });

    private uint Composite(uint source, uint backdrop, CompositeMode2D mode) => Add(Node(12, Matrix3x2.Identity) with { First = source, Count = backdrop, Mode = (uint)mode });

    private uint Gradient(DrawingInstruction instruction, IReadOnlyList<ColorStop2D> stops, bool interpolateSrgb = false)
    {
        uint first = (uint)Data.Count;
        foreach (ColorStop2D stop in stops)
        {
            Data.Add(new(stop.Offset, 0, 0, 0));
            Data.Add(interpolateSrgb
                ? new(stop.Color.R, stop.Color.G, stop.Color.B, stop.Color.A)
                : Linear(stop.Color));
        }

        return Add(instruction with { First = first, Count = (uint)stops.Count });
    }

    private uint Image(IGraphicsTextureView view, Rect2D source, AlphaRepresentation2D alpha, ImageTileMode2D tileX, ImageTileMode2D tileY, ImageFilter2D filter, Matrix3x2 transform)
        => Invertible(transform) ? Add(ImageInstruction(view, source, alpha, tileX, tileY, filter, transform)) : Solid(default);

    private DrawingInstruction ImageInstruction(IGraphicsTextureView view, Rect2D source, AlphaRepresentation2D alpha, ImageTileMode2D tileX, ImageTileMode2D tileY, ImageFilter2D filter, Matrix3x2 transform)
    {
        (uint width, uint height) = view.Texture.GetMipSize(view.Info.BaseMipLevel);
        return Node(9, transform) with
        {
            A = Vector(source),
            B = new(width, height, (float)tileX, (float)tileY),
            C = new((float)filter, (float)alpha, 0, 0),
            Texture = null!,
            Sampler = null!,
            TextureIndex = Request(view),
        };
    }

    private uint SampleMask(IGraphicsTextureView view, IGraphicsSampler sampler, Rect2D source, Rect2D destination, uint kind, uint mode, float range, Matrix3x2 transform)
    {
        if (sampler.Desc.MaxAnisotropy != 1)
        {
            throw new NotSupportedException("The default mask renderer does not support anisotropic sampling.");
        }

        if (source.Width == 0 || source.Height == 0 || destination.Width == 0 || destination.Height == 0)
        {
            return Solid(default);
        }

        (uint width, uint height) = view.Texture.GetMipSize(view.Info.BaseMipLevel);
        return Add(Node(kind, transform) with
        {
            A = Vector(destination),
            B = Vector(source),
            C = new(width, height, range, 0),
            Mode = mode,
            Texture = null!,
            Sampler = null!,
            TextureIndex = Request(view),
            SamplerIndex = Request(sampler),
        });
    }

    private int Request(IGraphicsTextureView view)
    {
        Textures.Add(view.Texture);
        Views.Add(view);
        int index = _textures.Count;
        _textures.Add(null);
        _textureInputs.Add(view);
        List<IGpuRef<IGraphicsTextureView>?> references = _textures;
        _plan?.RegisterTexture(view, reference => references[index] = reference);
        return index;
    }

    private int Request(IGraphicsSampler sampler)
    {
        Samplers.Add(sampler);
        int index = _samplers.Count;
        _samplers.Add(null);
        _samplerInputs.Add(sampler);
        List<IGpuRef<IGraphicsSampler>?> references = _samplers;
        _plan?.RegisterSampler(sampler, reference => references[index] = reference);
        return index;
    }

    private uint Add(DrawingInstruction instruction)
    {
        if (Instructions.Count >= MaximumInstructions || AdmissionDataCount > 262144)
        {
            throw new NotSupportedException("Drawing exceeds the 256 instruction or 262144 geometry element budget.");
        }

        uint index = (uint)Instructions.Count;
        Instructions.Add(instruction);
        return index;
    }
}
