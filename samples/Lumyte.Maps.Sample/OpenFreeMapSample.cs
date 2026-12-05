using System.Globalization;
using System.Net;
using System.Text.Json;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text.Parley;
using Lumyte.Graphics.Wgpu;
using Lumyte.Maps.Http;
using Lumyte.Maps.Mvt;
using Lumyte.Maps.UI;
using Lumyte.Mathematics.Colors;
using Lumyte.Memory.DependencyInjection;
using Lumyte.Resources;
using Lumyte.Resources.DependencyInjection;
using Lumyte.UI;
using Lumyte.UI.Application;
using Lumyte.UI.Application.Desktop;
using Lumyte.UI.Application.Headless;
using Lumyte.UI.Automation;
using Lumyte.UI.Media.Parley;
using Lumyte.UI.SampleSupport;
using Microsoft.Extensions.DependencyInjection;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Media.Compose;

namespace Lumyte.Maps.Sample;

/// <summary>Opt-in live OpenFreeMap sample; a finite Tokyo region, not an unlimited world provider.</summary>
internal static class OpenFreeMapSample
{
    internal static async Task RunAsync(string[] args)
    {
        bool offscreen = args.Contains("--offscreen", StringComparer.Ordinal);
        bool compact = args.Contains("--compact", StringComparer.Ordinal);
        bool desktop = args.Contains("desktop", StringComparer.Ordinal);
        bool verify = args.Contains("--verify", StringComparer.Ordinal) || !desktop;
        string? font = null;
        string? screenshot = null;
        for (int index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "desktop" or "headless" or "--openfreemap" or "--verify" or "--compact" or "--offscreen":
                    break;
                case "--font" when index + 1 < args.Length:
                    font = args[++index];
                    break;
                case "--screenshot" when index + 1 < args.Length:
                    screenshot = args[++index];
                    break;
                default:
                    throw new ArgumentException("Use desktop|headless --openfreemap --font <font.ttf> [--verify] [--screenshot <output.png>].");
            }
        }

        verify |= screenshot is not null;
        if (offscreen && screenshot is null)
        {
            throw new ArgumentException("--offscreen requires --screenshot <output.png>.");
        }

        if (font is null || (!desktop && !offscreen && screenshot is not null) || (desktop && offscreen))
        {
            throw new ArgumentException("An explicit font file is required; pixel capture requires desktop or headless --offscreen.");
        }

        using var engine = new ParleyTextEngine2D();
        using FileStream fontStream = File.OpenRead(font);
        string family = engine.AddFont(fontStream);
        var text = new ParleyTextLayoutProvider(engine, new() { FontFamily = family, FontSize = compact ? 10 : 14 });
        (Uri scope, string template) = await DiscoverAsync();
        var endpoints = new Dictionary<MapTileId, Uri>();
        for (int zoom = 12; zoom <= 14; zoom++)
        {
            int width = 1 << zoom;
            int centerX = (int)Math.Floor((139.7671 + 180) / 360 * width);
            double latitude = 35.6812 * Math.PI / 180;
            int centerY = (int)Math.Floor((1 - (Math.Asinh(Math.Tan(latitude)) / Math.PI)) / 2 * width);
            for (int x = centerX - 2; x <= centerX + 2; x++)
            {
                for (int y = centerY - 2; y <= centerY + 2; y++)
                {
                    string url = template.Replace("{z}", zoom.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
                        .Replace("{x}", x.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
                        .Replace("{y}", y.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);
                    endpoints.Add(new(zoom, x, y), new(url));
                }
            }
        }

        var profile = new MapTileLoadProfile("openfreemap-tokyo-v1", maxDecodedBytes: 32 * 1024 * 1024, maxReservationBytesPerTile: 40 * 1024 * 1024);
        var policy = new HttpMvtPolicy(scope, "public", maxEntries: 75, maxResidentBytes: 128 * 1024 * 1024, maxInFlight: 4, freshness: TimeSpan.FromHours(1));
        var registration = new HttpMvtRegistration("openfreemap-tokyo", scope.AbsolutePath, profile, policy, endpoints, MvtSchema.OpenMapTilesBaseGeometry);
        await using var source = new HttpMvtSource(registration);
        UiApplicationBuilder builder = UiApplication.CreateBuilder();
        if (desktop)
        {
            builder.UseDesktop(new() { Title = "Lumyte — OpenFreeMap / Tokyo — drag to pan, wheel to zoom", ClientSize = compact ? new(640, 480) : new(1024, 768) });
        }
        else
        {
            builder.UseHeadless(new() { ClientSize = compact ? new(640, 480) : new(1024, 768) });
        }

        builder.Services.AddMemoryManagement();
        builder.Services.AddSingleton(registration.Mvt);
        builder.Services.AddSingleton(source);
        builder.Services.AddResources(resources => resources.UseSource<HttpMvtSource>().AddSourcePipeline<MapTileContent, MvtResourceStage>());
        var initialized = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        OnlineContent? content = null;
        builder.UseContent(services => content = new OnlineContent(services.GetRequiredService<ResourceManager>(), registration, endpoints.Keys.ToArray(), text, initialized));
        await using UiApplication app = builder.Build();
        Task run = app.RunAsync();
        try
        {
            Task startup = await Task.WhenAny(run, initialized.Task).WaitAsync(TimeSpan.FromMinutes(2));
            await startup;
            if (!initialized.Task.IsCompletedSuccessfully)
            {
                throw new InvalidOperationException("The application ended before the live map initialized.");
            }

            if (verify)
            {
                using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
                await WaitForTilesAsync();
                OnlineContent ready = content!;
                var page = new UiAutomationPage(ready.Context!.Automation);
                MapCamera before = await app.Dispatcher.InvokeAsync(() => ready.Map.Camera, deadline.Token);
                await using (IUiAutomationInputLease lease = await ready.Context.Automation.AcquireInputAsync(deadline.Token))
                {
                    await ready.Context.Automation.RunOnUiThreadAsync(
                        surface =>
                    {
                        lease.Dispatch(surface, new UiWheelInput(new(500, 350), new(0, 40)));
                        if (Math.Abs(ready.Map.Camera.Zoom - before.Zoom + 0.25) > 0.000001)
                        {
                            throw new InvalidOperationException("Ordinary UI wheel input did not zoom the live map.");
                        }

                        lease.Dispatch(surface, new UiWheelInput(new(500, 350), new(0, -40)));
                        if (Math.Abs(ready.Map.Camera.Zoom - before.Zoom) > 0.000001)
                        {
                            throw new InvalidOperationException("Ordinary UI wheel input did not restore the live zoom.");
                        }

                        lease.Dispatch(surface, new UiPointerInput(lease.PointerId, UiPointerPhase.Down, new(500, 350)));
                        lease.Dispatch(surface, new UiPointerInput(lease.PointerId, UiPointerPhase.Move, new(540, 370)));
                        lease.Dispatch(surface, new UiPointerInput(lease.PointerId, UiPointerPhase.Up, new(540, 370)));
                        if (ready.Map.Camera.Longitude == before.Longitude)
                        {
                            throw new InvalidOperationException("Ordinary pointer drag did not pan the map.");
                        }

                        return true;
                    },
                        deadline.Token);
                }

                await WaitForTilesAsync();
                if (screenshot is not null)
                {
                    byte[] png;
                    if (offscreen)
                    {
                        using var device = WgpuDevice.Create();
                        Task<byte[]> capture = await ready.Context.Automation.RunOnUiThreadAsync(surface => CaptureOffscreenAsync(device, surface, deadline.Token), deadline.Token);
                        png = await capture;
                    }
                    else
                    {
                        png = await page.ScreenshotAsync(deadline.Token);
                    }

                    await File.WriteAllBytesAsync(screenshot, png, deadline.Token);
                }

                await app.Dispatcher.InvokeAsync(() => Console.WriteLine($"OpenFreeMap live tiles ready: {ready.Map.ReadyVisibleTiles}/{ready.Map.VisibleTiles.Count}; pan and wheel verified; camera={ready.Map.Camera}; {(desktop ? "desktop GPU" : offscreen ? "wgpu offscreen GPU, no presentation" : "headless record-only")}."), deadline.Token);
                await app.StopAsync();

                async Task WaitForTilesAsync()
                {
                    while (!await app.Dispatcher.InvokeAsync(() => content?.IsReady() == true, deadline.Token))
                    {
                        if (run.IsCompleted)
                        {
                            await run;
                            throw new InvalidOperationException("Application stopped before live tiles were ready.");
                        }

                        await Task.Delay(20, deadline.Token);
                    }
                }
            }

            await run;
        }
        finally
        {
            await app.StopAsync();
        }
    }

    private static async Task<byte[]> CaptureOffscreenAsync(IGraphicDevice device, UiSurface surface, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        surface.UpdateLayout();
        uint width = checked((uint)surface.RootElement.Size.X);
        uint height = checked((uint)surface.RootElement.Size.Y);
        var canvas = new Canvas2D();
        canvas.Begin();
        surface.Record(canvas);
        DrawList2D direct = canvas.End();
        using IGraphicsTexture target = device.CreateTexture(new() { Width = width, Height = height, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource });
        using IGraphicsTextureView view = target.CreateView();
        using var renderer = new Renderer2D(device, DrawingCommandRenderers2D.CreateDefault());
        var output = new RenderTarget2D { View = view, PixelScale = 1, LoadOp = AttachmentLoadOp.Clear, ClearColor = new(1, 1, 1, 1) };
        using PreparedDraw2D immediate = await renderer.PrepareAsync(direct, output);
        uint alignment = device.GetTextureCopyLayout(TextureFormat.Rgba8Srgb).BytesPerRowAlignment;
        uint pitch = (((width * 4) + alignment - 1) / alignment) * alignment;
        using IGraphicsBuffer<byte> readback = device.CreateBuffer<byte>(new() { Count = pitch * height, Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback });
        using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
        var color = new BarrierScope(PipelineStage.ColorOutput, ResourceAccess.ColorRead | ResourceAccess.ColorWrite);
        var copyRead = new BarrierScope(PipelineStage.Copy, ResourceAccess.CopyRead);
        var copyWrite = new BarrierScope(PipelineStage.Copy, ResourceAccess.CopyWrite);
        commands.Barrier(new TextureBarrierDesc { Texture = target, Range = new(0, 1, 0, 1), Before = default, After = color, BeforeState = TextureState.Undefined, AfterState = TextureState.ColorAttachment });
        immediate.Record(commands);
        commands.Barrier(new TextureBarrierDesc { Texture = target, Range = new(0, 1, 0, 1), Before = color, After = copyRead, BeforeState = TextureState.ColorAttachment, AfterState = TextureState.CopySource });
        commands.CopyTextureToBuffer(new() { Texture = target, Width = width, Height = height }, new() { Buffer = readback.SliceElements(0, readback.Count), BytesPerRow = pitch, RowsPerImage = height });
        commands.Barrier(new BufferBarrierDesc<byte> { Buffer = readback.SliceElements(0, readback.Count), Before = copyWrite, After = new(PipelineStage.Host, ResourceAccess.HostRead) });
        commands.Finish();
        using IGraphicsSubmission submission = device.Queue.Submit([commands]);
        await submission.WaitAsync();
        await readback.MapAsync();
        byte[] padded = new byte[readback.Count];
        readback.CopyTo(padded);
        readback.Unmap();
        commands.Dispose();
        byte[] pixels = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        {
            padded.AsSpan((int)(y * pitch), (int)(width * 4)).CopyTo(pixels.AsSpan((int)(y * width * 4)));
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (!pixels.Any(value => value != 0))
        {
            throw new InvalidOperationException("GPU readback is fully transparent; map display is not verified.");
        }

        return UiSampleScreenshot.Encode(width, height, pixels);
    }

    private static async Task<(Uri Scope, string Template)> DiscoverAsync()
    {
        using var handler = new SocketsHttpHandler { AllowAutoRedirect = false, AutomaticDecompression = DecompressionMethods.None, UseCookies = false, UseProxy = false, MaxResponseHeadersLength = 16, MaxResponseDrainSize = 0 };
        using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(20) };
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://tiles.openfreemap.org/planet");
        request.Headers.UserAgent.ParseAdd("Lumyte.Maps.Sample/1.0");
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        using HttpResponseMessage response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
        response.EnsureSuccessStatusCode();
        await using Stream stream = await response.Content.ReadAsStreamAsync(deadline.Token);
        byte[] bytes = new byte[65537];
        int length = 0;
        while (length < bytes.Length)
        {
            int read = await stream.ReadAsync(bytes.AsMemory(length), deadline.Token);
            if (read == 0)
            {
                break;
            }

            length += read;
        }

        if (length == bytes.Length)
        {
            throw new InvalidDataException("TileJSON exceeds 64 KiB.");
        }

        using var document = JsonDocument.Parse(bytes.AsMemory(0, length), new() { MaxDepth = 16 });
        string template = document.RootElement.GetProperty("tiles")[0].GetString() ?? throw new InvalidDataException("Missing tile URL.");
        const string Suffix = "{z}/{x}/{y}.pbf";
        if (!template.StartsWith("https://tiles.openfreemap.org/planet/", StringComparison.Ordinal) || !template.EndsWith(Suffix, StringComparison.Ordinal) || template.Length > 512)
        {
            throw new InvalidDataException("Unexpected OpenFreeMap tile endpoint.");
        }

        var scope = new Uri(template[..^Suffix.Length]);
        if (!scope.AbsolutePath.StartsWith("/planet/", StringComparison.Ordinal) || scope.AbsolutePath.Contains('{'))
        {
            throw new InvalidDataException("Tile scope must remain in the planet directory.");
        }

        _ = new HttpMvtPolicy(scope, "metadata-validation");
        Console.WriteLine($"OpenFreeMap dataset: {scope}; bounded Tokyo region, zooms 12–14, 75 registered endpoints; on-demand, no offline save.");
        return (scope, template);
    }

    private sealed class OnlineContent : IUiApplicationContent, IUiApplicationGraphicsContent
    {
        private readonly ParleyTextLayoutProvider _text;
        private readonly TaskCompletionSource _initialized;

        internal OnlineContent(ResourceManager resources, HttpMvtRegistration registration, MapTileId[] tiles, ParleyTextLayoutProvider text, TaskCompletionSource initialized)
        {
            _text = text;
            _initialized = initialized;

            // Keep the executable example to validated water fills and road strokes.
            // Dense building/transportation-area fills need separate renderer validation.
            var style = new MapStyle(MvtDecoder.OpenMapTilesSchemaId, "openfreemap-base-v1", new(0.95f, 0.94f, 0.90f, 1), [
                new("water", new(0.60f, 0.77f, 0.88f, 1)),
                new("transportation", new(0.72f, 0.68f, 0.62f, 1), new StrokeStyle2D { Width = 5 }),
                new("transportation", new(1, 0.99f, 0.94f, 1), new StrokeStyle2D { Width = 3 }),
            ]);
            Map = new(resources, new OnlineTileSet(registration), style, new MapSessionOptions { SelectVisibleTiles = true, MaxResidentTiles = 75, MaxPendingTiles = 75, MaxResidentCpuBytes = 512 * 1024 * 1024, MaxRecordingCpuBytes = 512 * 1024 * 1024 }, tiles);
            Map.SetCamera(new(139.7671, 35.6812, 14));
        }

        public MapSession Map { get; }

        public UiApplicationWindowContext? Context { get; private set; }

        public bool IsStopped => Map.IsStopped;

        public bool IsReady()
        {
            if (Map.Failures.Count > 0 || Map.MaintenanceFailure is not null)
            {
                throw new InvalidOperationException($"Live tile load failed: {string.Join("; ", Map.Failures)}", Map.MaintenanceFailure);
            }

            return Context is not null && Map.VisibleTiles.Count > 0 && Map.ReadyVisibleTiles == Map.VisibleTiles.Count && Map.InFlightTiles == 0;
        }

        public async ValueTask InitializeAsync(UiApplicationWindowContext context, CancellationToken cancellationToken)
        {
            Context = context;
            Lumyte.UI.Compose.Definitions.Grid root = Grid(rows: new UiGridTrack[] { new(28), new(1, true), new(28) })[
                Text(value: "TOKYO  |  Drag to pan • Wheel to zoom  |  Bounded demo, zoom 12–14; no place labels", layoutProvider: _text, with: [Grid.Cell()]),
                SizedBox(with: [Grid.Cell(row: 1)])[new MapView { Session = Map, ClipToBounds = true, TestId = "map" }],
                Text(value: "OpenFreeMap | © OpenMapTiles | © OpenStreetMap contributors — openstreetmap.org/copyright", layoutProvider: _text, with: [Grid.Cell(row: 2)])];
            Lumyte.UI.Compose.Definitions.Panel screen = Panel()[Rectangle(fill: new SRgba<float>(0.98f, 0.98f, 0.97f, 1)), root];
            await context.View.SetInitialRootAsync(screen, cancellationToken);
            _initialized.TrySetResult();
        }

        public void Advance() => Map.Advance();

        public void BeginStop() => Map.BeginStop();

        public ValueTask RetireAsync() => Map.DisposeAsync();

        public ValueTask ReleaseAsync() => ValueTask.CompletedTask;

        public ValueTask RebuildGraphicsAsync(UiApplicationWindowContext context) => ValueTask.CompletedTask;
    }

    private sealed class OnlineTileSet(HttpMvtRegistration registration) : MapTileSet("openfreemap-tokyo", registration.Policy.Scope.AbsolutePath, MvtDecoder.OpenMapTilesSchemaId, 12, 14, "© OpenMapTiles; © OpenStreetMap contributors", registration.Mvt.Profile)
    {
        public override ResourceKey<MapTileContent> GetKey(MapTileId id) => registration.GetKey(id);
    }
}
