using System.Diagnostics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.UI.Application;

/// <summary>Composes a window's ordinary retained content and image layers in their original painter order.</summary>
internal sealed class UiImageLayerRenderer : IDisposable
{
    private readonly IGraphicDevice _device;
    private readonly GraphicsPipelineSession _session;
    private readonly DrawingPipelineResources2D _resources;
    private readonly DrawingImageCompositor2D _compositor;
    private readonly Dictionary<object, IUiImageLayer> _layers = new(ReferenceEqualityComparer.Instance);
    private readonly List<Segment> _segments = [];
    private readonly HashSet<Frame> _frames = [];
    private readonly Definition _definition = new();
    private Task _lastDrawing = Task.CompletedTask;

    internal UiImageLayerRenderer(IGraphicDevice device)
    {
        _device = device;
        _session = new(device, new GraphicsSessionLayoutBuilder().Build(), new() { MaxResidentBytes = 512L * 1024 * 1024 });
        try
        {
            _resources = new(device);
            _compositor = new(device);
        }
        catch
        {
            _resources?.Dispose();
            _session.DisposeAsync().AsTask().GetAwaiter().GetResult();
            throw;
        }
    }

    public void Dispose()
    {
        // The window has drained the presenter or confirmed device retirement.
        foreach (Frame frame in _frames.ToArray())
        {
            frame.Release();
        }

        foreach (Segment segment in _segments)
        {
            segment.Dispose();
        }

        _session.DisposeAsync().AsTask().GetAwaiter().GetResult();
        _resources.Dispose();
        _compositor.Dispose();
        foreach (IUiImageLayer layer in _layers.Values)
        {
            layer.Dispose();
        }

        _layers.Clear();
    }

    internal async ValueTask DrainAsync() => await _lastDrawing;

    // Called synchronously on the UI owner before any asynchronous presentation work.
    internal Frame Capture(IReadOnlyList<UiHostedDrawingSource.LayerPlacement> placements)
    {
        var frame = new Frame(this);
        _frames.Add(frame);
        try
        {
            foreach (UiHostedDrawingSource.LayerPlacement placement in placements)
            {
                object key = placement.Source.ImageLayerKey ?? throw new InvalidOperationException("The layer identity changed during capture.");
                if (!_layers.TryGetValue(key, out IUiImageLayer? layer))
                {
                    layer = placement.Source.CreateImageLayer(_device);
                    _layers.Add(key, layer);
                }

                frame.Add(key, placement.Index, placement.Clip, layer.Acquire(placement.Transform));
            }

            return frame;
        }
        catch
        {
            frame.Release();
            throw;
        }
    }

    internal sealed class Frame(UiImageLayerRenderer owner) : IUiDrawingPreview
    {
        private readonly List<Layer> _layers = [];
        private readonly List<DrawingSceneReadLease2D?> _reads = [];
        private readonly long _started = Stopwatch.GetTimestamp();
        private bool _updated;
        private bool _inFlight;
        private double _recordMilliseconds;
        private double _appendMilliseconds;

        internal bool PreparationStarted { get; private set; }

        public void Dispose()
        {
            if (!_inFlight)
            {
                Release();
            }
        }

        public void OnFrameSubmitted()
        {
            foreach (Layer layer in _layers)
            {
                owner._layers[layer.Key].OnSubmitted();
            }
        }

        public async ValueTask<UiPreviewSubmit?> PrepareAsync(DrawingSnapshot2D scene, RenderTarget2D target, TextureBarrierDesc attachmentBarrier)
        {
            if (PreparationStarted)
            {
                throw new InvalidOperationException("An image frame may only be prepared once.");
            }

            PreparationStarted = true;
            await owner._lastDrawing;
            while (owner._segments.Count > _layers.Count + 1)
            {
                owner._segments[^1].Dispose();
                owner._segments.RemoveAt(owner._segments.Count - 1);
            }

            long start = Stopwatch.GetTimestamp();
            IReadOnlyList<DrawingSceneEntry2D> entries = ((IDrawingSceneSource2D)scene).Entries;
            int position = 0;
            for (int i = 0; i <= _layers.Count; i++)
            {
                int end = i < _layers.Count ? _layers[i].Index : entries.Count;
                if (owner._segments.Count <= i)
                {
                    owner._segments.Add(new(owner._session));
                }

                Segment segment = owner._segments[i];
                segment.Entries.Clear();
                while (position < end)
                {
                    DrawingSceneEntry2D entry = entries[position++];
                    if (entry.Visible && entry.Content.Count != 0)
                    {
                        segment.Entries.Add(entry);
                    }
                }

                if (segment.Entries.Count == 0 && segment.HasContent)
                {
                    segment.Dispose();
                    owner._segments[i] = new(owner._session);
                }

                _reads.Add(segment.Entries.Count == 0 ? null : segment.Record());
                _updated |= segment.Entries.Count != 0 && segment.Changed;
            }

            _recordMilliseconds = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            IGraphicsTexture texture = target.View.Texture;
            var output = new DrawingTarget2D
            {
                Description = new() { Width = texture.Width, Height = texture.Height, Format = texture.Format, Usage = texture.Usage },
                Image = new(texture, attachmentBarrier.BeforeState, attachmentBarrier.Before),
                PixelScale = 1,
                LoadOp = AttachmentLoadOp.Clear,
                ClearColor = target.ClearColor,
            };
            return SubmitAsync;

            async ValueTask<UiPreviewSubmission> SubmitAsync(GraphicsSubmissionAttempt attempt)
            {
                try
                {
                    GraphicsPipelineSubmission submission = await owner._session.SubmitAsync(owner._definition, (this, output), "ui-image-layers", attempt);
                    _inFlight = true;
                    owner._lastDrawing = FinishAsync(submission.Completion, Stopwatch.GetTimestamp(), texture);
                    return new(owner._lastDrawing);
                }
                catch
                {
                    _inFlight = attempt.State != GraphicsSubmissionState.NotSubmitted;
                    if (!_inFlight)
                    {
                        await owner._session.ResetAsync();
                    }

                    throw;
                }
            }
        }

        public void AppendTo(GraphicsPipelineBuilder builder, DrawingTarget2D input, CancellationToken cancellationToken = default)
        {
            long start = Stopwatch.GetTimestamp();
            DrawingTarget2D target = input;
            for (int i = 0; i < _reads.Count; i++)
            {
                if (_reads[i] is { } read)
                {
                    owner._segments[i].Renderer.AppendTo(builder, read, target, owner._resources, cancellationToken);
                    target = target with { LoadOp = AttachmentLoadOp.Load };
                }

                if (i < _layers.Count)
                {
                    Layer layer = _layers[i];
                    owner._compositor.AppendImages(builder, target, layer.Images?.Images ?? default, layer.Clip);
                    target = target with { LoadOp = AttachmentLoadOp.Load };
                }
            }

            _appendMilliseconds = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        }

        internal void Add(object key, int index, Rect2D clip, UiImageLayerFrame? frame) => _layers.Add(new(key, index, clip, frame));

        internal void Release()
        {
            if (!owner._frames.Remove(this))
            {
                return;
            }

            foreach (DrawingSceneReadLease2D? read in _reads)
            {
                read?.Dispose();
            }

            foreach (Layer layer in _layers)
            {
                layer.Images?.Dispose();
            }
        }

        private async Task FinishAsync(Task completion, long submitted, IGraphicsTexture target)
        {
            await completion;
            _inFlight = false;
            try
            {
                UiImageLayerTiming timing = new(_started, submitted, Stopwatch.GetTimestamp(), target.Width, target.Height, _updated, _recordMilliseconds, _appendMilliseconds);
                foreach (Layer layer in _layers)
                {
                    layer.Images?.Complete(timing);
                }

                // A newer already captured frame may still be using an otherwise inactive producer.
                if (owner._layers.Count == _layers.Count)
                {
                    return;
                }

                foreach ((object key, IUiImageLayer layer) in owner._layers)
                {
                    if (!owner._frames.Any(frame => frame._layers.Exists(item => ReferenceEquals(item.Key, key))))
                    {
                        owner._layers.Remove(key);
                        layer.Dispose();
                    }
                }
            }
            finally
            {
                Release();
            }
        }

        private readonly record struct Layer(object Key, int Index, Rect2D Clip, UiImageLayerFrame? Images);
    }

    private sealed class Segment : IDisposable
    {
        private readonly DrawingScene2D _scene = new();
        private readonly List<(DrawingNodeId2D Node, DrawingScenePlacementCache2D Cache)> _nodes = [];
        private readonly DrawingSceneEntry2D[] _single = new DrawingSceneEntry2D[1];

        internal Segment(GraphicsPipelineSession session)
        {
            Renderer = new DrawingPipelineBuilder2D().CacheComponentSelection().Use(DrawingPipelineComponents2D.GpuScanline).UsePreparedContent().Build(session);
        }

        internal DrawingRenderer2D Renderer { get; }

        internal List<DrawingSceneEntry2D> Entries { get; } = [];

        internal bool Changed { get; private set; }

        internal bool HasContent { get; private set; }

        public void Dispose()
        {
            _scene.Dispose();
            Renderer.Dispose();
        }

        internal DrawingSceneReadLease2D Record()
        {
            // A background rectangle must not force sibling glyph outlines into
            // the generic fragment path. Keep each element's recording intact.
            Changed = _nodes.Count != Entries.Count;
            while (_nodes.Count > Entries.Count)
            {
                _scene.Remove(_nodes[^1].Node);
                _nodes.RemoveAt(_nodes.Count - 1);
            }

            for (int index = 0; index < Entries.Count; index++)
            {
                _single[0] = Entries[index];
                if (index == _nodes.Count)
                {
                    var cache = new DrawingScenePlacementCache2D();
                    _nodes.Add((_scene.Insert(_scene.Root, index, cache.Get(_single)), cache));
                    continue;
                }

                (DrawingNodeId2D node, DrawingScenePlacementCache2D placement) = _nodes[index];
                DrawList2D drawing = placement.Get(_single);
                if (placement.Changed)
                {
                    _scene.ReplaceContent(node, drawing);
                    Changed = true;
                }
            }

            HasContent = true;
            return _scene.Borrow();
        }
    }

    private sealed class Definition : IGraphicsPipelineDefinition<(Frame Frame, DrawingTarget2D Target)>
    {
        public void AppendTo(GraphicsPipelineBuilder builder, (Frame Frame, DrawingTarget2D Target) input, CancellationToken cancellationToken = default)
            => input.Frame.AppendTo(builder, input.Target, cancellationToken);
    }
}
