using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.UI.Windowing;

namespace Lumyte.UI.Application;

/// <summary>Records one frame ahead while confirming presentations in GPU completion order.</summary>
internal sealed partial class UiHostedDrawingSource(Func<UiWindowSourceSnapshot> capture) : IUiWindowSource, IUiWindowPresentationStager
{
    private readonly List<Presentation> _presentations = [];

    private readonly HashSet<UiSurface> _paused = [];
    private Recording _current = new();
    private Recording? _submitted;

    public Guid SourceId { get; } = Guid.NewGuid();

    internal Action<Lumyte.UI.Compose.Definitions.Widget>? ValidateRoot { get; set; }

    internal Action<UiSurface>? ValidateSurface { get; set; }

    internal Func<DrawingSnapshot2D, CancellationToken, ValueTask>? PrepareCandidate { get; set; }

    internal IReadOnlyList<LayerPlacement> RecordedLayers => _current.Layers;

    public UiWindowSourceSnapshot CaptureState() => capture();

    public ValueTask<IUiWindowPresentation> PreparePresentationAsync(UiWindowPresentationView view, UiSurface surface, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        PrepareSurface(surface);
        var presentation = new Presentation(this, surface, view);
        _presentations.Add(presentation);
        return ValueTask.FromResult<IUiWindowPresentation>(presentation);
    }

    public bool TryTransformPoint(IUiWindowSource destination, Vector2 position, out Vector2 transformed)
    {
        transformed = position;
        return ReferenceEquals(destination, this);
    }

    public IUiStagedWindowPresentation BeginReplacement(IUiWindowPresentation? current, UiWindowPresentationView view, UiSurface candidate)
    {
        if (current is not null && (current is not Presentation presentation || !ReferenceEquals(presentation.Source, this)))
        {
            throw new ArgumentException("The current presentation belongs to another source.", nameof(current));
        }

        return new Staged(this, current as Presentation, candidate, view);
    }

    internal void Pause(UiSurface surface) => _paused.Add(surface);

    internal void Record(DrawingCanvas2D canvas)
    {
        BeginFrame();
        try
        {
            FrameItem[] items = PrepareFrame();
            RecordItems(canvas, items);
        }
        catch
        {
            CompleteFrame(false);
            throw;
        }
    }

    internal void AllowNextFrame() => _current.CanAdvance = true;

    internal bool TryAdvanceFrame()
    {
        if (!_current.CanAdvance || _current.Completion is null || _submitted?.Completion is not null)
        {
            return false;
        }

        (_submitted, _current) = (_current, _submitted ?? new Recording());
        return true;
    }

    internal void CompleteSubmittedFrame(bool presented) => Complete(_submitted!, presented);

    internal void CompleteFrame(bool presented = true) => Complete(_current, presented);

    internal UiVisualSnapshot[] RecordedVisuals() => _current.Views.Where(pair => pair.Value.View.IsVisible).Select(pair => pair.Key.Surface.VisualHost).OfType<UiVisualCoordinator>().SelectMany(coordinator => coordinator.Recorded).Distinct().ToArray();

    internal UiWindowPresentationView? Recorded(UiSurface surface) => _current.Views.FirstOrDefault(pair => ReferenceEquals(pair.Key.Surface, surface)).Value.View;

    internal UiWindowPresentationView Presented(UiWindowId window) => _presentations.Single(p => p.View.Window == window).Presented ?? throw new InvalidOperationException("No frame has been presented.");

    private static void Complete(Recording recording, bool presented)
    {
        if (recording.Completion is not { } frame)
        {
            return;
        }

        if (presented)
        {
            foreach ((Presentation token, RecordedView record) in recording.Views)
            {
                UiWindowPresentationView view = record.View;
                (token.Surface.VisualHost as UiVisualCoordinator)?.Presented(view, record.Ordinary, record.Revision);
                if (!token.Surface.PageTransitioning && record.Entries is { } entries)
                {
                    token.Surface.ConfirmVisualPresentation(entries);
                }

                token.Presented = view;
                token.PresentedGeometryRevision = view.GeometryRevision;
            }
        }

        recording.Completion = null;
        recording.CanAdvance = false;
        recording.Views.Clear();
        recording.Layers.Clear();
        frame.TrySetResult();
    }

    private void BeginFrame()
    {
        if (_current.Completion is not null)
        {
            throw new InvalidOperationException("Finish the previous frame before recording another.");
        }

        _current.Completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private void RecordItems(DrawingCanvas2D canvas, FrameItem[] items)
    {
        foreach (FrameItem item in items)
        {
            Presentation presentation = item.Presentation;
            UiWindowPresentationView view = item.View;
            if (!view.IsVisible)
            {
                _current.Views.Add(presentation, new(view));
                continue;
            }

            canvas.Save();
            try
            {
                canvas.Scale(view.Scale);
                canvas.ClipRect(view.ClipInPresentation);
                canvas.Translate(new(view.BoundsInPresentation.X, view.BoundsInPresentation.Y));
                (presentation.Surface.VisualHost as UiVisualCoordinator)?.BeginRecord();
                presentation.Surface.Record(canvas);
                CapturePresentation(presentation, view);
            }
            finally
            {
                canvas.Restore();
            }
        }
    }

    private void CapturePresentation(Presentation presentation, UiWindowPresentationView view)
    {
        UiSurface surface = presentation.Surface;
        bool ordinary = surface.VisualHost is not UiVisualCoordinator { Page: { Committed: true, IsFinal: false } };
        _current.Views.Add(presentation, new(view, surface.CaptureVisualPresentation(), surface.VisualRevision, ordinary));
    }

    private readonly record struct RecordedView(UiWindowPresentationView View, (UiPresenceEntry Entry, ulong Generation)[]? Entries = null, ulong Revision = 0, bool Ordinary = false);

    private sealed class Recording
    {
        internal Dictionary<Presentation, RecordedView> Views { get; } = [];

        internal List<LayerPlacement> Layers { get; } = [];

        internal TaskCompletionSource? Completion { get; set; }

        internal bool CanAdvance { get; set; }
    }

    private sealed class Presentation(UiHostedDrawingSource source, UiSurface surface, UiWindowPresentationView view) : IUiWindowPresentation
    {
        private Task? _retirement;

        public ulong PresentedGeometryRevision { get; set; }

        internal UiHostedDrawingSource Source => source;

        internal bool Active { get; set; } = true;

        internal UiSurface Surface { get; } = surface;

        internal UiDrawingScene2D? Drawing { get; set; }

        internal Rect2D? DrawingClip { get; set; }

        internal Path2D? DrawingClipPath { get; set; }

        internal UiWindowPresentationView View { get; private set; } = view;

        internal UiWindowPresentationView? Presented { get; set; }

        internal bool Closing { get; private set; }

        public void Update(UiWindowPresentationView next) => View = next;

        public ValueTask DisposeAsync()
        {
            Closing = true;
            _retirement ??= RetireAsync();
            return new(_retirement);
        }

        private async Task RetireAsync()
        {
            // Capture both tasks before yielding. The recording slots can rotate while we wait.
            Task? submitted = source._submitted?.Completion?.Task;
            Task? current = source._current.Completion?.Task;
            if (submitted is not null)
            {
                await submitted;
            }

            if (current is not null)
            {
                await current;
            }

            Drawing?.Dispose();
            Drawing = null;
            source._presentations.Remove(this);
            source._paused.Remove(Surface);
        }
    }

    private sealed class Staged(UiHostedDrawingSource source, Presentation? current, UiSurface surface, UiWindowPresentationView view) : IUiStagedWindowPresentation
    {
        private Presentation? _previous = current;
        private Presentation? _candidate;
        private object? _inputVersion;
        private UiSignalRevision _signalRevision;
        private bool _committed;
        private bool _discarded;
        private Lumyte.UI.Compose.Definitions.Widget? _root;
        private UiWindowSourceSnapshot? _state;

        public async ValueTask PrepareAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            source.PrepareSurface(surface);
            _root = surface.Root;
            _inputVersion = surface.InputVersionForWindowing;
            _signalRevision = surface.CommittedSignalRevision;
            _state = source.CaptureState();
            _candidate = new(source, surface, view) { Active = false };
            source._presentations.Add(_candidate);
            _candidate.Drawing = surface.CreateDrawingScene();
            _candidate.Drawing.UpdatePrepared();
            using DrawingSnapshot2D snapshot = _candidate.Drawing.Scene.CaptureSnapshot();
            if (source.PrepareCandidate is { } prepare)
            {
                await prepare(snapshot, cancellationToken);
            }
        }

        public bool TryValidateCommit(out string code)
        {
            code = "candidate-stale";
            return _candidate is not null && !_committed && !_discarded && ReferenceEquals(surface.Root, _root) && ReferenceEquals(surface.InputVersionForWindowing, _inputVersion) && surface.SignalRevision == _signalRevision && source.CaptureState() == _state;
        }

        public IUiWindowPresentation Commit()
        {
            if (_previous is not null)
            {
                _previous.Active = false;
                _previous = null;
            }

            _candidate!.Active = true;
            _committed = true;
            return _candidate;
        }

        public ValueTask DrainCandidateAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

        public async ValueTask DiscardAsync(CancellationToken cancellationToken)
        {
            if (_candidate is not null)
            {
                await _candidate.DisposeAsync().AsTask().WaitAsync(cancellationToken);
            }

            _discarded = true;
        }

        public ValueTask DisposeAsync()
        {
            if (!_committed && !_discarded)
            {
                throw new InvalidOperationException("Complete the staged replacement before disposal.");
            }

            return ValueTask.CompletedTask;
        }
    }
}
