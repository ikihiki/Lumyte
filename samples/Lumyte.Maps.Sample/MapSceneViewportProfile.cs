using System.Diagnostics;
using System.Text.Json;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Direct3D12;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.Pipelines;
using Lumyte.Graphics.Text;
using Lumyte.Graphics.Wgpu;
using Lumyte.UI.Automation;
using Lumyte.UI.SampleSupport;

namespace Lumyte.Maps.Sample;

/// <summary>Runs the real map through scene-owned viewports and the standard shared pipeline session.</summary>
internal static class MapSceneViewportProfile
{
    internal static async Task RunAsync(IUiAutomationHost host, MapSession map, string directory, CancellationToken token)
    {
        string? mode = Environment.GetEnvironmentVariable("LUMYTE_MAP_TEXT_RENDERER");
        string? quadMode = Environment.GetEnvironmentVariable("LUMYTE_GLYPH_QUAD_MODE");
        string? fallbackMode = Environment.GetEnvironmentVariable("LUMYTE_GLYPH_FALLBACK_MODE");
        string? coverageMode = Environment.GetEnvironmentVariable("LUMYTE_SCANLINE_COVERAGE_CACHE_BYTES");
        bool compareCoverage = coverageMode == "Compare";
        bool compareQuads = quadMode == "Compare";
        bool compareFallback = fallbackMode == "Compare";
        if (mode != "Compare" && !compareQuads && !compareFallback && !compareCoverage)
        {
            await RunSingleAsync(host, map, directory, token);
            return;
        }

        string? gpuPath = Environment.GetEnvironmentVariable("LUMYTE_DIRECT3D12_GPU_TIMINGS");
        string? glyphPath = Environment.GetEnvironmentVariable("LUMYTE_GLYPH_DIAGNOSTICS");
        string? scanlinePath = Environment.GetEnvironmentVariable("LUMYTE_SCANLINE_PREP_DIAGNOSTICS");
        string? coveragePath = Environment.GetEnvironmentVariable("LUMYTE_SCANLINE_CACHE_DIAGNOSTICS");
        string? rasterization = Environment.GetEnvironmentVariable("LUMYTE_SCENE_RASTERIZATION");
        try
        {
            foreach (string selected in compareCoverage ? new[] { "CoverageOff", "CoverageOn" } : compareFallback ? new[] { "Standard", "Builder" } : compareQuads ? new[] { "Reference", "Lightweight" } : new[] { "Vector", "Mtsdf" })
            {
                string output = Path.Combine(directory, selected);
                Directory.CreateDirectory(output);
                Environment.SetEnvironmentVariable("LUMYTE_MAP_TEXT_RENDERER", compareCoverage ? "Mtsdf" : compareQuads || compareFallback ? mode == "Coverage" ? "Coverage" : "Mtsdf" : selected);
                Environment.SetEnvironmentVariable("LUMYTE_GLYPH_QUAD_MODE", compareCoverage ? "Lightweight" : compareQuads && !compareFallback ? selected : quadMode);
                Environment.SetEnvironmentVariable("LUMYTE_GLYPH_FALLBACK_MODE", compareCoverage ? "Builder" : compareFallback ? selected : fallbackMode);
                Environment.SetEnvironmentVariable("LUMYTE_DIRECT3D12_GPU_TIMINGS", Path.Combine(output, "gpu.jsonl"));
                Environment.SetEnvironmentVariable("LUMYTE_GLYPH_DIAGNOSTICS", compareCoverage ? null : Path.Combine(output, "glyph.jsonl"));
                Environment.SetEnvironmentVariable("LUMYTE_SCANLINE_PREP_DIAGNOSTICS", compareCoverage ? null : compareFallback ? Path.Combine(output, "initial-scanline.jsonl") : scanlinePath);
                if (compareCoverage)
                {
                    Environment.SetEnvironmentVariable("LUMYTE_SCENE_RASTERIZATION", "GpuScanline");
                    Environment.SetEnvironmentVariable("LUMYTE_SCANLINE_COVERAGE_CACHE_BYTES", selected == "CoverageOff" ? "0" : "67108864");
                    Environment.SetEnvironmentVariable("LUMYTE_SCANLINE_CACHE_DIAGNOSTICS", Path.Combine(output, "coverage-cache.jsonl"));
                }

                Console.WriteLine(compareCoverage ? $"scene-viewport: coverage cache {selected}" : $"scene-viewport: text renderer {selected}");
                await RunSingleAsync(host, map, compareCoverage ? Path.Combine(output, "frames") : output, token, compareFallback && !compareCoverage);
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable("LUMYTE_MAP_TEXT_RENDERER", mode);
            Environment.SetEnvironmentVariable("LUMYTE_GLYPH_QUAD_MODE", quadMode);
            Environment.SetEnvironmentVariable("LUMYTE_GLYPH_FALLBACK_MODE", fallbackMode);
            Environment.SetEnvironmentVariable("LUMYTE_DIRECT3D12_GPU_TIMINGS", gpuPath);
            Environment.SetEnvironmentVariable("LUMYTE_GLYPH_DIAGNOSTICS", glyphPath);
            Environment.SetEnvironmentVariable("LUMYTE_SCANLINE_PREP_DIAGNOSTICS", scanlinePath);
            Environment.SetEnvironmentVariable("LUMYTE_SCANLINE_COVERAGE_CACHE_BYTES", coverageMode);
            Environment.SetEnvironmentVariable("LUMYTE_SCANLINE_CACHE_DIAGNOSTICS", coveragePath);
            Environment.SetEnvironmentVariable("LUMYTE_SCENE_RASTERIZATION", rasterization);
        }
    }

    internal static async Task SaveImageAsync(IGraphicDevice device, IGraphicsTexture texture, string directory)
    {
        uint width = texture.Width;
        uint height = texture.Height;
        uint alignment = device.GetTextureCopyLayout(texture.Format).BytesPerRowAlignment;
        uint pitch = (((width * 4) + alignment - 1) / alignment) * alignment;
        using IGraphicsBuffer<byte> readback = device.CreateBuffer<byte>(new() { Count = pitch * height, Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback });
        using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
        commands.Barrier(new TextureBarrierDesc { Texture = texture, Range = new(0, 1, 0, 1), BeforeState = TextureState.ColorAttachment, AfterState = TextureState.CopySource, Before = new(PipelineStage.ColorOutput, ResourceAccess.ColorWrite), After = new(PipelineStage.Copy, ResourceAccess.CopyRead) });
        commands.CopyTextureToBuffer(new() { Texture = texture, Width = width, Height = height }, new() { Buffer = readback.SliceElements(0, readback.Count), BytesPerRow = pitch, RowsPerImage = height });
        commands.Barrier(new BufferBarrierDesc<byte> { Buffer = readback.SliceElements(0, readback.Count), Before = new(PipelineStage.Copy, ResourceAccess.CopyWrite), After = new(PipelineStage.Host, ResourceAccess.HostRead) });
        commands.Finish();
        using IGraphicsSubmission submission = device.Queue.Submit([commands]);
        await submission.WaitAsync();
        await readback.MapAsync();
        byte[] padded = new byte[readback.Count];
        readback.CopyTo(padded);
        readback.Unmap();
        byte[] pixels = new byte[width * height * 4];
        for (int row = 0; row < height; row++)
        {
            padded.AsSpan((int)(row * pitch), (int)(width * 4)).CopyTo(pixels.AsSpan((int)(row * width * 4)));
        }

        await File.WriteAllBytesAsync(Path.Combine(directory, "final.png"), UiSampleScreenshot.Encode(width, height, pixels));
    }

    private static async Task RunSingleAsync(IUiAutomationHost host, MapSession map, string directory, CancellationToken token, bool initialScanlineDiagnostics = false)
    {
        Directory.CreateDirectory(directory);
        string backend = Environment.GetEnvironmentVariable("LUMYTE_FILL_BACKEND") ?? "Direct3D12";
        using IDisposable deviceOwner = backend == "Direct3D12" ? Direct3D12Device.Create(new()) : WgpuDevice.Create();
        var device = (IGraphicDevice)deviceOwner;
        await using var text = new TextDrawingContext2D(device, new() { UseDistanceFields = Environment.GetEnvironmentVariable("LUMYTE_MAP_TEXT_RENDERER") != "Vector" });
        using var drawing = new MapDrawingScene2D(map, 512L * 1024 * 1024) { TextContext = Environment.GetEnvironmentVariable("LUMYTE_MAP_TEXT_RENDERER") == "Vector" ? null : text, TextPhysicalScale = 1.5f };
        await host.RunOnUiThreadAsync(
            _ =>
        {
            drawing.Update();
            return true;
        },
            token);
        MapCamera original = await host.RunOnUiThreadAsync(_ => map.Camera, token);
        TextureDesc description = new() { Width = (uint)(drawing.ViewportSize.X * 1.5f), Height = (uint)(drawing.ViewportSize.Y * 1.5f), Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource };
        using IGraphicsTexture texture = device.CreateTexture(description);
        using var resources = new DrawingPipelineResources2D(device);
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new() { MaxResidentBytes = 2L * 1024 * 1024 * 1024 });
        bool scanline = Environment.GetEnvironmentVariable("LUMYTE_SCENE_RASTERIZATION") != "Standard";
        bool glyphOnly = Environment.GetEnvironmentVariable("LUMYTE_GLYPH_PROFILE_ONLY") == "1";
        using DrawingRenderer2D renderer = MapTextRendering.Builder(scanline).Build(session);
        var definition = new SceneDefinition(renderer, resources);
        var frames = new List<object>();
        bool initialized = false;
        foreach (string phase in new[] { "initial", "warmup", "static", "pan", "away", "return", "pan-repeat", "zoom", "zoom-settled", "restored" })
        {
            MapSceneProfileEvents.Log.Phase(phase);
            if (initialScanlineDiagnostics && phase != "initial")
            {
                Environment.SetEnvironmentVariable("LUMYTE_SCANLINE_PREP_DIAGNOSTICS", null);
            }

            if (phase == "zoom-settled")
            {
                long deadline = Stopwatch.GetTimestamp();
                while (true)
                {
                    await text.AdvanceAsync(token);
                    bool ready = await host.RunOnUiThreadAsync(
                        _ =>
                    {
                        map.Advance();
                        drawing.Update();
                        return map.ReadyVisibleTiles == map.VisibleTiles.Count && map.ReadyVisibleTiles > 0 && drawing.PendingMapPreparations == 0 && drawing.IsMapPresentationReady && drawing.PendingTextLabels == 0;
                    },
                        token);
                    if (ready)
                    {
                        break;
                    }

                    if (Stopwatch.GetElapsedTime(deadline) > TimeSpan.FromSeconds(30))
                    {
                        throw new TimeoutException("Zoomed map tiles, presentation and text assets did not become ready.");
                    }

                    await Task.Delay(20, token);
                }
            }

            int count = phase == "warmup" ? 4096 : phase == "initial" ? 1 : phase == "zoom" ? 12 : 60;
            if (phase == "static" && int.TryParse(Environment.GetEnvironmentVariable("LUMYTE_SCENE_PROFILE_STATIC_FRAMES"), out int staticFrames) && staticFrames is > 0 and <= 6000)
            {
                count = staticFrames;
            }

            if (phase == "zoom" && int.TryParse(Environment.GetEnvironmentVariable("LUMYTE_SCENE_PROFILE_ZOOM_FRAMES"), out int zoomFrames) && zoomFrames is > 0 and <= 6000)
            {
                count = zoomFrames;
            }

            long previousGenerations = -1;
            long previousMapPreparations = -1;
            int quiet = 0;
            for (int index = 0; index < count; index++)
            {
                MapSceneProfileEvents.Log.FrameBegin(phase, index);
                long started = Stopwatch.GetTimestamp();
                await text.AdvanceAsync(token);
                double textAdvanceMilliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                (DrawingSceneReadLease2D Read, double Cpu, int Ready, int Desired, int Labels) input = await host.RunOnUiThreadAsync(
                    _ =>
                {
                    if (phase is "pan" or "pan-repeat")
                    {
                        map.SetCamera(original);
                        map.Pan(new(index * 2, index));
                    }
                    else if (phase == "away")
                    {
                        map.SetCamera(original);
                        map.Pan(new(960, 0));
                    }
                    else if (phase == "zoom")
                    {
                        map.SetCamera(original with { Zoom = original.Zoom - ((index + 1) / (double)count) });
                    }
                    else if (phase is "return" or "restored")
                    {
                        map.SetCamera(original);
                    }

                    long cpu = Stopwatch.GetTimestamp();
                    map.Advance();
                    drawing.Update();
                    if (glyphOnly)
                    {
                        DrawingNodeId2D[] excluded;
                        using (DrawingSceneReadLease2D read = drawing.Scene.Borrow())
                        {
                            excluded = ((IDrawingSceneSource2D)read).Entries.Where(entry => entry.Visible && !drawing.LabelNodes.Contains(entry.Node)).Select(entry => entry.Node).ToArray();
                        }

                        foreach (DrawingNodeId2D node in excluded)
                        {
                            drawing.Scene.SetVisible(node, false);
                        }
                    }

                    return (drawing.Scene.Borrow(), Stopwatch.GetElapsedTime(cpu).TotalMilliseconds, map.ReadyVisibleTiles, map.VisibleTiles.Count, map.LastRecordedLabels);
                },
                    token);
                double draw;
                int visible;
                int registered;
                using (input.Read)
                {
                    IReadOnlyList<DrawingSceneEntry2D> entries = ((IDrawingSceneSource2D)input.Read).Entries;
                    visible = entries.Count(entry => entry.Visible);
                    registered = entries.Count;
                    var target = new DrawingTarget2D { Description = description, Image = new(texture, initialized ? TextureState.ColorAttachment : TextureState.Undefined, initialized ? new(PipelineStage.ColorOutput, ResourceAccess.ColorWrite) : default), PixelScale = 1.5f, LoadOp = AttachmentLoadOp.Clear };
                    MapSceneProfileEvents.Log.RenderBegin(phase, index);
                    long gpu = Stopwatch.GetTimestamp();
                    await session.ExecuteAsync(definition, (input.Read, target), token);
                    draw = Stopwatch.GetElapsedTime(gpu).TotalMilliseconds;
                    MapSceneProfileEvents.Log.RenderEnd(phase, index);
                }

                initialized = true;
                frames.Add(new { phase, index, textAdvanceMilliseconds, cpuMilliseconds = input.Cpu, renderMilliseconds = draw, wallMilliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds, completedTimestamp = Stopwatch.GetTimestamp(), input.Ready, input.Desired, input.Labels, visible, registered, drawing.ContentBuilds, drawing.LabelContentBuilds, drawing.LabelPlacementReuses, drawing.RetainedLabels, drawing.PendingTextLabels, drawing.IsMapPresentationReady, drawing.MapPreparationBuilds, drawing.MapPreparationMilliseconds, drawing.PendingMapPreparations, MapPreparationError = drawing.MapPreparationError?.Message, glyphs = text.Statistics, drawing.RetainedTiles, drawing.RetainedCpuBytes, drawing.Evictions, drawing.Scene.ViewportQueryVisits });
                MapSceneProfileEvents.Log.FrameEnd(phase, index);
                if (phase == "warmup")
                {
                    TextDrawingStatistics2D glyphs = text.Statistics;
                    quiet = glyphs.PendingBlocks == 0 && drawing.PendingMapPreparations == 0 && drawing.IsMapPresentationReady && drawing.PendingTextLabels == 0 && glyphs.Generations == previousGenerations && drawing.MapPreparationBuilds == previousMapPreparations ? quiet + 1 : 0;
                    previousGenerations = glyphs.Generations;
                    previousMapPreparations = drawing.MapPreparationBuilds;
                    if (glyphs.PendingBlocks > 0 || drawing.PendingMapPreparations > 0 || !drawing.IsMapPresentationReady || drawing.PendingTextLabels > 0)
                    {
                        await Task.Delay(10, token);
                    }

                    if (quiet >= 12)
                    {
                        break;
                    }
                }
            }

            Console.WriteLine($"scene-viewport: {phase}; tiles={drawing.RetainedTiles}, builds={drawing.ContentBuilds}, cpu={drawing.RetainedCpuBytes}, mapPending={drawing.PendingMapPreparations}, mapBuilds={drawing.MapPreparationBuilds}");
            await SaveAsync();
        }

        MapSceneProfileEvents.Log.Phase("complete");
        await SaveImageAsync(device, texture, directory);
        await SaveAsync();

        Task SaveAsync() => File.WriteAllTextAsync(Path.Combine(directory, "results.json"), JsonSerializer.Serialize(new { backend, scanlineTileSize = Environment.GetEnvironmentVariable("LUMYTE_SCANLINE_TILE_SIZE"), textRenderer = Environment.GetEnvironmentVariable("LUMYTE_MAP_TEXT_RENDERER") ?? "Mtsdf", glyphQuadMode = Environment.GetEnvironmentVariable("LUMYTE_GLYPH_QUAD_MODE") ?? "Lightweight", glyphFallbackMode = Environment.GetEnvironmentVariable("LUMYTE_GLYPH_FALLBACK_MODE") ?? "Builder", glyphOnly, rasterization = scanline ? "GpuScanline" : "Standard", renderer = "DrawingPipelineBuilder2D components + Scene viewport + GraphicsPipelineSession", scope = "map CPU synchronization and offscreen GPU completion; excludes presentation", width = description.Width, height = description.Height, frames }, new JsonSerializerOptions { WriteIndented = true }), token);
    }

    private sealed class SceneDefinition(DrawingRenderer2D renderer, DrawingPipelineResources2D resources) : IGraphicsPipelineDefinition<(DrawingSceneReadLease2D Scene, DrawingTarget2D Target)>
    {
        public void AppendTo(GraphicsPipelineBuilder builder, (DrawingSceneReadLease2D Scene, DrawingTarget2D Target) input, CancellationToken cancellationToken = default)
            => renderer.AppendTo(builder, input.Scene, input.Target, resources, cancellationToken);
    }
}
