using System.Diagnostics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;

namespace Lumyte.UI.Application;

/// <summary>Composes a window's ordinary retained content and image layers in their original painter order.</summary>
internal sealed class UiImageLayerRenderer : IDisposable
{
    private readonly IGraphicDevice _device;
    private readonly DirectDrawingImageCompositor2D _compositor;
    private readonly Dictionary<object, IUiImageLayer> _layers = new(ReferenceEqualityComparer.Instance);
    private readonly List<Segment> _segments = [];
    private readonly HashSet<Frame> _frames = [];
    private Task _lastDrawing = Task.CompletedTask;

    internal UiImageLayerRenderer(IGraphicDevice device)
    {
        _device = device;
        _compositor = new(device);
    }

    public void Dispose()
    {
        // The window has drained the presenter or confirmed device retirement.
        foreach (Frame frame in _frames.ToArray())
        {
            frame.Release(retired: true);
        }

        foreach (Segment segment in _segments)
        {
            segment.Dispose();
        }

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
        private readonly List<Step> _steps = [];
        private readonly long _started = Stopwatch.GetTimestamp();
        private IGraphicsCommandBuffer? _commands;
        private IGraphicsSubmission? _submission;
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
                    owner._segments.Add(new(owner._device));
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
                    owner._segments[i] = new(owner._device);
                }

                _reads.Add(segment.Entries.Count == 0 ? null : segment.Record());
                _updated |= segment.Entries.Count != 0 && segment.Changed;
            }

            _recordMilliseconds = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            IGraphicsTexture texture = target.View.Texture;
            _steps.Add(new(null, owner._compositor.Prepare(target, default, new(0, 0, texture.Width, texture.Height))));
            RenderTarget2D loaded = target with { LoadOp = AttachmentLoadOp.Load };
            for (int index = 0; index < _reads.Count; index++)
            {
                if (_reads[index] is { } read)
                {
                    _steps.Add(new(await owner._segments[index].Renderer.PrepareAsync(read, loaded), null));
                }

                if (index < _layers.Count)
                {
                    Layer layer = _layers[index];
                    _steps.Add(new(null, owner._compositor.Prepare(loaded, layer.Images?.Images ?? default, layer.Clip)));
                }
            }

            return SubmitAsync;

            ValueTask<UiPreviewSubmission> SubmitAsync(UiSubmissionAttempt attempt)
            {
                long append = Stopwatch.GetTimestamp();
                try
                {
                    _commands = owner._device.CreateCommandBuffer(new() { Label = "ui-image-layers" });
                    var color = new BarrierScope(PipelineStage.ColorOutput, ResourceAccess.ColorRead | ResourceAccess.ColorWrite);
                    _commands.Barrier(attachmentBarrier);
                    for (int index = 0; index < _steps.Count; index++)
                    {
                        if (index != 0)
                        {
                            _commands.Barrier(new TextureBarrierDesc { Texture = texture, Range = new(0, 1, 0, 1), BeforeState = TextureState.ColorAttachment, AfterState = TextureState.ColorAttachment, Before = color, After = color });
                        }

                        _steps[index].Record(_commands);
                    }

                    _commands.Finish();
                    _appendMilliseconds = Stopwatch.GetElapsedTime(append).TotalMilliseconds;
                    _submission = attempt.Submit(owner._device.Queue, new() { CommandBuffers = [_commands] });
                    _inFlight = true;
                    foreach (Step step in _steps)
                    {
                        step.Scene?.AttachSubmission(_submission);
                    }

                    owner._lastDrawing = FinishAsync(attempt.Completion!, Stopwatch.GetTimestamp(), texture);
                    attempt.TrackCompletion(owner._lastDrawing);
                    return ValueTask.FromResult(new UiPreviewSubmission(owner._lastDrawing));
                }
                catch (Exception failure)
                {
                    _inFlight = attempt.State != UiSubmissionState.NotSubmitted;
                    if (_inFlight)
                    {
                        owner._lastDrawing = Task.FromException(failure);
                    }

                    throw;
                }
            }
        }

        internal void Add(object key, int index, Rect2D clip, UiImageLayerFrame? frame) => _layers.Add(new(key, index, clip, frame));

        internal void Release(bool retired = false)
        {
            if (!owner._frames.Contains(this))
            {
                return;
            }

            ReleaseDrawing(retired);
            foreach (DrawingSceneReadLease2D? read in _reads)
            {
                read?.Dispose();
            }

            foreach (Layer layer in _layers)
            {
                layer.Images?.Dispose();
            }

            owner._frames.Remove(this);
        }

        private void ReleaseDrawing(bool retired)
        {
            _commands?.Dispose();
            _commands = null;
            while (_steps.Count != 0)
            {
                Step step = _steps[^1];
                if (step.Scene is { } scene)
                {
                    if (retired)
                    {
                        scene.ReleaseAfterDeviceRetirement();
                    }
                    else if (_submission is not null)
                    {
                        scene.Retire();
                    }
                    else if (step.Recorded)
                    {
                        scene.AbortUnsubmitted();
                    }
                    else
                    {
                        scene.Dispose();
                    }

                    step.Scene = null;
                }

                step.Images?.Dispose();
                step.Images = null;
                _steps.RemoveAt(_steps.Count - 1);
            }

            _submission?.Dispose();
            _submission = null;
        }

        private async Task FinishAsync(Task completion, long submitted, IGraphicsTexture target)
        {
            await completion;
            _inFlight = false;
            try
            {
                ReleaseDrawing(retired: false);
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

                foreach ((object key, IUiImageLayer layer) in owner._layers.ToArray())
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

        private sealed class Step(PreparedDrawingFrame2D? scene, PreparedDraw2D? images)
        {
            internal PreparedDrawingFrame2D? Scene { get; set; } = scene;

            internal PreparedDraw2D? Images { get; set; } = images;

            internal bool Recorded { get; private set; }

            internal void Record(IGraphicsCommandBuffer commands)
            {
                Recorded = true;
                Scene?.Record(commands);
                Images?.Record(commands);
            }
        }
    }

    private sealed class Segment : IDisposable
    {
        private readonly DrawingScene2D _scene = new();
        private readonly List<(DrawingNodeId2D Node, DrawingScenePlacementCache2D Cache)> _nodes = [];
        private readonly DrawingSceneEntry2D[] _single = new DrawingSceneEntry2D[1];

        internal Segment(IGraphicDevice device)
        {
            Renderer = new(device, DrawingCommandRenderers2D.CreateDefault());
        }

        internal Renderer2D Renderer { get; }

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
}
