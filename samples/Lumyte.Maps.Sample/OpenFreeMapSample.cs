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
        bool keepOpen = args.Contains("--keep-open", StringComparer.Ordinal);
        bool compact = args.Contains("--compact", StringComparer.Ordinal);
        bool desktop = args.Contains("desktop", StringComparer.Ordinal);
        bool verify = args.Contains("--verify", StringComparer.Ordinal) || !desktop;
        bool sceneViewport = args.Contains("--scene-viewport", StringComparer.Ordinal);
        string? font = null;
        string? screenshot = null;
        string? benchmark = null;
        string? profileInput = null;
        string? drawingComparison = null;
        string? navigationCheck = null;
        string? fillComparison = null;
        string? detailComparison = null;
        string? contentProfile = null;
        string? virtualProfile = null;
        string? sceneProfile = null;
        long drawingCpuBytes = 64 * 1024 * 1024;
        MapDetail detail = MapDetail.Base;
        StrokeRenderingMethod2D? strokeMethod = null;
        FillMethod2D? fillMethod = null;
        for (int index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "desktop" or "headless" or "--openfreemap" or "--verify" or "--compact" or "--offscreen" or "--keep-open" or "--scene-viewport":
                    break;
                case "--font" when index + 1 < args.Length:
                    font = args[++index];
                    break;
                case "--screenshot" when index + 1 < args.Length:
                    screenshot = args[++index];
                    break;
                case "--gpu-benchmark" when index + 1 < args.Length:
                    benchmark = args[++index];
                    break;
                case "--profile-input" when index + 1 < args.Length:
                    profileInput = args[++index];
                    break;
                case "--navigation-check" when index + 1 < args.Length:
                    navigationCheck = args[++index];
                    break;
                case "--fill-map-comparison" when index + 1 < args.Length:
                    fillComparison = args[++index];
                    break;
                case "--detail-comparison" when index + 1 < args.Length:
                    detailComparison = args[++index];
                    break;
                case "--virtual-scroll-profile" when index + 1 < args.Length:
                    virtualProfile = args[++index];
                    break;
                case "--scene-viewport-profile" when index + 1 < args.Length:
                    sceneProfile = args[++index];
                    break;
                case "--drawing-content-profile" when index + 1 < args.Length:
                    contentProfile = args[++index];
                    break;
                case "--drawing-cpu-bytes" when index + 1 < args.Length:
                    drawingCpuBytes = long.Parse(args[++index], CultureInfo.InvariantCulture);
                    break;
                case "--map-detail" when index + 1 < args.Length:
                    detail = Enum.Parse<MapDetail>(args[++index], ignoreCase: true);
                    if (!Enum.IsDefined(detail))
                    {
                        throw new ArgumentException("Unknown map detail.");
                    }

                    break;
                case "--stroke-method" when index + 1 < args.Length:
                    strokeMethod = Enum.Parse<StrokeRenderingMethod2D>(args[++index], ignoreCase: true);
                    if (!Enum.IsDefined(strokeMethod.Value))
                    {
                        throw new ArgumentException("Unknown stroke rendering method.");
                    }

                    break;
                case "--fill-method" when index + 1 < args.Length:
                    fillMethod = Enum.Parse<FillMethod2D>(args[++index], ignoreCase: true);
                    if (!Enum.IsDefined(fillMethod.Value))
                    {
                        throw new ArgumentException("Unknown fill rendering method.");
                    }

                    break;
                case "--drawing-comparison" when index + 1 < args.Length:
                    drawingComparison = args[++index];
                    break;
                default:
                    throw new ArgumentException("Use desktop|headless --openfreemap --font <font.ttf> [--map-detail Base|Geometry|Labels|Dense|MapLibre] [--detail-comparison <directory>] [--verify] [--screenshot <output.png>] [--keep-open] [--stroke-method <method> | --fill-method <method>] [--navigation-check <directory>] [--profile-input <output.json>] [--gpu-benchmark <directory>] [--drawing-comparison <directory>] [--fill-map-comparison <directory>].");
            }
        }

        if ((strokeMethod is not null || fillMethod is not null || keepOpen) && !desktop)
        {
            throw new ArgumentException("--stroke-method, --fill-method and --keep-open require desktop.");
        }

        if (strokeMethod is not null && fillMethod is not null)
        {
            throw new ArgumentException("Choose --fill-method or --stroke-method; fill previews use GpuPatches for strokes.");
        }

        if (virtualProfile is not null)
        {
            if (!desktop || fillMethod != FillMethod2D.GpuScanline)
            {
                throw new ArgumentException("--virtual-scroll-profile requires desktop --fill-method GpuScanline.");
            }

            // Wgpu must request timestamp features at device creation, before a phase starts capture.
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(virtualProfile))!);
            Environment.SetEnvironmentVariable("LUMYTE_WGPU_GPU_TIMINGS", Path.GetFullPath(virtualProfile) + ".startup.gpu.jsonl");
        }

        verify |= screenshot is not null || benchmark is not null || profileInput is not null || drawingComparison is not null || navigationCheck is not null || fillComparison is not null || detailComparison is not null || contentProfile is not null || virtualProfile is not null || sceneProfile is not null;
        offscreen |= benchmark is not null || drawingComparison is not null || fillComparison is not null || detailComparison is not null;
        if (offscreen && screenshot is null && benchmark is null && drawingComparison is null && fillComparison is null && detailComparison is null)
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

        bool rich = detail != MapDetail.Base || detailComparison is not null;
        string schema = rich ? MapTileSchemaIds.OpenMapTilesCartography : MvtDecoder.OpenMapTilesSchemaId;
        var labels = new OnlineLabelCatalog(engine, family, schema)
        {
            UseTileLabels = sceneViewport,
            PrepareTileLabelsEarly = sceneViewport && detail == MapDetail.MapLibre && Environment.GetEnvironmentVariable("LUMYTE_MAP_COMPOSITE_LABELS") == "1",
        };
        string? profileCatalog = sceneProfile is not null ? Environment.GetEnvironmentVariable("LUMYTE_MAP_PROFILE_CATALOG") : null;
        if (profileCatalog is not null && File.Exists(profileCatalog))
        {
            labels.LoadFrozen(profileCatalog);
        }

        var profile = new MapTileLoadProfile(rich ? "openfreemap-cartography-v1" : "openfreemap-tokyo-v1", maxDecodedBytes: (rich ? 256 : 32) * 1024 * 1024, maxReservationBytesPerTile: (rich ? 272 : 40) * 1024 * 1024);
        var policy = new HttpMvtPolicy(scope, "public", maxEntries: 75, maxResidentBytes: 128 * 1024 * 1024, maxInFlight: 4, freshness: TimeSpan.FromHours(1));
        var registration = new HttpMvtRegistration("openfreemap-tokyo", scope.AbsolutePath, profile, policy, endpoints, rich ? MvtSchema.OpenMapTilesCartography : MvtSchema.OpenMapTilesBaseGeometry);
        await using var source = new HttpMvtSource(registration);
        UiApplicationBuilder builder = UiApplication.CreateBuilder();
        if (desktop)
        {
            if (fillMethod is { } fill)
            {
                Lumyte.UI.Application.UiHostPresenter.PreviewFactory = device => new FillMethodDesktopPreview(device, fill);
            }
            else if (strokeMethod is { } method)
            {
                Lumyte.UI.Application.UiHostPresenter.PreviewFactory = device => new StrokeMethodDesktopPreview(device, method);
            }

            builder.UseDesktop(new() { Title = $"Lumyte — OpenFreeMap / Tokyo — {(fillMethod is { } selectedFill ? $"Fill: {selectedFill} / Stroke: GpuPatches" : strokeMethod?.ToString() ?? "Default")} — drag to pan, wheel to zoom", ClientSize = compact ? new(640, 480) : new(1024, 768) });
        }
        else
        {
            builder.UseHeadless(new() { ClientSize = compact ? new(640, 480) : new(1024, 768) });
        }

        builder.Services.AddMemoryManagement();
        builder.Services.AddSingleton(registration.Mvt);
        builder.Services.AddSingleton(source);
        builder.Services.AddSingleton(labels);
        builder.Services.AddResources(resources => resources.UseSource<HttpMvtSource>().AddSourcePipeline<MapTileContent, OnlineMapResourceStage>());
        var initialized = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        OnlineContent? content = null;
        if (sceneViewport)
        {
            if (!desktop || fillMethod is not null || strokeMethod is not null)
            {
                throw new ArgumentException("--scene-viewport requires desktop and the standard renderer, without --fill-method or --stroke-method.");
            }
        }

        builder.UseContent(services => content = new OnlineContent(services.GetRequiredService<ResourceManager>(), registration, endpoints.Keys.ToArray(), text, initialized, labels, detail, rich, drawingCpuBytes, fillMethod == FillMethod2D.GpuScanline && Environment.GetEnvironmentVariable("LUMYTE_PROGRESSIVE_DRAWING") != "0", sceneProfile is not null || sceneViewport));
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
                using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(detailComparison is not null ? 20 : sceneProfile is not null ? 5 : benchmark is null && profileInput is null && drawingComparison is null && fillComparison is null ? 2 : 10));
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
                if (sceneProfile is not null)
                {
                    bool compareCoverage = Environment.GetEnvironmentVariable("LUMYTE_SCANLINE_COVERAGE_CACHE_BYTES") == "Compare";
                    bool compareQuads = Environment.GetEnvironmentVariable("LUMYTE_GLYPH_QUAD_MODE") == "Compare";
                    bool compareFallback = Environment.GetEnvironmentVariable("LUMYTE_GLYPH_FALLBACK_MODE") == "Compare";
                    if (Environment.GetEnvironmentVariable("LUMYTE_MAP_TEXT_RENDERER") == "Compare" || compareQuads || compareFallback || compareCoverage || profileCatalog is not null)
                    {
                        labels.Freeze();
                        await WaitForTilesAsync();
                        if (profileCatalog is not null && !File.Exists(profileCatalog))
                        {
                            labels.SaveFrozen(profileCatalog);
                        }

                        Directory.CreateDirectory(sceneProfile);
                        string fingerprint = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(await File.ReadAllBytesAsync(font, deadline.Token)));
                        string fixture = JsonSerializer.Serialize(
                            new
                            {
                                dataset = scope.AbsoluteUri,
                                font = Path.GetFileName(font),
                                fontSha256 = fingerprint,
                                family,
                                detail,
                                labels.PreparedNames,
                                frozenCatalog = true,
                                catalogNamesSha256 = labels.FrozenFingerprint(),
                                catalogFingerprintFormat = "SHA256 of UTF-8 JSON [{Layer,Name}], sorted ordinal by Layer then Name",
                                modeOrder = compareCoverage ? new[] { "CoverageOff", "CoverageOn" } : compareFallback ? new[] { "Standard", "Builder" } : compareQuads ? new[] { "Reference", "Lightweight" } : Environment.GetEnvironmentVariable("LUMYTE_MAP_TEXT_RENDERER") == "Compare" ? new[] { "Vector", "Mtsdf" } : new[] { Environment.GetEnvironmentVariable("LUMYTE_MAP_TEXT_RENDERER") ?? "Mtsdf" },
                                coverageBytesByMode = compareCoverage ? new Dictionary<string, long> { ["CoverageOff"] = 0, ["CoverageOn"] = 64L * 1024 * 1024 } : null,
                                sessionResidentBytes = 2L * 1024 * 1024 * 1024,
                                textRenderer = compareCoverage ? "Mtsdf" : null,
                                glyphQuadMode = compareCoverage ? "Lightweight" : null,
                                glyphFallbackMode = compareCoverage ? "Builder" : null,
                            },
                            new JsonSerializerOptions { WriteIndented = true });
                        await File.WriteAllTextAsync(Path.Combine(sceneProfile, "fixture.json"), fixture, deadline.Token);
                    }

                    await MapSceneViewportProfile.RunAsync(ready.Context.Automation, ready.Map, sceneProfile, deadline.Token);
                }

                if (virtualProfile is not null)
                {
                    await MapVirtualScrollProfile.RunAsync(ready.Context.Automation, ready.Map, virtualProfile, deadline.Token);
                }

                if (contentProfile is not null)
                {
                    await MapDrawingContentProfile.RunAsync(ready.Context.Automation, ready.Map, contentProfile, deadline.Token);
                }

                if (navigationCheck is not null)
                {
                    Func<Task>? waitForDrawing = sceneViewport
                        ? () => ready.Diagnostics.WaitForGlyphsSettledAsync(deadline.Token)
                        : fillMethod == FillMethod2D.GpuScanline ? () => FillMethodDesktopPreview.WaitForSettledAsync(deadline.Token) : null;
                    await MapNavigationCheck.RunAsync(ready.Context.Automation, ready.Map, page, WaitForTilesAsync, navigationCheck, deadline.Token, waitForDrawing, ready.Diagnostics);
                }

                if (profileInput is not null)
                {
                    if (sceneViewport)
                    {
                        await ready.Diagnostics.WaitForGlyphsSettledAsync(deadline.Token);
                    }

                    await MapInputProfile.RunAsync(ready.Context.Automation, () => ready.Map.Camera, profileInput, deadline.Token);
                }

                if (benchmark is not null)
                {
                    await MapGpuBenchmark.RunAsync(ready.Context.Automation, benchmark, deadline.Token);
                }

                if (drawingComparison is not null)
                {
                    await StrokeMethodBenchmark.RunAsync(ready.Context.Automation, () => ready.Map.Camera, drawingComparison, deadline.Token);
                }

                if (fillComparison is not null)
                {
                    await FillMethodBenchmark.RunMapAsync(ready.Context.Automation, WaitForTilesAsync, fillComparison);
                }

                if (detailComparison is not null)
                {
                    await MapDetailBenchmark.RunAsync(ready.Context.Automation, ready.Map, ready.SetDetail, WaitForTilesAsync, labels, detailComparison, deadline.Token);
                }

                if (screenshot is not null)
                {
                    if (desktop && fillMethod == FillMethod2D.GpuScanline)
                    {
                        await FillMethodDesktopPreview.WaitForSettledAsync(deadline.Token);
                        Console.WriteLine($"fill-preview settled: {FillMethodDesktopPreview.IsSettled}");
                    }
                    else if (desktop && sceneViewport)
                    {
                        await ready.Diagnostics.WaitForGlyphsSettledAsync(deadline.Token);
                    }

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

                if (labels.PrepareTileLabelsEarly)
                {
                    Console.WriteLine(labels.TileLabelStatistics);
                }

                Console.WriteLine($"Decoded OpenFreeMap layers: {labels.ObservedLayers}");
                await app.Dispatcher.InvokeAsync(
                    () =>
                    {
                        string drawing = sceneViewport ? ready.Diagnostics.TileDiagnostics()
                            : $"labels={ready.Map.LastRecordedLabels}; names={labels.PreparedNames}; drawingContents={ready.Map.ReadyDrawingContents}; drawingCpuBytes={ready.Map.RetainedDrawingCpuBytes}; drawingBuilds={ready.Map.PendingDrawingBuilds}; drawingError={ready.Map.DrawingBuildError?.Message}";
                        Console.WriteLine($"OpenFreeMap live tiles ready: {ready.Map.ReadyVisibleTiles}/{ready.Map.VisibleTiles.Count}; pan and wheel verified; camera={ready.Map.Camera}; {drawing}; {(desktop ? "desktop GPU" : offscreen ? "wgpu offscreen GPU, no presentation" : "headless record-only")}.");
                    },
                    deadline.Token);
                if (!keepOpen)
                {
                    await app.StopAsync();
                }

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
            if (desktop && (fillMethod is not null || strokeMethod is not null))
            {
                Lumyte.UI.Application.UiHostPresenter.PreviewFactory = null;
            }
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
        private readonly OnlineLabelCatalog _labels;
        private readonly bool _rich;
        private readonly bool _sceneRendering;
        private bool _stopping;

        internal OnlineContent(ResourceManager resources, HttpMvtRegistration registration, MapTileId[] tiles, ParleyTextLayoutProvider text, TaskCompletionSource initialized, OnlineLabelCatalog labels, MapDetail detail, bool rich, long drawingCpuBytes, bool deferTileDrawing = false, bool sceneRendering = false)
        {
            _text = text;
            _initialized = initialized;
            _sceneRendering = sceneRendering;

            (_labels, Detail, _rich) = (labels, detail, rich);
            var options = new MapSessionOptions
            {
                VirtualizeDrawingContent = (!sceneRendering || labels.UseTileLabels) && Environment.GetEnvironmentVariable("LUMYTE_VIRTUAL_SCROLL") != "0",
                DeferUnpreparedTileDrawing = !sceneRendering && deferTileDrawing,
                SelectVisibleTiles = true,
                MaxResidentTiles = 75,
                MaxPendingTiles = 75,
                MaxPrefetchTiles = labels.UseTileLabels ? 16 : 8,
                MaxRetainedDrawingCpuBytes = sceneRendering ? 0 : drawingCpuBytes,
                MaxResidentCpuBytes = rich ? 2L * 1024 * 1024 * 1024 : 512 * 1024 * 1024,
                MaxRecordingCpuBytes = rich ? 2L * 1024 * 1024 * 1024 : 512 * 1024 * 1024,
                MaxLabelCandidates = 65536,
                MaxLabels = 512,
            };
            Map = new(resources, new OnlineTileSet(registration), labels.Style(detail), options, tiles);
            Map.SetCamera(new(139.7671, 35.6812, 14));
        }

        public MapSession Map { get; }

        public UiApplicationWindowContext? Context { get; private set; }

        public MapDetail Detail { get; private set; }

        public bool IsStopped => Map.IsStopped;

        internal MapSceneDiagnostics Diagnostics { get; } = new();

        public bool IsReady()
        {
            if (Map.Failures.Count > 0 || Map.MaintenanceFailure is not null)
            {
                throw new InvalidOperationException($"Live tile load failed: {string.Join("; ", Map.Failures)}", Map.MaintenanceFailure);
            }

            return Context is not null && Map.VisibleTiles.Count > 0 && Map.ReadyVisibleTiles == Map.VisibleTiles.Count && Map.InFlightTiles == 0 && _labels.PendingNames == 0;
        }

        public async ValueTask InitializeAsync(UiApplicationWindowContext context, CancellationToken cancellationToken)
        {
            Context = context;
            string[] captions = ["基本", "建物・緑地", "地名・道路名・POI", "高密度ラベル", "MapLibre"];
            Lumyte.UI.Compose.Definitions.Grid controls = Grid(columns: Enumerable.Repeat(new UiGridTrack(1, true), captions.Length).ToArray(), with: [Grid.Cell(row: 1)]);
            var buttons = new List<Lumyte.UI.Compose.Definitions.Widget>();
            foreach (MapDetail mode in Enum.GetValues<MapDetail>())
            {
                buttons.Add(Button(onClick: () => SetDetail(mode), testId: $"detail-{mode}", with: [Grid.Cell(column: (int)mode)])[Panel()[Rectangle(fill: new SRgba<float>(0.90f, 0.92f, 0.93f, 1)), Text(value: captions[(int)mode], layoutProvider: _text)]]);
            }

            controls.Children.Initialize(buttons.ToArray());

            bool tiled = _labels.UseTileLabels && Diagnostics.Variant != "ChromeOnly";
            var view = new MapView
            {
                Session = Map,
                Rendering = tiled ? MapRenderingMode.Tiled : _sceneRendering ? MapRenderingMode.External : MapRenderingMode.Canvas,
                TileLayer = tiled
                    ? new()
                    {
                        Viewport = Detail == MapDetail.MapLibre
                            ? new()
                            {
                                MaxRegionsPerFrame = 2,
                                CompositeInitialLabels = _labels.PrepareTileLabelsEarly,
                                SeparateInitialLabels = Environment.GetEnvironmentVariable("LUMYTE_MAP_SEPARATE_LABELS") == "1",
                                MaxConcurrentBuilds = Environment.GetEnvironmentVariable("LUMYTE_MAP_PARALLEL_PREPARATION") == "1" ? 2 : 1,
                                PreviewGeometry = Environment.GetEnvironmentVariable("LUMYTE_MAP_GEOMETRY_PREVIEW") == "1"
                                    ? layer => layer.SourceLayer is "water" or "landcover" or "park" or "landuse"
                                    : null,
                            }
                            : new(),
                        CreatePipeline = () => MapTextRendering.Builder(),
                        FrameCompleted = Diagnostics.Record,
                    }
                    : null,
                ClipToBounds = true,
                TestId = "map",
            };
            if (tiled && Diagnostics.Variant == "MapOnly")
            {
                await context.View.SetInitialRootAsync(
                    Grid(rows: new UiGridTrack[] { new(28), new(_rich ? 32 : 0), new(1, true), new(28) })[SizedBox(with: [Grid.Cell(row: 2)])[view]],
                    cancellationToken);
                _initialized.TrySetResult();
                return;
            }

            Lumyte.UI.Compose.Definitions.Grid root = Grid(rows: new UiGridTrack[] { new(28), new(_rich ? 32 : 0), new(1, true), new(28) })[
                Text(value: _rich ? "TOKYO | Drag to pan • Wheel to zoom | 表示密度をボタンで切り替え" : "TOKYO  |  Drag to pan • Wheel to zoom  |  Bounded demo, zoom 12–14; no place labels", layoutProvider: _text, with: [Grid.Cell()]),
                controls,
                SizedBox(with: [Grid.Cell(row: 2)])[view],
                Text(value: "OpenFreeMap | © OpenMapTiles | © OpenStreetMap contributors — openstreetmap.org/copyright", layoutProvider: _text, with: [Grid.Cell(row: 3)])];
            Lumyte.UI.Compose.Definitions.Panel screen = Panel()[Rectangle(fill: new SRgba<float>(0.98f, 0.98f, 0.97f, 1)), root];
            await context.View.SetInitialRootAsync(screen, cancellationToken);
            _initialized.TrySetResult();
        }

        public void Advance()
        {
            Map.Advance();
            if (!_stopping && _labels.Advance() && Detail is MapDetail.Labels or MapDetail.Dense or MapDetail.MapLibre)
            {
                Map.SetStyle(_labels.Style(Detail));
            }
        }

        public void SetDetail(MapDetail detail)
        {
            Detail = detail;
            Map.SetStyle(_labels.Style(detail));
            Console.WriteLine(_labels.UseTileLabels ? $"map-detail: {detail}, tile-local labels" : $"map-detail: {detail}, prepared names={_labels.PreparedNames}, pending={_labels.PendingNames}");
        }

        public void BeginStop()
        {
            _stopping = true;
            Map.BeginStop();
        }

        public async ValueTask RetireAsync()
        {
            await _labels.RetireAsync();
            await Map.DisposeAsync();
        }

        public ValueTask ReleaseAsync() => ValueTask.CompletedTask;

        public ValueTask RebuildGraphicsAsync(UiApplicationWindowContext context) => ValueTask.CompletedTask;
    }

    private sealed class OnlineTileSet(HttpMvtRegistration registration) : MapTileSet("openfreemap-tokyo", registration.Policy.Scope.AbsolutePath, registration.Mvt.Schema == MvtSchema.OpenMapTilesCartography ? MapTileSchemaIds.OpenMapTilesCartography : MvtDecoder.OpenMapTilesSchemaId, 12, 14, "© OpenMapTiles; © OpenStreetMap contributors", registration.Mvt.Profile)
    {
        public override ResourceKey<MapTileContent> GetKey(MapTileId id) => registration.GetKey(id);
    }
}
