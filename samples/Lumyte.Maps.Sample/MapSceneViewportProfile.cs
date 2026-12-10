using System.Diagnostics;
using System.Text.Json;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Direct3D12;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.Pipelines;
using Lumyte.Graphics.Wgpu;
using Lumyte.UI.Automation;
using Lumyte.UI.SampleSupport;

namespace Lumyte.Maps.Sample;

/// <summary>Runs the real map through scene-owned viewports and the standard shared pipeline session.</summary>
internal static class MapSceneViewportProfile
{
    internal static async Task RunAsync(IUiAutomationHost host, MapSession map, string directory, CancellationToken token)
    {
        Directory.CreateDirectory(directory);
        string backend = Environment.GetEnvironmentVariable("LUMYTE_FILL_BACKEND") ?? "Direct3D12";
        using IDisposable deviceOwner = backend == "Direct3D12" ? Direct3D12Device.Create(new()) : WgpuDevice.Create();
        var device = (IGraphicDevice)deviceOwner;
        using var drawing = new MapDrawingScene2D(map, 512L * 1024 * 1024);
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
        DrawingRasterization2D rasterization = Environment.GetEnvironmentVariable("LUMYTE_SCENE_RASTERIZATION") == "Standard" ? DrawingRasterization2D.Standard : DrawingRasterization2D.GpuScanline;
        using DrawingRenderer2D renderer = new StandardDrawingPipelineBuilder2D { Rasterization = rasterization }.Build(session);
        var definition = new SceneDefinition(renderer, resources);
        var frames = new List<object>();
        bool initialized = false;
        foreach (string phase in new[] { "initial", "static", "pan", "away", "return", "zoom", "zoom-settled", "restored" })
        {
            if (phase == "zoom-settled")
            {
                long deadline = Stopwatch.GetTimestamp();
                while (!await host.RunOnUiThreadAsync(
                    _ =>
                {
                    map.Advance();
                    return map.ReadyVisibleTiles == map.VisibleTiles.Count && map.ReadyVisibleTiles > 0;
                },
                    token))
                {
                    if (Stopwatch.GetElapsedTime(deadline) > TimeSpan.FromSeconds(30))
                    {
                        throw new TimeoutException("Zoomed map tiles did not become ready.");
                    }

                    await Task.Delay(20, token);
                }
            }

            int count = phase == "initial" ? 1 : phase == "zoom" ? 12 : 60;
            for (int index = 0; index < count; index++)
            {
                long started = Stopwatch.GetTimestamp();
                (DrawingSceneReadLease2D Read, double Cpu, int Ready, int Desired, int Labels) input = await host.RunOnUiThreadAsync(
                    _ =>
                {
                    if (phase == "pan")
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
                        map.SetCamera(original with { Zoom = original.Zoom - ((index + 1) / 12.0) });
                    }
                    else if (phase is "return" or "restored")
                    {
                        map.SetCamera(original);
                    }

                    long cpu = Stopwatch.GetTimestamp();
                    map.Advance();
                    drawing.Update();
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
                    long gpu = Stopwatch.GetTimestamp();
                    await session.ExecuteAsync(definition, (input.Read, target), token);
                    draw = Stopwatch.GetElapsedTime(gpu).TotalMilliseconds;
                }

                initialized = true;
                frames.Add(new { phase, index, cpuMilliseconds = input.Cpu, renderMilliseconds = draw, wallMilliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds, input.Ready, input.Desired, input.Labels, visible, registered, drawing.ContentBuilds, drawing.RetainedTiles, drawing.RetainedCpuBytes, drawing.Evictions, drawing.Scene.ViewportQueryVisits });
            }

            Console.WriteLine($"scene-viewport: {phase}; tiles={drawing.RetainedTiles}, builds={drawing.ContentBuilds}, cpu={drawing.RetainedCpuBytes}");
            await SaveAsync();
        }

        await SaveImageAsync(device, texture, directory);
        await SaveAsync();

        Task SaveAsync() => File.WriteAllTextAsync(Path.Combine(directory, "results.json"), JsonSerializer.Serialize(new { backend, rasterization = rasterization.ToString(), renderer = "StandardDrawingPipelineBuilder2D + Scene viewport + GraphicsPipelineSession", scope = "map CPU synchronization and offscreen GPU completion; excludes presentation", width = description.Width, height = description.Height, frames }, new JsonSerializerOptions { WriteIndented = true }), token);
    }

    private static async Task SaveImageAsync(IGraphicDevice device, IGraphicsTexture texture, string directory)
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

    private sealed class SceneDefinition(DrawingRenderer2D renderer, DrawingPipelineResources2D resources) : IGraphicsPipelineDefinition<(DrawingSceneReadLease2D Scene, DrawingTarget2D Target)>
    {
        public void AppendTo(GraphicsPipelineBuilder builder, (DrawingSceneReadLease2D Scene, DrawingTarget2D Target) input, CancellationToken cancellationToken = default)
            => renderer.AppendTo(builder, input.Scene, input.Target, resources, cancellationToken);
    }
}
