using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.UI.Windowing;

namespace Lumyte.UI.Application.Tests;

/// <summary>Checks actual compositor image leases and retiring budget accounting at GPU boundaries.</summary>
public sealed partial class VisualResourceTests
{
    private sealed class MotionHost : IUiVisualHost
    {
        public bool CanPresent => true;

        public UiMotionOptions Motion { get; } = new();

        public bool Record(UiElement widget, DrawingCanvas2D canvas) => false;
    }

    private sealed class BufferDriver : UiApplicationDriver
    {
        private readonly Queue<(TaskCompletionSource<UiVisualSnapshot?> Completion, IDisposable Reservation)> _captures = new();

        internal override bool SupportsVisuals => true;

        internal int Captures { get; private set; }

        public override ValueTask DisposeAsync() => ValueTask.CompletedTask;

        internal void CompleteCapture()
        {
            (TaskCompletionSource<UiVisualSnapshot?> completion, IDisposable reservation) = _captures.Dequeue();
            var texture = new Texture();
            completion.SetResult(new(texture, new View(texture), reservation));
        }

        internal override ValueTask<UiVisualSnapshot?> CaptureVisualAsync(DrawList2D commands, uint width, uint height, IDisposable reservation, IReadOnlyList<UiVisualSnapshot>? visuals = null)
        {
            Captures++;
            var completion = new TaskCompletionSource<UiVisualSnapshot?>();
            _captures.Enqueue((completion, reservation));
            return new(completion.Task);
        }

        internal override ValueTask InitializeAsync(UiApplication application, IServiceProvider services, bool textInput, CancellationToken cancellationToken) => ValueTask.CompletedTask;

        internal override ValueTask<UiDriverWindow> CreateWindowAsync(string key, string title, Vector2 size, UiDriverWindow? owner, bool primary, CancellationToken cancellationToken) => ValueTask.FromResult<UiDriverWindow>(new BufferWindow(key));

        internal override void Pump()
        {
        }

        internal override Task<bool> DrawAsync(UiDriverWindow window, DrawingSnapshot2D scene) => Task.FromResult(true);

        internal override ValueTask CloseWindowAsync(UiDriverWindow window) => window.DisposeAsync();
    }

    private sealed class BufferWindow(string key) : UiDriverWindow(key)
    {
        private readonly Guid _scope = Guid.NewGuid();
        private bool _visible;
        private bool _closed;
        private ulong _revision = 1;

        public override ValueTask DisposeAsync()
        {
            _closed = true;
            _revision++;
            return ValueTask.CompletedTask;
        }

        internal override UiWindowSourceSnapshot CaptureState() => new(_revision, null, new(10, 10), Vector2.One, _visible, _visible, _closed, _scope);

        internal override void Show()
        {
            _visible = true;
            _revision++;
        }

        internal override void SetTitle(string title)
        {
        }
    }

    private sealed class Texture : IGraphicsTexture
    {
        public uint Width => 10;

        public uint Height => 10;

        public uint MipLevels => 1;

        public uint ArrayLayers => 1;

        public TextureFormat Format => TextureFormat.Rgba16Float;

        public TextureUsage Usage => TextureUsage.Sampled | TextureUsage.RenderAttachment;

        internal int Disposals { get; private set; }

        public void Dispose() => Disposals++;

        public (uint Width, uint Height) GetMipSize(uint mipLevel) => (Width, Height);

        public IGraphicsTextureView CreateView(TextureViewDesc? desc = null) => new View(this);
    }

    private sealed class View(IGraphicsTexture texture) : IGraphicsTextureView
    {
        public IGraphicsTexture Texture => texture;

        public TextureViewInfo Info => new() { Format = texture.Format, Dimension = TextureViewDimension.D2, BaseMipLevel = 0, MipLevelCount = 1, BaseArrayLayer = 0, ArrayLayerCount = 1 };

        internal int Disposals { get; private set; }

        public void Dispose() => Disposals++;
    }

    private sealed class Submission : IGraphicsSubmission
    {
        private bool _failed;

        public SubmissionStatus Status => SubmissionStatus.Pending;

        public void Dispose()
        {
        }

        public ValueTask WaitAsync(CancellationToken cancellationToken = default)
        {
            if (!_failed)
            {
                _failed = true;
                throw new ArithmeticException("pending-gpu");
            }

            return ValueTask.CompletedTask;
        }
    }
}
