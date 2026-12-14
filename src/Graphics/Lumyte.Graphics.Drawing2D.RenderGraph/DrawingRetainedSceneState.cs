using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;
using Lumyte.Mathematics.Colors;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

/// <summary>Scene-node revision ownership; node identities select placements, never descriptor/graph hashes.</summary>
internal sealed class DrawingRetainedSceneState(GraphicsRendererStorage owner, Func<GraphicsPipelineTemplateBuilder, GraphicsValue<DrawInput>, IReadOnlyList<DrawingCommand2D>, GraphicsValue<DrawOutput>>? compose = null) : IDrawingSceneComponentState2D
{
    private readonly Dictionary<DrawingNodeId2D, Node> _nodes = [];
    private readonly IDisposable _budget = owner.ReserveRecording();
    private readonly Dictionary<DrawingNodeId2D, Node> _retiredNodes = [];
    private readonly HashSet<DrawingNodeId2D> _visible = [];
    private IGraphicsCommandBuffer? _recorded;
    private bool _successful;
    private bool _admitted;
    private DrawingScene2D? _scene;

    internal long CompilationCount { get; private set; }

    public void Dispose()
    {
        if (_scene is not null)
        {
            _scene.NodeInvalidated -= Invalidate;
            _scene = null;
        }

        while (_nodes.Count != 0)
        {
            KeyValuePair<DrawingNodeId2D, Node> last = _nodes.Last();
            last.Value.Dispose();
            _nodes.Remove(last.Key);
            _nodes.TrimExcess();
        }

        ReleaseRetiredNodes();
        _budget.Dispose();
    }

    public void Recorded(IGraphicsCommandBuffer commands)
    {
        if (_admitted)
        {
            _recorded = commands;
            _successful = true;
            _admitted = false;
        }
    }

    public bool Complete(IGraphicsCommandBuffer commands)
    {
        if (_successful && ReferenceEquals(_recorded, commands))
        {
            foreach (Node node in _nodes.Values)
            {
                node.Commit();
            }

            _successful = false;
            _recorded = null;
            return true;
        }

        return false;
    }

    public void Append(GraphicsPipelineBuilder builder, DrawingComponentScene2D source, DrawingTarget2D target, DrawingPipelineResources2D resources, DeviceCaps caps, CancellationToken token, Predicate<DrawingSceneEntry2D>? select = null)
    {
        if (!ReferenceEquals(_scene, source.Scene))
        {
            if (_scene is not null)
            {
                _scene.NodeInvalidated -= Invalidate;
            }

            foreach (Node previousNode in _nodes.Values)
            {
                previousNode.Dispose();
            }

            _nodes.Clear();
            ReleaseRetiredNodes();
            _scene = source.Scene;
            _scene.NodeInvalidated += Invalidate;
        }

        _successful = false;
        _admitted = true;
        _recorded = null;
        IReadOnlyList<DrawingSceneEntry2D> entries = source.Entries;
        _visible.Clear();
        var present = new HashSet<DrawingNodeId2D>();
        foreach (DrawingSceneEntry2D entry in entries)
        {
            present.Add(entry.Node);
            if (entry.Visible)
            {
                _visible.Add(entry.Node);
            }
        }

        foreach (DrawingNodeId2D removed in _nodes.Keys.Where(node => !present.Contains(node)).ToArray())
        {
            _nodes[removed].Dispose();
            _nodes.Remove(removed);
            _nodes.TrimExcess();
        }

        GraphicsPipelineTexture texture = target.Image.Linked ?? builder.GetOrImportTexture(target.Image.Texture, target.Image.InitialState, target.Image.InitialScope);
        if (target.LoadOp == AttachmentLoadOp.Clear)
        {
            LRgba<double> color = target.ClearColor.ToLinear<double>().PremultiplyLinear<double>();
            builder.AddPass("drawing2d.retained-clear", context =>
            {
                using GraphicsPipelineRenderEncoder encoder = context.BeginRenderPass(new() { ColorAttachments = [new() { Texture = texture, LoadOp = AttachmentLoadOp.Clear, StoreOp = AttachmentStoreOp.Store, ClearValue = new(color.R, color.G, color.B, color.A) }] });
                encoder.End();
            }).UseTexture(texture, TextureState.ColorAttachment, new(PipelineStage.ColorOutput, ResourceAccess.ColorWrite), discard: true);
        }

        foreach (DrawingSceneEntry2D entry in entries)
        {
            if (!entry.Visible || (select is not null && !select(entry)))
            {
                continue;
            }

            token.ThrowIfCancellationRequested();
            if (!_nodes.TryGetValue(entry.Node, out Node? node))
            {
                if (_retiredNodes.TryGetValue(entry.Node, out Node? retired))
                {
                    node = retired;
                    node.ResetDefinition();
                    _retiredNodes.Remove(entry.Node);
                }
                else
                {
                    node = new(owner.CreateIndependent(EvictOffscreen));
                }

                _nodes.Add(entry.Node, node);
            }

            long compilations = node.CompilationCount;
            node.Append(builder, entry, target with { LoadOp = AttachmentLoadOp.Load }, resources, caps, token, compose);
            CompilationCount += node.CompilationCount - compilations;
        }

        ReleaseRetiredNodes();
    }

    private bool EvictOffscreen()
    {
        foreach (KeyValuePair<DrawingNodeId2D, Node> retired in _retiredNodes)
        {
            if (!_visible.Contains(retired.Key))
            {
                retired.Value.Dispose();
                _retiredNodes.Remove(retired.Key);
                return true;
            }
        }

        foreach (KeyValuePair<DrawingNodeId2D, Node> candidate in _nodes)
        {
            if (!_visible.Contains(candidate.Key))
            {
                candidate.Value.Dispose();
                _nodes.Remove(candidate.Key);
                return true;
            }
        }

        return false;
    }

    private void ReleaseRetiredNodes()
    {
        while (_retiredNodes.Count != 0)
        {
            KeyValuePair<DrawingNodeId2D, Node> retired = _retiredNodes.Last();
            retired.Value.Dispose();
            _retiredNodes.Remove(retired.Key);
        }
    }

    private void Invalidate(DrawingNodeId2D id)
    {
        if (_nodes.Remove(id, out Node? node))
        {
            _retiredNodes.Add(id, node);
        }
    }

    private sealed class Node(GraphicsRendererStorage data) : IDisposable
    {
        private DrawingRecordCompilation2D? _definition;
        private IGraphicsTextureView[] _views = [];
        private IDisposable? _snapshotBudget;
        private IDisposable? _resources;
        private ulong _content;
        private ulong _property;
        private ulong _committedContent;
        private ulong _committedProperty;
        private bool _committed;
        private bool _prepared;
        private bool _usingPlacement;
        private bool _analyticPlacement;
        private Rect2D? _geometryBounds;
        private Rect2D? _inferredBounds;
        private float _canonicalScale;
        private float _preparedPrecision;
        private bool _precisionSensitive;
        private Rect2D _canonicalBounds;
        private Matrix3x2? _geometryTransform;
        private DrawingSceneClip2D[] _fixedClips = [];
        private Path2D? _geometryClip;
        private FillRule2D _geometryClipRule;

        internal long CompilationCount { get; private set; }

        public void Dispose()
        {
            data.Release();
            ResetDefinition();
        }

        internal void ResetDefinition()
        {
            _committed = false;
            _prepared = false;
            _resources?.Dispose();
            _resources = null;
            _snapshotBudget?.Dispose();
            _snapshotBudget = null;
            _views = [];
            _definition = null;
        }

        internal void Commit()
        {
            if (!_prepared)
            {
                return;
            }

            _committedContent = _content;
            _committedProperty = _property;
            _committed = true;
        }

        internal void Append(GraphicsPipelineBuilder builder, DrawingSceneEntry2D entry, DrawingTarget2D target, DrawingPipelineResources2D resources, DeviceCaps caps, CancellationToken token, Func<GraphicsPipelineTemplateBuilder, GraphicsValue<DrawInput>, IReadOnlyList<DrawingCommand2D>, GraphicsValue<DrawOutput>>? compose)
        {
            IReadOnlyList<DrawingSceneClip2D> fixedClips = entry.FixedGeometryClips ?? Array.Empty<DrawingSceneClip2D>();
            TextureDesc geometryDescription = caps.ShaderTarget == ShaderTarget.Dxil ? target.Description with { Usage = TextureUsage.RenderAttachment } : target.Description;
            TextureDesc? preparedDescription = _definition?.Target.Description;
            if (caps.ShaderTarget == ShaderTarget.Dxil && preparedDescription is { } prepared)
            {
                preparedDescription = prepared with { Usage = TextureUsage.RenderAttachment };
            }

            bool geometryChanged = _definition is null || preparedDescription != geometryDescription || _definition.Target.PixelScale != target.PixelScale || _definition.Target.PixelOrigin != target.PixelOrigin;
            bool contentChanged = geometryChanged || _content != entry.ContentRevision || _geometryBounds != entry.LocalGeometryBounds || _geometryTransform != entry.LocalGeometryTransform || !ReferenceEquals(_geometryClip, entry.GeometryClip) || _geometryClipRule != entry.GeometryClipRule || !_fixedClips.SequenceEqual(fixedClips);
            if (contentChanged)
            {
                _inferredBounds = entry.LocalGeometryBounds ?? DrawingBounds2D.ContentBounds(entry.Content);
                _analyticPlacement = _inferredBounds is { Width: > 0, Height: > 0 }
                    && (entry.LocalGeometryTransform?.GetDeterminant() ?? 1) != 0 && entry.ViewportBounds is not null
                    && entry.Content.Commands.All(command => command.State.Clip.Elements.All(element => !element.IsOwnership))
                    && entry.Content.Commands.All(command => command is FillRectCommand2D or FillRoundedRectCommand2D or FillCircleCommand2D or DrawLineCommand2D or FillPathCommand2D or StrokePathCommand2D or DrawImageCommand2D or DrawCoverageMaskCommand2D or DrawDistanceFieldCommand2D or DrawMeshCommand2D or DrawPaintGraphCommand2D);
            }

            if (contentChanged)
            {
                _precisionSensitive = entry.Content.Commands.Any(command => command is FillPathCommand2D or StrokePathCommand2D or DrawLineCommand2D
                    || command.State.Clip.Elements.Any(element => HasCurves(element.Path))) || (entry.GeometryClip is { } path && HasCurves(path));
            }

            float precisionBand = 1;
            if (_analyticPlacement && _precisionSensitive && entry.ViewportBounds is not null)
            {
                Matrix3x2 cameraPixels = (entry.CameraTransform ?? entry.Transform) * Matrix3x2.CreateScale(target.PixelScale);
                float requestedPrecision = PathFlattening2D.MaximumScale(cameraPixels);
                precisionBand = (float)Math.Pow(2, Math.Ceiling(Math.Log2(requestedPrecision)));
                if (!float.IsFinite(precisionBand) || precisionBand <= 0)
                {
                    throw new NotSupportedException("Scoped precision exceeds the representable tessellation range.");
                }
            }

            bool usePlacement = _analyticPlacement && entry.ViewportBounds is not null;
            bool changed = contentChanged || (usePlacement && _precisionSensitive && precisionBand > _preparedPrecision) || (!usePlacement && _property != entry.PropertyRevision);
            if (_definition is not null && usePlacement != _usingPlacement)
            {
                changed = true;
            }

            _usingPlacement = usePlacement;
            if (changed)
            {
                _committed = false;
                Matrix3x2 transform = entry.Transform;
                IReadOnlyList<DrawingSceneClip2D> clips = entry.Clips;
                DrawingTargetInfo2D compilationTarget = target;
                if (usePlacement)
                {
                    Rect2D bounds = _inferredBounds!.Value;
                    Matrix3x2 local = entry.LocalGeometryTransform ?? Matrix3x2.Identity;
                    Vector2[] corners = [new(bounds.X, bounds.Y), new(bounds.X + bounds.Width, bounds.Y), new(bounds.X, bounds.Y + bounds.Height), new(bounds.X + bounds.Width, bounds.Y + bounds.Height)];
                    Vector2 minimum = new(float.PositiveInfinity), maximum = new(float.NegativeInfinity);
                    foreach (Vector2 point in corners)
                    {
                        var mapped = Vector2.Transform(point, local);
                        minimum = Vector2.Min(minimum, mapped);
                        maximum = Vector2.Max(maximum, mapped);
                    }

                    bounds = new(minimum.X, minimum.Y, maximum.X - minimum.X, maximum.Y - minimum.Y);
                    _canonicalBounds = bounds;
                    _canonicalScale = MathF.Min(target.Description.Width / bounds.Width, target.Description.Height / bounds.Height);
                    transform = local * Matrix3x2.CreateTranslation(-bounds.X, -bounds.Y) * Matrix3x2.CreateScale(_canonicalScale);
                    var canonicalClips = new List<DrawingSceneClip2D>();
                    Matrix3x2 fixedPixels = Matrix3x2.CreateScale(target.PixelScale) * Matrix3x2.CreateTranslation(-target.PixelOrigin);
                    foreach (DrawingSceneClip2D fixedClip in fixedClips)
                    {
                        canonicalClips.Add(fixedClip with { Transform = fixedClip.Transform * fixedPixels, DeviceSpace = true });
                    }

                    if (entry.GeometryClip is { } clip)
                    {
                        canonicalClips.Add(new(clip, entry.GeometryClipRule, transform));
                    }

                    clips = canonicalClips;
                    _preparedPrecision = Math.Max(_canonicalScale, precisionBand);
                    float precision = _precisionSensitive ? Math.Max(1, _preparedPrecision / _canonicalScale) : 1;
                    compilationTarget = target with { PixelScale = 1, PixelOrigin = Vector2.Zero, RetainVectorClips = true, TessellationPrecision = precision };
                }

                DrawList2D transformed = Renderer2D.TransformPages([entry.Content], transform, clips);
                var views = new List<IGraphicsTextureView>();
                DrawingRecordCompilation2D definition = DrawingRecordCompiler2D.Compile(transformed, compilationTarget, caps, token, (_, view) => views.Add(view));
                if (usePlacement && definition.Pages.Any(page => page.Clips.Any(clip => clip.Kind == 4)))
                {
                    // Raster sample masks are screen-resolution dependent; keep their established path.
                    usePlacement = false;
                    _usingPlacement = false;
                    _analyticPlacement = false;
                    views.Clear();
                    transformed = Renderer2D.TransformPages([entry.Content], entry.Transform, entry.Clips);
                    definition = DrawingRecordCompiler2D.Compile(transformed, target, caps, token, (_, view) => views.Add(view));
                }

                if (usePlacement)
                {
                    definition = new(target, definition.Pages, definition.Textures.ToArray(), definition.Samplers.ToArray());
                }

                _resources?.Dispose();
                _resources = null;
                _snapshotBudget?.Dispose();
                _snapshotBudget = null;
                _definition = null;
                _views = [];
                long bytes = checked(256 + (fixedClips.Count * 256L));
                foreach (DrawingPageAnalysis2D page in definition.Pages)
                {
                    bytes = checked(bytes + Bytes(page.Records) + (page.Numeric.LongLength * 16) + Bytes(page.Paints) + Bytes(page.Clips) + Bytes(page.Images) + Bytes(page.Masks) + (page.References.LongLength * 128));
                }

                _snapshotBudget = data.ReserveRecording(bytes);
                _resources = ImageResourceRegistry2D.Retain([entry.Content]);
                _definition = definition;
                CompilationCount++;
                _views = views.ToArray();
                _content = entry.ContentRevision;
                _property = entry.PropertyRevision;
                _geometryBounds = entry.LocalGeometryBounds;
                _geometryTransform = entry.LocalGeometryTransform;
                _geometryClip = entry.GeometryClip;
                _geometryClipRule = entry.GeometryClipRule;
                _fixedClips = fixedClips.ToArray();
            }

            if (_definition!.Target.Description != target.Description)
            {
                // The graph contract follows the actual target; geometry and resident buffers stay intact.
                _definition = new(target, _definition.Pages, _definition.Textures.ToArray(), _definition.Samplers.ToArray());
            }

            _prepared = false;
            bool clean = _committed && _committedContent == _content && _committedProperty == _property;
            data.Begin();
            data.RetainedMode = true;
            data.PreserveContent = clean;
            data.RetainedView = (texture, desc) => _views.First(view => ReferenceEquals(view.Texture, texture) && view.Info.BaseMipLevel == desc.BaseMipLevel && view.Info.BaseArrayLayer == desc.BaseArrayLayer && view.Info.MipLevelCount == desc.MipLevelCount && view.Info.ArrayLayerCount == desc.ArrayLayerCount);
            GraphicsRendererStorage? previous = builder.RendererStorage;
            builder.RendererStorage = data;
            try
            {
                DrawingPlacement2D? placement = null;
                ScissorRect? scissor = target.TileScissor;
                if (usePlacement)
                {
                    Matrix3x2 pixels = Matrix3x2.CreateScale(target.PixelScale) * Matrix3x2.CreateTranslation(-target.PixelOrigin);
                    Matrix3x2 camera = entry.CameraTransform ?? entry.Transform;
                    Matrix3x2 forward = Matrix3x2.CreateScale(1 / _canonicalScale) * Matrix3x2.CreateTranslation(_canonicalBounds.X, _canonicalBounds.Y) * camera * pixels;
                    ModelValidation2D.Matrix(forward, nameof(entry));
                    Matrix3x2 viewport = (entry.ViewportTransform ?? Matrix3x2.Identity) * pixels;
                    if (!Matrix3x2.Invert(viewport, out Matrix3x2 clipInverse))
                    {
                        throw new ArgumentException("Viewport pixel transform must be invertible.", nameof(entry));
                    }

                    Rect2D bounds = entry.ViewportBounds!.Value;
                    placement = new(new(forward.M11, forward.M12, forward.M21, forward.M22), new(forward.M31, forward.M32, clipInverse.M31, clipInverse.M32), new(clipInverse.M11, clipInverse.M12, clipInverse.M21, clipInverse.M22), new(bounds.X, bounds.Y, bounds.X + bounds.Width, bounds.Y + bounds.Height));
                }

                GraphicsInputStage<DrawingFrameInput2D, DrawInput> input = DrawingStages.RetainedInputStage(_definition!, clean, () => _prepared = true, placement, scissor);
                var author = new GraphicsPipelineTemplateBuilder();
                GraphicsValue<DrawOutput> output = compose is null ? DrawingPipelineBuilder2D.Standard(author, author.Input(input)) : compose(author, author.Input(input), entry.Content.Commands);
                using GraphicsPipelineTemplate<DrawingFrameInput2D, DrawOutput> template = author.Compile<DrawingFrameInput2D, DrawOutput>(output);
                DrawingTextureInput2D[] images = _views.Select(view => new DrawingTextureInput2D(view.Texture, TextureState.Sampled, new(PipelineStage.VertexShader | PipelineStage.FragmentShader | PipelineStage.ComputeShader, ResourceAccess.ShaderRead))).ToArray();
                builder.Invoke(template, new DrawingFrameInput2D(target.Image, images, resources), target.Image.Linked is { IsTransient: true } ? GraphicsOutputSelection.None : GraphicsOutputSelection.All);
            }
            finally
            {
                builder.RendererStorage = previous;
            }
        }

        private static bool HasCurves(Path2D path) => path.Segments.Any(segment => segment.Verb is PathVerb2D.Quadratic or PathVerb2D.Cubic);

        private static long Bytes<T>(T[] values)
            where T : struct, IShaderArguments => checked(values.LongLength * T.TransferSize);
    }
}
