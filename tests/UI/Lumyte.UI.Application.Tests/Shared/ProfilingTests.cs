using System.Collections.Concurrent;
using System.Diagnostics.Tracing;
using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.UI.Windowing;
using Xunit;

namespace Lumyte.UI.Application.Tests;

/// <summary>Checks standard EventSource profiling and retained resource lifecycle events.</summary>
[Collection("Application profiling")]
public sealed partial class ProfilingTests
{
    private static async Task WaitForAsync(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!condition())
        {
            await Task.Delay(1, timeout.Token);
        }
    }

    private sealed class CaptureDriver : UiApplicationDriver
    {
        internal TaskCompletionSource Opened { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal TestWindow? Window { get; private set; }

        internal Action? OnDraw { get; set; }

        internal override bool SupportsScreenshots => true;

        public override ValueTask DisposeAsync() => ValueTask.CompletedTask;

        internal override ValueTask InitializeAsync(UiApplication application, IServiceProvider services, bool textInput, CancellationToken cancellationToken) => ValueTask.CompletedTask;

        internal override ValueTask<UiDriverWindow> CreateWindowAsync(string key, string title, Vector2 size, UiDriverWindow? owner, bool primary, CancellationToken cancellationToken)
        {
            Window = new TestWindow(key);
            return ValueTask.FromResult<UiDriverWindow>(Window);
        }

        internal override void Pump()
        {
        }

        internal override Task<bool> DrawAsync(UiDriverWindow window, DrawingSnapshot2D scene)
        {
            OnDraw?.Invoke();
            return Task.FromResult(true);
        }

        internal override ValueTask CloseWindowAsync(UiDriverWindow window) => window.DisposeAsync();

        internal override async ValueTask<byte[]> CaptureAsync(UiSurface surface, CancellationToken token)
        {
            Entered.SetResult();
            await Release.Task.WaitAsync(token);
            return [];
        }
    }

    private sealed class ObservingDriver : UiApplicationDriver
    {
        internal ConcurrentQueue<UiApplicationProfiling.Key> Keys { get; } = new();

        internal bool ContinuationsMatched { get; private set; } = true;

        public override ValueTask DisposeAsync() => ValueTask.CompletedTask;

        internal override ValueTask InitializeAsync(UiApplication application, IServiceProvider services, bool textInput, CancellationToken cancellationToken) => ValueTask.CompletedTask;

        internal override ValueTask<UiDriverWindow> CreateWindowAsync(string key, string title, Vector2 size, UiDriverWindow? owner, bool primary, CancellationToken cancellationToken) => ValueTask.FromResult<UiDriverWindow>(new TestWindow(key));

        internal override void Pump()
        {
        }

        internal override async Task<bool> DrawAsync(UiDriverWindow window, DrawingSnapshot2D scene)
        {
            UiApplicationProfiling.Key key = UiApplicationProfiling.ReadKey();
            Keys.Enqueue(key);
            await Task.Delay(1);
            ContinuationsMatched &= key == UiApplicationProfiling.ReadKey();
            return true;
        }

        internal override ValueTask CloseWindowAsync(UiDriverWindow window) => window.DisposeAsync();
    }

    private sealed class ProbeSubmission : IGraphicsSubmission
    {
        public SubmissionStatus Status => SubmissionStatus.Completed;

        internal int Waits { get; private set; }

        public void Dispose()
        {
        }

        public ValueTask WaitAsync(CancellationToken cancellationToken = default)
        {
            Waits++;
            return Waits == 1 ? ValueTask.FromException(new ArithmeticException()) : ValueTask.CompletedTask;
        }
    }

    private sealed class RetryResource : IDisposable
    {
        private bool _failed;

        public void Dispose()
        {
            if (!_failed)
            {
                _failed = true;
                throw new ArithmeticException();
            }
        }
    }

    private sealed class TimeoutSwapchain : IGraphicsSwapchain
    {
        public SwapchainDesc Configuration { get; } = new() { Width = 16, Height = 16, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment };

        public void Dispose()
        {
        }

        public void Reconfigure(SwapchainDesc desc) => throw new NotSupportedException();

        public ValueTask<SurfaceAcquireResult> AcquireNextFrameAsync(IGraphicsSemaphore? signalSemaphore = null, CancellationToken cancellationToken = default) => ValueTask.FromResult(new SurfaceAcquireResult(SurfaceStatus.Timeout, null));
    }

    private sealed class FailingDriver : UiApplicationDriver
    {
        private bool _drawn;
        private bool _failedAdvance;
        private bool _failedComplete;

        public override ValueTask DisposeAsync() => ValueTask.CompletedTask;

        internal override ValueTask InitializeAsync(UiApplication application, IServiceProvider services, bool textInput, CancellationToken cancellationToken) => ValueTask.CompletedTask;

        internal override ValueTask<UiDriverWindow> CreateWindowAsync(string key, string title, Vector2 size, UiDriverWindow? owner, bool primary, CancellationToken cancellationToken) => ValueTask.FromResult<UiDriverWindow>(new TestWindow(key));

        internal override void Pump()
        {
        }

        internal override Task<bool> DrawAsync(UiDriverWindow window, DrawingSnapshot2D scene)
        {
            _drawn = true;
            return Task.FromResult(true);
        }

        internal override bool AdvanceFrames()
        {
            if (_drawn && !_failedAdvance)
            {
                _failedAdvance = true;
                throw new ArithmeticException();
            }

            return false;
        }

        internal override void CompleteFrames()
        {
            if (_drawn && !_failedComplete)
            {
                _failedComplete = true;
                throw new ArithmeticException();
            }
        }

        internal override ValueTask CloseWindowAsync(UiDriverWindow window) => window.DisposeAsync();
    }

    private sealed class TestWindow(string key) : UiDriverWindow(key)
    {
        private readonly Guid _source = Guid.NewGuid();
        private bool _visible;
        private bool _closed;

        internal Action? OnAutomationFrame { get; set; }

        public override ValueTask DisposeAsync()
        {
            _closed = true;
            return ValueTask.CompletedTask;
        }

        internal override void BeginAutomationFrame() => OnAutomationFrame?.Invoke();

        internal override UiWindowSourceSnapshot CaptureState() => new(1, null, new(20, 10), Vector2.One, _visible, _visible, _closed, _source);

        internal override void Show() => _visible = true;

        internal override void SetTitle(string title)
        {
        }
    }

    private sealed record Event(int Id, object?[] Payload);

    private sealed class Capture : EventListener
    {
        internal Capture(EventKeywords keywords)
        {
            EnableEvents(UiApplicationProfiling.Log, EventLevel.Informational, keywords);
        }

        internal ConcurrentQueue<Event> Events { get; } = new();

        internal void SetKeywords(EventKeywords keywords)
        {
            DisableEvents(UiApplicationProfiling.Log);
            EnableEvents(UiApplicationProfiling.Log, EventLevel.Informational, keywords);
        }

        protected override void OnEventWritten(EventWrittenEventArgs eventData)
        {
            if (eventData.EventSource.Name == "Lumyte-UI-Application-Profiling")
            {
                Events.Enqueue(new(eventData.EventId, eventData.Payload?.ToArray() ?? []));
            }
        }
    }
}
