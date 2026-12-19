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
internal sealed partial class Program : IDisposable
{
    // The page host serializes GPU calls, including open/close. Keep only
    // device resources shared; every canvas owns an independent session.
    private static readonly Dictionary<int, Program> _sessions = [];
    private static BrowserDevice? _device;
    private static Renderer2D? _renderer;
    private static IGraphicsShader? _presentVertex;
    private static IGraphicsShader? _presentFragment;
    private static IGraphicsPipeline? _presentPipeline;
    private static IGraphicsSampler? _sampler;
    private readonly string _key;
    private readonly Lumyte.UI.Styling.UiTheme? _galleryTheme;
    private readonly Playground? _playground;
    private readonly IGraphicsSurface? _surface;
    private IGraphicsTexture? _target;
    private IGraphicsTextureView? _targetView;
    private DrawingExample2D _example;
    private IGraphicsSwapchain? _swapchain;
    private int _frames;
    private bool _rendered;

    private Program(string key, JSObject? context)
    {
        if (key.StartsWith("gallery:", StringComparison.Ordinal))
        {
            string[] parts = key.Split(':', 3);
            if (parts.Length != 3 || parts[1] is not ("light" or "dark"))
            {
                throw new ArgumentException("Expected gallery:light|dark:component.", nameof(key));
            }

            _galleryTheme = parts[1] == "light" ? Lumyte.UI.ModernThemes.Light : Lumyte.UI.ModernThemes.Dark;
            key = "playground:" + parts[2];
        }

        _key = key;
        if (key.StartsWith("playground:", StringComparison.Ordinal))
        {
            _playground = new Playground(key, _galleryTheme);
        }

        _example = CreateExample();
        try
        {
            if (context is not null)
            {
                _surface = _device!.CreateSurface(context);
            }
            else if (_example.Timeline is null && !VectorShape.Supports(key))
            {
                throw new NotSupportedException("Expected a vector preview.");
            }
        }
        catch
        {
            _example.Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        _example.Dispose();
        _targetView?.Dispose();
        _target?.Dispose();
        _swapchain?.Dispose();
        _surface?.Dispose();
    }

    [JSExport]
    internal static async Task OpenAsync(int id, string key, string module, JSObject context)
    {
        using (context)
        {
            try
            {
                if (_device is null)
                {
                    _device = await BrowserDevice.CreateAsync(module);
                    _renderer = new Renderer2D(_device, DrawingCommandRenderers2D.CreateDefault());
                    _presentVertex = _device.CreateShader(ShaderArtifact.LoadEmbedded(typeof(PresentArguments).Assembly, "Lumyte.Documentation.present-vertex.lshader"));
                    _presentFragment = _device.CreateShader(ShaderArtifact.LoadEmbedded(typeof(PresentArguments).Assembly, "Lumyte.Documentation.present-fragment.lshader"));
                    _presentPipeline = _device.CreateGraphicsPipeline(new() { VertexShader = _presentVertex, FragmentShader = _presentFragment });
                    _sampler = _device.CreateSampler(new());
                }

                _sessions.Add(id, new Program(key, context));
            }
            catch
            {
                ReleaseIfIdle();
                throw;
            }
        }
    }

    [JSExport]
    internal static Task<string> InputAsync(int id, string action, double x, double y, int width, int height) =>
        _sessions[id].DispatchAsync(action, x, y, width, height);

    [JSExport]
    internal static void OpenVector(int id, string key)
    {
        if (!key.StartsWith("features/animation/", StringComparison.Ordinal) && !VectorShape.Supports(key.StartsWith("gallery:", StringComparison.Ordinal) ? "playground:" + key.Split(':', 3)[2] : key))
        {
            throw new ArgumentException("Expected a vector lesson.", nameof(key));
        }

        _sessions.Add(id, new Program(key, null));
    }

    [JSExport]
    internal static string Controls(string key) =>
        JsonSerializer.Serialize(Playground.Describe(key) with { Vector = VectorShape.Supports(key) }, BrowserJsonContext.Default.PlaygroundStory);

    [JSExport]
    internal static async Task<string> PlayAsync(int id, string settings, double x, double y, int width, int height)
    {
        Program session = _sessions[id];
        Playground playground = session._playground ?? throw new InvalidOperationException("Not a playground.");
        playground.Update(session._example, settings, x, y);
        return await session.RenderPlaygroundAsync(playground, width, height);
    }

    [JSExport]
    internal static void Stop(int id)
    {
        if (_sessions.Remove(id, out Program? session))
        {
            session.Dispose();
            ReleaseIfIdle();
        }
    }

    private static void ReleaseIfIdle()
    {
        if (_sessions.Values.Any(session => session._surface is not null))
        {
            return;
        }

        _renderer?.Dispose();
        _sampler?.Dispose();
        _presentPipeline?.Dispose();
        _presentFragment?.Dispose();
        _presentVertex?.Dispose();
        _device?.Dispose();
        _renderer = null;
        _sampler = null;
        _presentPipeline = null;
        _presentFragment = null;
        _presentVertex = null;
        _device = null;
    }

    private async Task<string> DispatchAsync(string action, double x, double y, int width, int height)
    {
        switch (action)
        {
            case "move": _example.MovePointer(new Vector2((float)x, (float)y)); break;
            case "tap": _example.Tap(new Vector2((float)x, (float)y)); break;
            case "click": _example.Click(); break;
            case "seek" when _example.Timeline is { } timeline && double.IsFinite(x):
                timeline.Seek(Math.Clamp(x, 0, timeline.Duration));
                break;
            case "speed" when _example.Timeline is { } player && x is 0.5 or 1 or 2:
                player.SetSpeed(x);
                break;
            case "option" when _example.Timeline?.SetOption is { } select && x is 0 or 1:
                select(x == 1);
                break;
            case "advance":
                // Pack the two three-valued axes into one of nine directions.
                int axes = (int)x;
                _example.Advance(new Vector2((axes % 3) - 1, (axes / 3) - 1), (float)y);
                break;
            case "reset":
                DrawingExample2D replacement = DrawingExampleCatalog.Create(_key);
                _example.Dispose();
                _example = replacement;
                break;
            case "frame": break;
            default: throw new ArgumentException("Unknown input action.", nameof(action));
        }

        MotionShape[]? shapes = null;
        if (_surface is null)
        {
            shapes = MotionShape.Record(_example.Record());
            _frames++;
        }
        else
        {
            await RenderAsync(width, height);
        }

        DrawingExampleState state = _example.Snapshot;
        return JsonSerializer.Serialize(new BrowserState(state.Position.X, state.Position.Y, state.Color.R, state.Color.G, state.Color.B, state.Revision, _frames, _example.IsTimed, _example.IsPlaying, _example.Caption, _example.Timeline?.Duration ?? 0, _example.Timeline?.Position() ?? 0, _example.Timeline?.OptionLabel, shapes), BrowserJsonContext.Default.BrowserState);
    }

    private async Task<string> RenderPlaygroundAsync(Playground playground, int width, int height)
    {
        if (_surface is null)
        {
            await _example.PrepareAsync();
            return playground.Snapshot(_example, VectorShape.Record(_example.Record()));
        }

        await RenderAsync(width, height);
        return playground.Snapshot(_example);
    }

    private async Task RenderAsync(int width, int height)
    {
        ArgumentNullException.ThrowIfNull(_surface);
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
            SurfaceCapabilities caps = _surface.GetCapabilities();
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
    }

    private async Task DrawAsync(float scale)
    {
        if (_example.Texture is { } texture)
        {
            await texture.PrepareAsync(_device!);
        }

        // Renderer2D owns a display-linear/sRGB attachment contract. Keep its target
        // on the GPU, then encode once into the browser's unorm canvas attachment.
        // Finish all asynchronous preparation before acquiring the turn-local canvas image.
        using PreparedDraw2D prepared = await _renderer!.PrepareAsync(_example.Record(), new RenderTarget2D
        {
            View = _targetView!,
            PixelScale = scale,
            LoadOp = AttachmentLoadOp.Clear,
            ClearColor = _galleryTheme?.Colors.Surface ?? (_playground is not null && !_key.Contains("drawing2d/", StringComparison.Ordinal)
                ? Lumyte.UI.Styling.StandardThemes.Light.Colors.Surface
                : ((_playground?.Light ?? _key.Contains("#look-", StringComparison.Ordinal))
                    ? new SRgba<float>(1, 1, 1, 1)
                    : new SRgba<float>(0.05f, 0.07f, 0.1f, 1))),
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

    private DrawingExample2D CreateExample() => _galleryTheme is null
        ? _playground?.Create(_key) ?? DrawingExampleCatalog.Create(_key)
        : UiPreview.WithTheme(_galleryTheme, () => _playground!.CreateGallery(_key));
}
