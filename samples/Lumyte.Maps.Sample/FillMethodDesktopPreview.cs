using System.Diagnostics;
using System.Diagnostics.Tracing;
using System.Text.Json;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.UI.Application;

namespace Lumyte.Maps.Sample;

// Draws directly into the host intermediate; no readback or image upload for presentation.
internal sealed class FillMethodDesktopPreview(IGraphicDevice device, FillMethod2D method) : IUiDrawingPreview
{
    private static long _completedFrames;
    private readonly DrawingScenePlacementCache2D _placements = new();
    private FillMethodRenderer2D? _renderer;
    private ProgressiveFillRenderer2D? _progressive;
    private TextureDesc? _description;
    private float _pixelScale;
    private int _lastPending = -1;

    internal static bool IsSettled { get; private set; } = true;

    internal static ProgressiveFillFrame2D? LastFrame { get; private set; }

    internal static long CompletedFrames => Interlocked.Read(ref _completedFrames);

    public void Dispose()
    {
        _progressive?.Dispose();
        _renderer?.Dispose();
    }

    public async ValueTask<UiPreviewSubmit?> PrepareAsync(DrawingSnapshot2D scene, RenderTarget2D target, TextureBarrierDesc attachmentBarrier)
    {
        IGraphicsTexture texture = target.View.Texture;
        var description = new TextureDesc { Width = texture.Width, Height = texture.Height, Format = texture.Format, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource };
        if (_description != description || _pixelScale != target.PixelScale)
        {
            _renderer?.Dispose();
            _progressive?.Dispose();
            _progressive = null;
            _renderer = null;
            _description = null;
            LastFrame = null;
            _lastPending = -1;
            var info = new DrawingTargetInfo2D { Description = description, PixelScale = target.PixelScale };
            if (method == FillMethod2D.GpuScanline && Environment.GetEnvironmentVariable("LUMYTE_PROGRESSIVE_DRAWING") != "0")
            {
                _progressive = new(
                    device,
                    info,
                    preparationMilliseconds: double.Parse(Environment.GetEnvironmentVariable("LUMYTE_PROGRESSIVE_PREPARE_MS") ?? "2", System.Globalization.CultureInfo.InvariantCulture),
                    maxResidentBytes: long.Parse(Environment.GetEnvironmentVariable("LUMYTE_2D_CACHE_GPU_BYTES") ?? "1073741824", System.Globalization.CultureInfo.InvariantCulture),
                    maxCpuResidentBytes: long.Parse(Environment.GetEnvironmentVariable("LUMYTE_2D_CACHE_CPU_BYTES") ?? "1073741824", System.Globalization.CultureInfo.InvariantCulture),
                    maxCachedAssets: int.Parse(Environment.GetEnvironmentVariable("LUMYTE_2D_CACHE_ENTRIES") ?? "1024", System.Globalization.CultureInfo.InvariantCulture));
                IsSettled = false;
            }
            else
            {
                _renderer = new(device, info, method);
                IsSettled = true;
            }

            _description = description;
            _pixelScale = target.PixelScale;
            Console.WriteLine($"fill-preview: {method}, {texture.Width}x{texture.Height}, DPI={target.PixelScale}, direct GPU target, strokes=GpuPatches, live window");
        }

        long placing = Stopwatch.GetTimestamp();
        IReadOnlyList<DrawingSceneEntry2D> entries = ((IDrawingSceneSource2D)scene).Entries;
        DrawList2D drawing = _placements.Get(entries);
        bool changed = _placements.Changed;

        double placementMilliseconds = Stopwatch.GetElapsedTime(placing).TotalMilliseconds;
        if (_progressive is not null)
        {
            ProgressiveFillFrame2D progressive = await _progressive.RenderToTargetAsync(drawing, target.View, attachmentBarrier, DrawingProgram2D.Linear(target.ClearColor));
            IsSettled = progressive.Complete;
            LastFrame = progressive;
            Interlocked.Increment(ref _completedFrames);
            if (_lastPending != progressive.PendingGroups)
            {
                _lastPending = progressive.PendingGroups;
                Console.WriteLine($"fill-progress: ready={progressive.CurrentGroups}/{progressive.DesiredGroups}; pending={progressive.PendingGroups}; deferred={progressive.DeferredGroups}; failed={progressive.FailedGroups}; complete={progressive.Complete}; error={progressive.Error}");
            }

            if (ProfileEvents.Log.IsEnabled())
            {
                ProfileEvents.Log.Frame(JsonSerializer.Serialize(new { changed, changeReason = _placements.ChangeReason, placementMilliseconds, progressive = true, frame = progressive with { Pixels = [] } }));
            }

            return null;
        }

        FillMethodFrame2D frame = await _renderer!.RenderToTargetAsync(drawing, target.View, attachmentBarrier, DrawingProgram2D.Linear(target.ClearColor));
        Interlocked.Increment(ref _completedFrames);
        if (ProfileEvents.Log.IsEnabled())
        {
            ProfileEvents.Log.Frame(JsonSerializer.Serialize(new { changed, changeReason = _placements.ChangeReason, placementMilliseconds, frame.PrepareMilliseconds, frame.RecordMilliseconds, frame.SubmitWaitMilliseconds, frame.FrameMilliseconds, frame.UploadBytes, frame.GeometryCount, frame.Candidates, frame.Preparation }));
        }

        return null;
    }

    internal static async Task WaitForSettledAsync(CancellationToken cancellationToken)
    {
        long after = Interlocked.Read(ref _completedFrames) + 2;
        long started = Stopwatch.GetTimestamp();
        while (Interlocked.Read(ref _completedFrames) < after || !IsSettled)
        {
            if (Stopwatch.GetElapsedTime(started).TotalSeconds > 30)
            {
                throw new TimeoutException($"Drawing did not settle: pending={LastFrame?.PendingGroups}, deferred={LastFrame?.DeferredGroups}, failed={LastFrame?.FailedGroups}, error={LastFrame?.Error}.");
            }

            await Task.Delay(16, cancellationToken);
        }
    }

    [EventSource(Name = "Lumyte-Maps-Fill-Preview")]
    private sealed class ProfileEvents : EventSource
    {
        internal static readonly ProfileEvents Log = new();

        [Event(1, Level = EventLevel.Informational)]
        public void Frame(string json) => WriteEvent(1, json);
    }
}
