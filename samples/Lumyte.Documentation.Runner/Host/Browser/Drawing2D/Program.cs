using System.Numerics;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using System.Text.Json;
using Lumyte.Documentation.Examples;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Browser;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Input.Abstractions;
using Lumyte.Mathematics.Colors;
using Lumyte.UI;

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
    private readonly Playground? _playground;
    private readonly IGraphicsSurface _surface;
    private IGraphicsTexture? _target;
    private IGraphicsTextureView? _targetView;
    private DrawingExample2D _example;
    private IGraphicsSwapchain? _swapchain;
    private int _frames;
    private bool _rendered;

    private Program(string key, JSObject context)
    {
        _key = key;
        if (key.StartsWith("playground:", StringComparison.Ordinal))
        {
            _playground = new Playground(key);
        }

        _example = _playground?.Create(key) ?? DrawingExampleCatalog.Create(key);
        try
        {
            _surface = _device!.CreateSurface(context);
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
        _surface.Dispose();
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
    internal static string Controls(string key) =>
        JsonSerializer.Serialize(Playground.Describe(key), BrowserJsonContext.Default.PlaygroundStory);

    [JSExport]
    internal static async Task<string> PlayAsync(int id, string settings, double x, double y, int width, int height)
    {
        Program session = _sessions[id];
        Playground playground = session._playground ?? throw new InvalidOperationException("Not a playground.");
        playground.Update(session._example, settings, x, y);
        await session.RenderAsync(width, height);
        return playground.Snapshot(session._example);
    }

    [JSExport]
    internal static async Task<string> InteractAsync(int id, string data, int width, int height)
    {
        if (data.Length > 4096)
        {
            throw new ArgumentException("Input payload is too large.", nameof(data));
        }

        Program session = _sessions[id];
        Playground playground = session._playground ?? throw new InvalidOperationException("Not a playground.");
        using var document = JsonDocument.Parse(data);
        JsonElement input = document.RootElement;
        string kind = input.GetProperty("kind").GetString() ?? string.Empty;
        if (kind == "reset")
        {
            playground.ResetObservations();
            DrawingExample2D replacement = playground.Create(session._key);
            session._example.Dispose();
            session._example = replacement;
        }
        else
        {
            UiInput value;
            if (kind == "blur")
            {
                value = new UiFocusLostInput();
            }
            else if (kind == "key")
            {
                if (!Enum.TryParse(input.GetProperty("key").GetString(), out Key key) || !Enum.IsDefined(key))
                {
                    throw new ArgumentException("Unknown key.", nameof(data));
                }

                int modifiers = input.GetProperty("modifiers").GetInt32();
                if ((modifiers & ~15) != 0)
                {
                    throw new ArgumentException("Unknown modifiers.", nameof(data));
                }

                value = new UiKeyInput(key, input.GetProperty("down").GetBoolean(), input.GetProperty("repeat").GetBoolean(), (UiModifiers)modifiers);
            }
            else
            {
                float x = input.GetProperty("x").GetSingle();
                float y = input.GetProperty("y").GetSingle();
                if (!float.IsFinite(x) || !float.IsFinite(y))
                {
                    throw new ArgumentException("Nonfinite pointer.", nameof(data));
                }

                var position = new Vector2(x, y);
                if (kind == "wheel")
                {
                    float dx = input.GetProperty("dx").GetSingle();
                    float dy = input.GetProperty("dy").GetSingle();
                    if (!float.IsFinite(dx) || !float.IsFinite(dy))
                    {
                        throw new ArgumentException("Nonfinite wheel.", nameof(data));
                    }

                    value = new UiWheelInput(position, new(dx, dy));
                }
                else if (kind == "pointer"
                    && Enum.TryParse(input.GetProperty("phase").GetString(), out UiPointerPhase phase) && Enum.IsDefined(phase)
                    && Enum.TryParse(input.GetProperty("device").GetString(), out UiPointerDevice device) && Enum.IsDefined(device)
                    && input.GetProperty("id").GetInt64() is >= 0 and var pointerId)
                {
                    value = new UiPointerInput(pointerId, phase, position) { Device = device };
                }
                else
                {
                    throw new ArgumentException("Unknown input.", nameof(data));
                }
            }

            session._example.Dispatch(value);
        }

        await session.RenderAsync(width, height);
        return playground.Snapshot(session._example);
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
        if (_sessions.Count != 0)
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

        await RenderAsync(width, height);
        DrawingExampleState state = _example.Snapshot;
        return JsonSerializer.Serialize(new BrowserState(state.Position.X, state.Position.Y, state.Color.R, state.Color.G, state.Color.B, state.Revision, _frames, _example.IsTimed, _example.IsPlaying, _example.Caption), BrowserJsonContext.Default.BrowserState);
    }

    private async Task RenderAsync(int width, int height)
    {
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
        // Renderer2D owns a display-linear/sRGB attachment contract. Keep its target
        // on the GPU, then encode once into the browser's unorm canvas attachment.
        // Finish all asynchronous preparation before acquiring the turn-local canvas image.
        using PreparedDraw2D prepared = await _renderer!.PrepareAsync(_example.Record(), new RenderTarget2D
        {
            View = _targetView!,
            PixelScale = scale,
            LoadOp = AttachmentLoadOp.Clear,
            ClearColor = (_playground?.Light ?? _key.Contains("#look-", StringComparison.Ordinal))
                ? new SRgba<float>(1, 1, 1, 1)
                : new SRgba<float>(0.05f, 0.07f, 0.1f, 1),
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
