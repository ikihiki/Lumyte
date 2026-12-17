using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Platform.Abstractions;
using Lumyte.Platform.TextInput.Abstractions;
using Lumyte.UI.Automation;
using Lumyte.UI.Windowing;

namespace Lumyte.UI.Application;

internal abstract class UiApplicationDriver : IAsyncDisposable
{
    internal virtual bool CurrentThread => false;

    internal virtual bool SupportsScreenshots => false;

    internal virtual bool NativeWindows => false;

    internal virtual bool IsPhysicalInputIdle => true;

    internal virtual IWindowInputSource? InputSource => null;

    internal virtual ITextInputService? TextInput => null;

    internal virtual IClipboard? Clipboard => null;

    internal virtual bool IsQuitRequested => false;

    internal Action<UiDriverWindow>? CloseRequested { get; set; }

    internal Func<Lumyte.Input.InputRecord, bool>? DispatchInput { get; set; }

    internal Action? SynchronizeFocus { get; set; }

    internal virtual bool CanAnimate => true;

    internal virtual bool SupportsVisuals => false;

    internal virtual bool SupportsImageLayers => false;

    public abstract ValueTask DisposeAsync();

    internal virtual ValueTask<T> WithGraphicsAsync<T>(Func<Lumyte.Graphics.Abstractions.IGraphicDevice, ValueTask<T>> action) => throw new NotSupportedException("This driver does not expose graphics uploads.");

    internal virtual Lumyte.UI.Windowing.TextInput.IUiTextInputTargetResolver CreateTextTargets(UiApplication application) => new Lumyte.UI.Windowing.TextInput.UiPlatformTextInputTargetResolver(application.Windows, InputSource!, application.ResolveNative);

    internal virtual ValueTask<UiVisualSnapshot?> CaptureVisualAsync(DrawList2D commands, uint width, uint height, IDisposable reservation, IReadOnlyList<UiVisualSnapshot>? visuals = null)
    {
        reservation.Dispose();
        return ValueTask.FromResult<UiVisualSnapshot?>(null);
    }

    internal virtual ValueTask<bool> UpdateVisualAsync(UiVisualSnapshot image, DrawList2D commands, IReadOnlyList<UiVisualSnapshot> visuals) => ValueTask.FromResult(false);

    internal virtual ValueTask<byte[]> CaptureAsync(UiSurface surface, CancellationToken token) => throw new NotSupportedException("This driver does not provide GPU readback.");

    internal virtual async ValueTask<UiAutomationCapturedFrame> CaptureFrameAsync(UiSurface surface, CancellationToken token) => new(await CaptureAsync(surface, token), null);

    internal abstract ValueTask InitializeAsync(UiApplication application, IServiceProvider services, bool textInput, CancellationToken cancellationToken);

    internal abstract ValueTask<UiDriverWindow> CreateWindowAsync(string key, string title, Vector2 size, UiDriverWindow? owner, bool primary, CancellationToken cancellationToken);

    internal abstract void Pump();

    internal abstract Task<bool> DrawAsync(UiDriverWindow window, DrawingSnapshot2D scene);

    internal abstract ValueTask CloseWindowAsync(UiDriverWindow window);

    internal virtual IUiWindowManager CreateWindowManager(TimeProvider clock) => new HostedUiWindowManager(clock);

    internal virtual ValueTask DrainVisualsAsync() => ValueTask.CompletedTask;

    internal virtual ValueTask RetireResourcesAsync() => ValueTask.CompletedTask;

    internal virtual ValueTask PrepareCandidateAsync(UiDriverWindow window, DrawingSnapshot2D commands, CancellationToken cancellationToken) => ValueTask.CompletedTask;

    internal virtual ValueTask DrainWindowAsync(UiDriverWindow window) => ValueTask.CompletedTask;

    internal virtual Lumyte.Windowing.Abstractions.IWindow? ResolveNative(Guid source) => null;

    internal virtual void DispatchPendingInput()
    {
    }

    internal virtual void CompleteFrames()
    {
    }

    internal virtual bool AdvanceFrames() => false;

    internal virtual void WaitForWork(UiApplicationDispatcher dispatcher, TimeSpan timeout) => dispatcher.WaitForWork(timeout);

    internal virtual void EndOwnerWait()
    {
    }

    internal virtual ValueTask NextTurnAsync(TimeSpan interval) => new(Task.Delay(interval));
}
