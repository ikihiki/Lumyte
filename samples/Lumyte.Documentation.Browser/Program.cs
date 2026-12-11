using System.Numerics;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using System.Text.Json;
using Lumyte.Documentation.Examples;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Browser;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;

namespace Lumyte.Documentation.Browser;

[SupportedOSPlatform("browser")]
internal static partial class Program
{
    private static BrowserDevice? _device;
    private static Renderer2D? _renderer;
    private static IGraphicsTexture? _target;
    private static IGraphicsTextureView? _targetView;
    private static DrawingExample2D? _example;
    private static string _key = string.Empty;
    private static byte[] _pixels = [];
    private static int _frames;
    private static bool _stopped;
    private static bool _rendered;

    [JSExport]
    internal static byte[] GetPixels() => _pixels;

    [JSExport]
    internal static async Task<string> InputAsync(string action, double x, double y, int width, int height)
    {
        ObjectDisposedException.ThrowIf(_stopped, typeof(Program));
        switch (action)
        {
            case "move": _example!.MovePointer(new Vector2((float)x, (float)y)); break;
            case "click": _example!.Click(); break;
            case "reset":
                _example!.Dispose();
                _example = DrawingExampleCatalog.Create(_key);
                break;
            case "frame": break;
            default: throw new ArgumentException("Unknown input action.", nameof(action));
        }

        if (width < 1 || height < 1 || width > 4096 || height > 4096)
        {
            throw new ArgumentOutOfRangeException(nameof(width));
        }

        if (_target is null || _target.Width != (uint)width || _target.Height != (uint)height)
        {
            _targetView?.Dispose();
            _target?.Dispose();
            _target = _device!.CreateTexture(new TextureDesc
            {
                Width = (uint)width,
                Height = (uint)height,
                Format = TextureFormat.Rgba8Srgb,
                Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource,
            });
            _targetView = _target.CreateView();
            _rendered = false;
        }

        await DrawAsync((float)width / 320);
        DrawingExampleState state = _example!.Snapshot;
        return JsonSerializer.Serialize(new BrowserState(state.Position.X, state.Position.Y, state.Color.R, state.Color.G, state.Color.B, state.Revision, _frames), BrowserJsonContext.Default.BrowserState);
    }

    [JSExport]
    internal static void Stop()
    {
        if (!_stopped)
        {
            _stopped = true;
            _example?.Dispose();
            _renderer?.Dispose();
            _targetView?.Dispose();
            _target?.Dispose();
            _device?.Dispose();
            _pixels = [];
        }
    }

    private static async Task Main()
    {
        _key = JSHost.GlobalThis.GetPropertyAsString("lumyteDocumentationKey") ?? throw new InvalidOperationException("No example key supplied.");
        _example = DrawingExampleCatalog.Create(_key);
        _device = await BrowserDevice.CreateAsync("./lumyte-graphics.js");
        _renderer = new Renderer2D(_device, DrawingCommandRenderers2D.CreateDefault());
    }

    private static async Task DrawAsync(float scale)
    {
        // This documentation host presents the actual sRGB GPU readback. JavaScript
        // copies pixels only; it never reimplements shapes or evaluates the model.
        // Readback is intentionally simple, not a benchmark or a zero-copy path.
        using PreparedDraw2D prepared = await _renderer!.PrepareAsync(_example!.Record(), new RenderTarget2D
        {
            View = _targetView!,
            PixelScale = scale,
            LoadOp = AttachmentLoadOp.Clear,
            ClearColor = new SRgba<float>(0.05f, 0.07f, 0.1f, 1),
        });
        using IGraphicsCommandBuffer commands = _device!.CreateCommandBuffer(new());
        uint alignment = _device.GetTextureCopyLayout(TextureFormat.Rgba8Srgb).BytesPerRowAlignment;
        uint rowBytes = checked(_target!.Width * 4);
        uint pitch = checked(((rowBytes + alignment - 1) / alignment) * alignment);
        using IGraphicsBuffer<byte> readback = _device.CreateBuffer<byte>(new()
        {
            Count = checked(pitch * _target.Height),
            Usage = BufferUsage.CopyDestination,
            Memory = MemoryPreference.Readback,
        });
        commands.Barrier(new TextureBarrierDesc
        {
            Texture = _target,
            Range = new(0, 1, 0, 1),
            BeforeState = _rendered ? TextureState.CopySource : TextureState.Undefined,
            AfterState = TextureState.ColorAttachment,
            Before = _rendered ? new(PipelineStage.Copy, ResourceAccess.CopyRead) : default,
            After = new(PipelineStage.ColorOutput, ResourceAccess.ColorWrite),
        });
        prepared.Record(commands);
        commands.Barrier(new TextureBarrierDesc
        {
            Texture = _target,
            Range = new(0, 1, 0, 1),
            BeforeState = TextureState.ColorAttachment,
            AfterState = TextureState.CopySource,
            Before = new(PipelineStage.ColorOutput, ResourceAccess.ColorWrite),
            After = new(PipelineStage.Copy, ResourceAccess.CopyRead),
        });
        commands.CopyTextureToBuffer(
            new TextureCopyRegion { Texture = _target, Width = _target.Width, Height = _target.Height },
            new BufferTextureCopyLayout { Buffer = readback.SliceElements(0, readback.Count), BytesPerRow = pitch, RowsPerImage = _target.Height });
        commands.Barrier(new BufferBarrierDesc<byte>
        {
            Buffer = readback.SliceElements(0, readback.Count),
            Before = new(PipelineStage.Copy, ResourceAccess.CopyWrite),
            After = new(PipelineStage.Host, ResourceAccess.HostRead),
        });
        commands.Finish();
        using IGraphicsSubmission submission = _device.Queue.Submit([commands]);
        await submission.WaitAsync();
        await readback.MapAsync();
        byte[] padded = new byte[checked((int)readback.Count)];
        try
        {
            readback.CopyTo(padded);
        }
        finally
        {
            readback.Unmap();
        }

        _pixels = new byte[checked((int)(rowBytes * _target.Height))];
        for (int y = 0; y < _target.Height; y++)
        {
            padded.AsSpan(checked(y * (int)pitch), (int)rowBytes).CopyTo(_pixels.AsSpan(checked(y * (int)rowBytes)));
        }

        _rendered = true;
        _frames++;
    }
}
