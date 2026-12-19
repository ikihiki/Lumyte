using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Platform.TextInput.Abstractions;
using Lumyte.TextEditing;
using Lumyte.UI.TextEditing;
using Lumyte.UI.Windowing;
using Lumyte.UI.Windowing.TextInput;
using Lumyte.Windowing.Abstractions;
using Xunit;

namespace Lumyte.UI.Application.Tests;

/// <summary>Exercises automatic connection ownership using a deterministic backend, without claiming physical IME support.</summary>
public sealed partial class TextHostTests
{
    private static async Task WaitAsync(UiApplication app, Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (app.State == UiApplicationState.Starting)
        {
            await Task.Delay(1, timeout.Token);
        }

        while (true)
        {
            Assert.Null(app.Failure);
            if (await app.Dispatcher.InvokeAsync(condition, timeout.Token))
            {
                break;
            }

            await Task.Delay(1, timeout.Token);
        }
    }

    private sealed class SignalChildren : Lumyte.UI.CoreCompose.Definitions.Panel
    {
        private readonly UiArgument<bool> _show;
        private bool _showValue;

        internal SignalChildren(UiArgument<bool> show)
        {
            _show = show;
            _showValue = show.GetInitialValue();
            show.AttachTo(this, nameof(_showValue), _showValue, static (target, value) => target._showValue = value);
            if (_showValue)
            {
                Children.Initialize(new Lumyte.UI.TextEditing.Compose.Definitions.TextBox());
            }
        }

        protected override bool RebuildsChildren => true;

        protected override Lumyte.UI.Widget RebuildDeclaration(UiWidgetRebuildContext context) => new SignalChildren(_show);
    }

    private sealed class Driver(Backend backend) : UiApplicationDriver
    {
        internal override ITextInputService TextInput => backend;

        public override ValueTask DisposeAsync() => ValueTask.CompletedTask;

        internal override IUiTextInputTargetResolver CreateTextTargets(UiApplication application) => new Targets();

        internal override ValueTask InitializeAsync(UiApplication application, IServiceProvider services, bool textInput, CancellationToken cancellationToken) => ValueTask.CompletedTask;

        internal override ValueTask<UiDriverWindow> CreateWindowAsync(string key, string title, Vector2 size, UiDriverWindow? owner, bool primary, CancellationToken cancellationToken) => ValueTask.FromResult<UiDriverWindow>(new Window(key, size, backend));

        internal override void Pump() => backend.Advance();

        internal override Task<bool> DrawAsync(UiDriverWindow window, DrawingSnapshot2D scene) => Task.FromResult(true);

        internal override ValueTask CloseWindowAsync(UiDriverWindow window) => ValueTask.CompletedTask;
    }

    private sealed class Window(string key, Vector2 size, Backend backend) : UiDriverWindow(key)
    {
        private readonly Lumyte.Input.Abstractions.InputWindowId _origin = new(Guid.NewGuid());
        private readonly Guid _scope = Guid.NewGuid();
        private bool _visible;
        private IUiWindowSource? _presentation;

        internal override IUiWindowSource PresentationSource => backend.CandidatesEnabled ? _presentation ??= new DelayedSource(Source, backend) : Source;

        public override ValueTask DisposeAsync() => ValueTask.CompletedTask;

        internal override UiWindowSourceSnapshot CaptureState() => new(1, _origin, size, Vector2.One, _visible, _visible, false, _scope);

        internal override void Show() => _visible = true;

        internal override void SetTitle(string title)
        {
        }
    }

    private sealed class DelayedSource(IUiWindowSource source, Backend backend) : IUiWindowSource, IUiWindowPresentationStager
    {
        public Guid SourceId => source.SourceId;

        private IUiWindowSource Inner => source;

        public UiWindowSourceSnapshot CaptureState() => source.CaptureState();

        public IUiStagedWindowPresentation BeginReplacement(IUiWindowPresentation? current, UiWindowPresentationView view, UiSurface candidate) => ((IUiWindowPresentationStager)source).BeginReplacement(current is DelayedPresentation delayed ? delayed.Inner : current, view, candidate);

        public async ValueTask<IUiWindowPresentation> PreparePresentationAsync(UiWindowPresentationView view, UiSurface surface, CancellationToken cancellationToken)
        {
            IUiWindowPresentation presentation = await source.PreparePresentationAsync(view, surface, cancellationToken);
            return new DelayedPresentation(presentation, backend, view.Role == UiWindowRole.ImeCandidates);
        }

        public bool TryTransformPoint(IUiWindowSource destination, Vector2 position, out Vector2 transformed) => source.TryTransformPoint(destination is DelayedSource delayed ? delayed.Inner : destination, position, out transformed);
    }

    private sealed class DelayedPresentation(IUiWindowPresentation presentation, Backend backend, bool candidate) : IUiWindowPresentation
    {
        public ulong PresentedGeometryRevision => presentation.PresentedGeometryRevision;

        internal IUiWindowPresentation Inner => presentation;

        public void Update(UiWindowPresentationView view) => presentation.Update(view);

        public async ValueTask DisposeAsync()
        {
            if (candidate && backend.CandidatesEnabled)
            {
                backend.CandidateRetirementStarted = true;
                await backend.CandidateRetirement.Task;
            }

            await presentation.DisposeAsync();
        }
    }

    private sealed class Targets : IUiTextInputTargetResolver
    {
        public TextInputTarget Resolve(UiWindowId focus, UiWindowId presentation, Guid surface, Guid editor) => new(new WindowId(Guid.NewGuid(), 1), new WindowId(Guid.NewGuid(), 2), surface, editor);
    }

    private sealed class Backend : ITextInputService, ITextInputQuiescence, ITextInputInputGate
    {
        public TextInputFeatures Features => TextInputFeatures.CommittedText | TextInputFeatures.Composition | TextInputFeatures.Geometry;

        public bool IsInputIdle => Current?.Status.IsComposing != true;

        public bool IsCandidateInputIdle => true;

        internal Session? Current { get; private set; }

        internal bool CandidatesEnabled { get; init; }

        internal TaskCompletionSource CandidateRetirement { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal bool CandidateRetirementStarted { get; set; }

        internal int Begins { get; private set; }

        internal int Gates { get; private set; }

        public void Dispose()
        {
        }

        public ITextInputSession Begin(TextInputTarget target, TextDocument document, ITextDocumentNavigator navigator)
        {
            Assert.True(Current is null || Current.IsReleased);
            Begins++;
            return Current = new(target, document, navigator) { CandidatesEnabled = CandidatesEnabled };
        }

        public void Advance() => Current?.Advance();

        public IReadOnlyList<TextInputKey> DrainKeys() => [];

        public IDisposable AcquireInputGate(bool allowComposition = false)
        {
            Gates++;
            return new Guard(() => Gates--);
        }
    }

    private sealed class Session(TextInputTarget target, TextDocument document, ITextDocumentNavigator navigator) : TextInputSessionBase(target, document, navigator, 1)
    {
        public override ImeCandidateSupport CandidateSupport => new(CandidatesEnabled, CandidatesEnabled, false, string.Empty);

        public override ImeCandidateState CandidateState => new(CandidatesEnabled ? new(Status.SessionId, Generation, 1) : null, ImeCandidatePresentationState.Custom, string.Empty);

        internal bool DelayRelease { get; set; }

        internal bool CandidatesEnabled { get; init; }

        protected override bool CanRelease => !DelayRelease;

        public override ImeCandidateSnapshot? CaptureCandidates() => !CandidatesEnabled || IsReleased ? null
            : new(new(Status.SessionId, Generation, 1), 1, Document.CaptureSnapshot().Revision, [new(0, "candidate")], 0, [0], 0, ImeCandidateOperations.None);

        protected override void ReleaseCore()
        {
        }
    }

    private sealed class Guard(Action release) : IDisposable
    {
        private Action? _release = release;

        public void Dispose() => Interlocked.Exchange(ref _release, null)?.Invoke();
    }

    private sealed class LayoutProvider : IUiTextLayoutProvider
    {
        public UiTextLayout CreateLayout(TextDocumentSnapshot document, float maximumWidth, Lumyte.UI.Styling.TextStyle? style = null) => new Layout(document);
    }

    private sealed class Layout(TextDocumentSnapshot document) : UiTextLayout
    {
        public override ulong DocumentRevision => document.Revision;

        public override Vector2 Size => new(document.Text.Length * 8, 20);

        public override TextLayout2D Drawing { get; } = TextLayout2D.FromDrawings(document.Text, default, default, 1, []);

        public override IReadOnlyList<UiTextCaret> CaretStops => TextDocument.GraphemeBoundaries(document.Text).Select(index => new UiTextCaret(index, TextCaretAffinity.Leading)).ToArray();

        public override Rect2D GetCaretBounds(UiTextCaret caret) => new(caret.Position * 8, 0, 1, 20);

        public override IReadOnlyList<Rect2D> GetRangeBounds(TextSpan range) => [new(range.Start * 8, 0, range.Length * 8, 20)];

        public override UiTextCaret HitTest(Vector2 position) => new(Math.Clamp((int)(position.X / 8), 0, document.Text.Length), TextCaretAffinity.Leading);

        public override UiTextCaret MoveCaret(UiTextCaret caret, bool forward) => new(forward ? CaretStops.Select(stop => stop.Position).FirstOrDefault(position => position > caret.Position, document.Text.Length) : CaretStops.Select(stop => stop.Position).LastOrDefault(position => position < caret.Position, 0), caret.Affinity);
    }
}
