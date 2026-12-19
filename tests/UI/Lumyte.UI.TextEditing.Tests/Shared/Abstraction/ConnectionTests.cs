using System.Globalization;
using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Platform.Abstractions;
using Lumyte.Platform.TextInput.Abstractions;
using Lumyte.TextEditing;
using Lumyte.UI.Windowing;
using Lumyte.UI.Windowing.Tests;
using Lumyte.UI.Windowing.TextInput;
using Lumyte.Windowing.Abstractions;
using Xunit;

namespace Lumyte.UI.TextEditing.Tests;

/// <summary>Defines connection tests.</summary>
public sealed partial class ConnectionTests
{
    private static TextBoxElement Element(UiSurface surface, Lumyte.UI.Widget declaration)
    {
        var pending = new Stack<UiElement>();
        pending.Push(surface.RootElement);
        while (pending.TryPop(out UiElement? element))
        {
            if (ReferenceEquals(element.Widget, declaration))
            {
                return (TextBoxElement)element;
            }

            foreach (UiElement child in element.Children)
            {
                pending.Push(child);
            }
        }

        throw new InvalidOperationException("The declaration is not mounted.");
    }

    private static IEnumerable<UiElement> Descendants(UiElement element)
    {
        yield return element;
        foreach (UiElement child in element.Children)
        {
            foreach (UiElement nested in Descendants(child))
            {
                yield return nested;
            }
        }
    }

    private sealed class Fixture : IDisposable
    {
        private readonly UiWindowRegistration _registration;
        private readonly UiWindowBinding _binding;
        private bool _connectionDisposed;

        /// <summary>Initializes a new instance of the <see cref = "Fixture"/> class.</summary>
        /// <param name="multipleEditors">Whether to create sibling editors in one surface.</param>
        /// <param name="decorated">Whether to apply nested body offsets.</param>
        /// <param name="scrolled">Whether to wrap the editor in a real viewport.</param>
        /// <param name="numeric">An optional actual numeric editor declaration.</param>
        /// <param name="panel">Zero for none, one for Expander, two for tabs.</param>
        /// <param name="virtualized">Whether to place the editor in a bounded virtual item range.</param>
        /// <param name="textEditor">An optional specialized text editor.</param>
        /// <param name="clipboard">An optional borrowed clipboard probe.</param>
        /// <param name="layoutProvider">An optional borrowed provider for native recording only.</param>
        /// <param name="content">An optional composite containing an editor.</param>
        public Fixture(bool multipleEditors = false, bool decorated = false, bool scrolled = false, Compose.Definitions.NumericBox? numeric = null, int panel = 0, bool virtualized = false, Compose.Definitions.TextBox? textEditor = null, IClipboard? clipboard = null, IUiTextLayoutProvider? layoutProvider = null, Widget? content = null)
        {
            Provider = layoutProvider ?? new LayoutProvider();
            Compose.Definitions.TextBox editor = textEditor ?? numeric ?? new Compose.Definitions.TextBox()
            {
                Text = string.Empty,
                TestId = "editor",
                OnTextChanged = change =>
                {
                    Changes++;
                    LastOrigin = change.Origin;
                },
            };
            Lumyte.UI.TextEditing.UiEditorTextContext.Provide(Provider, editor);
            editor.TestId = "editor";
            Compose.Definitions.TextBox other = Lumyte.UI.TextEditing.UiEditorTextContext.Provide(Provider, new Compose.Definitions.TextBox { Text = string.Empty, TestId = "other" });
            if (decorated)
            {
                Lumyte.UI.CoreCompose.Padding.Sides(13, 7, 2, 3)(editor);
                Lumyte.UI.CoreCompose.Border.Stroke(new(1, 0, 0, 1), 0)(editor);
            }

            if (content is not null)
            {
                UiEditorTextContext.Provide(Provider, content);
            }

            Surface = new(content ?? (virtualized ? Collections.Compose.ListBox<int>(items: Enumerable.Range(0, 1000).ToArray(), keySelector: item => item.ToString(CultureInfo.InvariantCulture), itemTemplate: item => item == 0 ? editor : Lumyte.UI.CoreCompose.SizedBox(height: 20), height: 60, virtualization: new Collections.UiItemVirtualization(20, 0)) : scrolled ? Lumyte.UI.CoreCompose.ScrollView(controller: Scroll)[Lumyte.UI.CoreCompose.Stack()[editor, Lumyte.UI.CoreCompose.SizedBox(height: 600)]] : multipleEditors ? Lumyte.UI.CoreCompose.Stack()[editor, other] : editor));
            if (panel != 0)
            {
                Surface.Dispose();
                Surface = new(panel == 1
                    ? Controls.Compose.Expander(isExpanded: true)[Controls.Compose.Expander.Content()[editor]]
                    : Controls.Compose.TabView(selectedKey: "a")[Controls.Compose.TabItem(key: "a")[Controls.Compose.TabItem.Content()[editor]], Controls.Compose.TabItem(key: "b")]);
            }

            if (virtualized)
            {
                Surface.SetViewport(Source.Size);
                Surface.UpdateLayout();
            }

            Editor = content is null ? Element(Surface, editor) : Descendants(Surface.RootElement).OfType<TextBoxElement>().First();
            _registration = Windows.Register(Source);
            Task<UiWindowBinding> binding = Windows.BindPresentationAsync(_registration.Window, Surface).AsTask();
            for (int index = 0; index < 12; index++)
            {
                Windows.Advance();
                Source.Present();
            }

            _binding = binding.GetAwaiter().GetResult();
            Connection = new(Surface, Windows, _registration.Window, Service, new Resolver(), clipboard);
            Pump();
        }

        /// <summary>Gets the source.</summary>
        public TestSource Source { get; } = new();

        /// <summary>Gets the borrowed scroll controller.</summary>
        public ScrollController Scroll { get; } = new();

        /// <summary>Gets the windows.</summary>
        public HostedUiWindowManager Windows { get; } = new();

        /// <summary>Gets the service.</summary>
        public Backend Service { get; } = new();

        /// <summary>Gets the document.</summary>
        public TextDocument Document => Editor.Document;

        /// <summary>Gets the borrowed concrete layout provider for construction expressions.</summary>
        public IUiTextLayoutProvider Provider { get; }

        /// <summary>Gets the editor.</summary>
        public TextBoxElement Editor { get; }

        /// <summary>Gets the surface.</summary>
        public UiSurface Surface { get; }

        /// <summary>Gets the connection.</summary>
        public UiTextInputConnection Connection { get; }

        /// <summary>Gets the second editor used to check surface-wide automatic routing.</summary>
        public TextBoxElement OtherEditor => (TextBoxElement)Surface.RootElement.Children[1];

        /// <summary>Gets the changes.</summary>
        public int Changes { get; private set; }

        /// <summary>Gets the origin of the committed edit notification.</summary>
        public TextEditOrigin? LastOrigin { get; private set; }

        /// <summary>Pump.</summary>
        public void Pump()
        {
            for (int index = 0; index < 4; index++)
            {
                Windows.Advance();
                Service.Advance();
                if (!_connectionDisposed)
                {
                    Connection.Advance();
                }

                Surface.SetViewport(Source.Size);
                Surface.UpdateLayout();
                if (!_connectionDisposed)
                {
                    Connection.PublishGeometry();
                }

                Source.Present();
            }
        }

        /// <summary>Dispose.</summary>
        public void Dispose()
        {
            Connection.BeginStop();
            Pump();
            Assert.True(Connection.IsStopped);
            Connection.Dispose();
            _connectionDisposed = true;
            Task retired = _binding.DisposeAsync().AsTask();
            Pump();
            Assert.True(retired.IsCompletedSuccessfully);
            _registration.Dispose();
            Pump();
            Windows.BeginStop();
            Pump();
            Windows.Dispose();
            Surface.Dispose();
            Scroll.Dispose();
        }
    }

    private sealed class Resolver : IUiTextInputTargetResolver
    {
        /// <summary>Resolve.</summary>
        /// <param name = "focus">The focus.</param>
        /// <param name = "presentation">The presentation.</param>
        /// <param name = "surface">The surface.</param>
        /// <param name = "editor">The editor.</param>
        /// <returns>The operation result.</returns>
        public TextInputTarget Resolve(UiWindowId focus, UiWindowId presentation, Guid surface, Guid editor) => new(new WindowId(Guid.NewGuid(), 1), new WindowId(Guid.NewGuid(), 2), surface, editor);
    }

    private sealed class Backend : ITextInputService, ITextInputQuiescence, ITextInputInputGate
    {
        /// <summary>Gets the current.</summary>
        public Session? Current { get; private set; }

        /// <summary>Gets the gates.</summary>
        public int Gates { get; private set; }

        /// <summary>Gets the acquisitions.</summary>
        public int Acquisitions { get; private set; }

        /// <summary>Gets the features.</summary>
        public TextInputFeatures Features => TextInputFeatures.CommittedText | TextInputFeatures.Composition | TextInputFeatures.Geometry;

        /// <summary>Gets a value indicating whether this option is enabled.</summary>
        public bool IsInputIdle => Current?.Status.IsComposing != true;

        /// <summary>Gets a value indicating whether this option is enabled.</summary>
        public bool IsCandidateInputIdle => true;

        /// <summary>Begin.</summary>
        /// <param name = "target">The target.</param>
        /// <param name = "document">The document.</param>
        /// <param name = "navigator">The navigator.</param>
        /// <returns>The operation result.</returns>
        public ITextInputSession Begin(TextInputTarget target, TextDocument document, ITextDocumentNavigator navigator) => Current = new(target, document, navigator);

        /// <summary>Advance.</summary>
        public void Advance() => Current?.Advance();

        /// <summary>Drain Keys.</summary>
        /// <returns>The operation result.</returns>
        public IReadOnlyList<TextInputKey> DrainKeys() => [];

        /// <summary>Dispose.</summary>
        public void Dispose()
        {
        }

        /// <summary>Acquire Input Gate.</summary>
        /// <param name = "allowComposition">The allow composition.</param>
        /// <returns>The operation result.</returns>
        public IDisposable AcquireInputGate(bool allowComposition = false)
        {
            Gates++;
            Acquisitions++;
            return new Gate(() => Gates--);
        }

        private sealed class Gate(Action release) : IDisposable
        {
            /// <summary>Dispose.</summary>
            public void Dispose() => release();
        }
    }

    private sealed class Session(TextInputTarget target, TextDocument document, ITextDocumentNavigator navigator) : TextInputSessionBase(
 target,
 document,
 navigator,
 1)
    {
        private bool _custom;

        /// <summary>Gets or sets the candidates.</summary>
        public ImeCandidateSnapshot? Candidates { get; set; }

        /// <summary>Gets the candidate support.</summary>
        public override ImeCandidateSupport CandidateSupport => new(true, true, true, string.Empty);

        /// <summary>Gets the candidate state.</summary>
        public override ImeCandidateState CandidateState => new(Candidates?.Id, _custom && Candidates is not null ? ImeCandidatePresentationState.Custom : ImeCandidatePresentationState.System, string.Empty);

        /// <summary>Gets a value indicating whether the test session has no queued platform input.</summary>
        public override bool IsInputIdle => !InputBusy && base.IsInputIdle;

        internal bool DelayRelease { get; set; }

        internal bool InputBusy { get; set; }

        protected override bool CanRelease => !DelayRelease;

        /// <summary>Configure Candidate Ui.</summary>
        /// <param name = "policy">The policy.</param>
        /// <param name = "prepared">The prepared.</param>
        public override void ConfigureCandidateUi(ImeCandidateUiPolicy policy, bool prepared)
        {
            base.ConfigureCandidateUi(policy, prepared);
            _custom = policy == ImeCandidateUiPolicy.PreferCustom && prepared;
        }

        /// <summary>Capture Candidates.</summary>
        /// <returns>The operation result.</returns>
        public override ImeCandidateSnapshot? CaptureCandidates() => _custom ? Candidates : null;

        /// <summary>Request Candidate Async.</summary>
        /// <param name = "action">The action.</param>
        /// <param name = "cancellationToken">The cancellation token.</param>
        /// <returns>The operation result.</returns>
        public override ValueTask<ImeCandidateResult> RequestCandidateAsync(ImeCandidateAction action, CancellationToken cancellationToken = default) => ValueTask.FromResult(new ImeCandidateResult(action, Candidates?.Id == action.Id && Candidates.Revision == action.ExpectedRevision, "fixture"));

        /// <summary>Return Candidates To System Async.</summary>
        /// <param name = "cancellationToken">The cancellation token.</param>
        /// <returns>The operation result.</returns>
        public override ValueTask ReturnCandidatesToSystemAsync(CancellationToken cancellationToken = default)
        {
            _custom = false;
            return ValueTask.CompletedTask;
        }

        /// <summary>Release Core.</summary>
        protected override void ReleaseCore()
        {
        }
    }

    private sealed class LayoutProvider : IUiTextLayoutProvider
    {
        public UiTextLayout CreateLayout(TextDocumentSnapshot document, float maximumWidth, Lumyte.UI.Styling.TextStyle? style = null) => new Layout(document);
    }

    private sealed class Layout(TextDocumentSnapshot document) : UiTextLayout
    {
        public override ulong DocumentRevision => document.Revision;

        // Reserve one caret cell for an empty editor so pointer hit-testing reaches it.
        public override Vector2 Size => new(Math.Max(1, document.Text.Length) * 8, 20);

        public override TextLayout2D Drawing { get; } = TextLayout2D.FromDrawings(document.Text, default, default, 1, []);

        public override IReadOnlyList<UiTextCaret> CaretStops => TextDocument.GraphemeBoundaries(document.Text).Select(index => new UiTextCaret(index, TextCaretAffinity.Leading)).ToArray();

        public override Rect2D GetCaretBounds(UiTextCaret caret) => new(caret.Position * 8, 0, 1, 20);

        public override IReadOnlyList<Rect2D> GetRangeBounds(TextSpan range) => [new(range.Start * 8, 0, range.Length * 8, 20)];

        public override UiTextCaret HitTest(Vector2 position) => new(Math.Clamp((int)(position.X / 8), 0, document.Text.Length), TextCaretAffinity.Leading);

        public override UiTextCaret MoveCaret(UiTextCaret caret, bool forward) => new(forward ? CaretStops.Select(stop => stop.Position).FirstOrDefault(position => position > caret.Position, document.Text.Length) : CaretStops.Select(stop => stop.Position).LastOrDefault(position => position < caret.Position, 0), caret.Affinity);
    }
}
