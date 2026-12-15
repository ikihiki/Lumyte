using System.Numerics;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using System.Text.Json;
using Lumyte.Documentation.Examples;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Browser;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;

namespace Lumyte.Documentation.Drawing2D.Browser;

[SupportedOSPlatform("browser")]
internal static partial class Program
{
    private static BrowserDevice? _device;
    private static Renderer2D? _renderer;
    private static IGraphicsTexture? _target;
    private static IGraphicsTextureView? _targetView;
    private static DrawingExample2D? _example;
    private static string _key = string.Empty;
    private static IGraphicsSurface? _surface;
    private static IGraphicsSwapchain? _swapchain;
    private static IGraphicsShader? _presentVertex;
    private static IGraphicsShader? _presentFragment;
    private static IGraphicsPipeline? _presentPipeline;
    private static IGraphicsSampler? _sampler;
    private static int _frames;
    private static bool _stopped;
    private static bool _rendered;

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
                Usage = TextureUsage.RenderAttachment | TextureUsage.Sampled,
            });
            _targetView = _target.CreateView();
            SurfaceCapabilities caps = _surface!.GetCapabilities();
            TextureFormat format = caps.Formats.FirstOrDefault(value => value is TextureFormat.Bgra8Unorm or TextureFormat.Rgba8Unorm);
            if (format is not (TextureFormat.Bgra8Unorm or TextureFormat.Rgba8Unorm) || !caps.AlphaModes.Contains(SurfaceAlphaMode.Opaque))
            {
                throw new NotSupportedException("The canvas cannot present opaque sRGB content.");
            }

            var configuration = new SwapchainDesc
            {
                Width = (uint)width,
                Height = (uint)height,
                Format = format,
                Usage = TextureUsage.RenderAttachment,
                AlphaMode = SurfaceAlphaMode.Opaque,
            };
            if (_swapchain is null)
            {
                _swapchain = _surface.CreateSwapchain(configuration);
            }
            else
            {
                _swapchain.Reconfigure(configuration);
            }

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
            _swapchain?.Dispose();
            _surface?.Dispose();
            _sampler?.Dispose();
            _presentPipeline?.Dispose();
            _presentFragment?.Dispose();
            _presentVertex?.Dispose();
            _device?.Dispose();
        }
    }

    internal static async Task StartAsync()
    {
        _key = JSHost.GlobalThis.GetPropertyAsString("lumyteDocumentationKey") ?? throw new InvalidOperationException("No example key supplied.");
        _example = DrawingExampleCatalog.Create(_key);
        _device = await BrowserDevice.CreateAsync(JSHost.GlobalThis.GetPropertyAsString("lumyteDocumentationGraphicsModule") ?? throw new InvalidOperationException("No graphics module URL supplied."));
        _renderer = new Renderer2D(_device, DrawingCommandRenderers2D.CreateDefault());
        using JSObject context = JSHost.GlobalThis.GetPropertyAsJSObject("lumyteDocumentationContext") ?? throw new InvalidOperationException("No GPUCanvasContext supplied.");
        _surface = _device.CreateSurface(context);
        _presentVertex = _device.CreateShader(ShaderArtifact.LoadEmbedded(typeof(PresentArguments).Assembly, "Lumyte.Documentation.present-vertex.lshader"));
        _presentFragment = _device.CreateShader(ShaderArtifact.LoadEmbedded(typeof(PresentArguments).Assembly, "Lumyte.Documentation.present-fragment.lshader"));
        _presentPipeline = _device.CreateGraphicsPipeline(new() { VertexShader = _presentVertex, FragmentShader = _presentFragment });
        _sampler = _device.CreateSampler(new());
    }

    private static async Task DrawAsync(float scale)
    {
        // Renderer2D owns a display-linear/sRGB attachment contract. Keep its target
        // on the GPU, then encode once into the browser's unorm canvas attachment.
        // Finish all asynchronous preparation before acquiring the turn-local canvas image.
        using PreparedDraw2D prepared = await _renderer!.PrepareAsync(_example!.Record(), new RenderTarget2D
        {
            View = _targetView!,
            PixelScale = scale,
            LoadOp = AttachmentLoadOp.Clear,
            ClearColor = new SRgba<float>(0.05f, 0.07f, 0.1f, 1),
        });
        using IArgumentTable table = _device!.CreateArgumentTable(new() { TextureCapacity = 1, SamplerCapacity = 1 });
        var arguments = new PresentArguments(table.WriteTexture(0, _targetView!), table.WriteSampler(0, _sampler!), new(_target!.Width, _target.Height), 1);
        SurfaceAcquireResult acquired = await _swapchain!.AcquireNextFrameAsync();
        using IGraphicsSurfaceFrame frame = acquired.Frame ?? throw new InvalidOperationException("Canvas acquisition failed: " + acquired.Status);
        using IGraphicsTextureView display = frame.Texture.CreateView();
        using IGraphicsCommandBuffer commands = _device.CreateCommandBuffer(new() { Label = "documentation-canvas-present" });
        var color = new BarrierScope(PipelineStage.ColorOutput, ResourceAccess.ColorWrite);
        var sample = new BarrierScope(PipelineStage.FragmentShader, ResourceAccess.ShaderRead);
        commands.Barrier(new TextureBarrierDesc
        {
            Texture = _target,
            Range = new(0, 1, 0, 1),
            BeforeState = _rendered ? TextureState.Sampled : TextureState.Undefined,
            AfterState = TextureState.ColorAttachment,
            Before = _rendered ? sample : default,
            After = color,
        });
        prepared.Record(commands);
        commands.Barrier(new TextureBarrierDesc { Texture = _target, Range = new(0, 1, 0, 1), BeforeState = TextureState.ColorAttachment, AfterState = TextureState.Sampled, Before = color, After = sample });
        commands.Barrier(new TextureBarrierDesc { Texture = frame.Texture, Range = new(0, 1, 0, 1), BeforeState = TextureState.Undefined, AfterState = TextureState.ColorAttachment, Before = default, After = color });
        IRenderEncoder render = commands.BeginRenderPass(new() { ColorAttachments = [new() { View = display, LoadOp = AttachmentLoadOp.Clear, StoreOp = AttachmentStoreOp.Store }] });
        try
        {
            render.SetPipeline(_presentPipeline!);
            render.SetArgumentTable(table);
            render.SetRenderState(new() { ColorTargets = [new()], Rasterization = new() { Cull = CullMode.None } });
            render.SetViewport(new(0, 0, _target.Width, _target.Height, 0, 1));
            render.SetScissor(new(0, 0, _target.Width, _target.Height));
            render.SetBlendConstant(new(0, 0, 0, 0));
            render.SetStencilReference(0);
            render.SetArguments(in arguments);
            render.Draw(3);
        }
        finally
        {
            render.End();
        }

        commands.Barrier(new TextureBarrierDesc { Texture = frame.Texture, Range = new(0, 1, 0, 1), BeforeState = TextureState.ColorAttachment, AfterState = TextureState.Present, Before = color, After = default });
        commands.Finish();
        using IGraphicsSubmission submission = _device.Queue.Submit([commands]);
        SurfaceStatus presented = frame.Present();
        await submission.WaitAsync();
        await frame.WaitForReleaseAsync();
        if (presented is not (SurfaceStatus.Success or SurfaceStatus.Suboptimal))
        {
            throw new InvalidOperationException("Canvas presentation failed: " + presented);
        }

        _rendered = true;
        _frames++;
    }
}
