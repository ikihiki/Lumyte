using System.Diagnostics;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Wgpu;
using Lumyte.UI.Automation;

namespace Lumyte.Maps.Sample;

// Explicit real-GPU diagnostic, never part of networked CI. Both routes use
// exactly the same immutable commands; every frame rerasterizes the geometry.
internal static class MapGpuBenchmark
{
    private const int Frames = 3;

    internal static async Task RunAsync(IUiAutomationHost automation, string directory, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(directory);
        string? previous = Environment.GetEnvironmentVariable("LUMYTE_WGPU_GPU_TIMINGS");
        string? reference = Environment.GetEnvironmentVariable("LUMYTE_MAPS_BENCHMARK_REFERENCE");
        using JsonDocument? baseline = reference is null ? null : JsonDocument.Parse(await File.ReadAllTextAsync(reference, cancellationToken));
        Environment.SetEnvironmentVariable("LUMYTE_WGPU_GPU_TIMINGS", Path.Combine(directory, "startup.jsonl"));
        try
        {
            using var device = WgpuDevice.Create();
            DrawList2D source = await automation.RunOnUiThreadAsync(
                surface =>
            {
                surface.UpdateLayout();
                var canvas = new Canvas2D();
                canvas.Begin();
                surface.Record(canvas);
                return canvas.End();
            },
                cancellationToken);
            Vector2 size = await automation.RunOnUiThreadAsync(surface => surface.RootElement.Size, cancellationToken);
            var results = new List<object>();
            foreach (string layer in new[] { "water", "roads", "all" })
            {
                foreach (string motion in new[] { "static", "pan" })
                {
                    string[] expected = new string[Frames];
                    if (baseline is not null)
                    {
                        JsonElement row = baseline.RootElement.GetProperty("results").EnumerateArray().Single(row => row.GetProperty("label").GetString() == $"{layer}-{motion}-linear");
                        expected = row.GetProperty("pixelHashes").EnumerateArray().Select(hash => hash.GetString()!).ToArray();
                        if (expected.Length != Frames)
                        {
                            throw new InvalidDataException("The reference must have the same frame count.");
                        }
                    }

                    foreach (bool indexed in baseline is null ? new[] { false, true } : new[] { true })
                    {
                        AppContext.SetSwitch("Lumyte.Drawing2D.DisableGeometryIndex", !indexed);
                        string label = $"{layer}-{motion}-{(indexed ? "indexed" : "linear")}";
                        string path = Path.Combine(directory, label + ".jsonl");
                        File.WriteAllText(path, string.Empty);
                        Environment.SetEnvironmentVariable("LUMYTE_WGPU_GPU_TIMINGS", path);
                        double[] frameWall = new double[Frames];
                        for (int frame = 0; frame < Frames; frame++)
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            DrawList2D drawing = SelectionCanvas.Select(source, layer, motion == "pan" ? new(frame * 0.5f, frame * 0.25f) : Vector2.Zero);
                            if (frame == 0 && motion == "static")
                            {
                                DrawingRecordCompilation2D geometry = DrawingRecordCompiler2D.Compile(drawing, new() { Description = new() { Width = (uint)size.X, Height = (uint)size.Y, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource }, PixelScale = 1 }, device.Caps);
                                var records = geometry.Pages.SelectMany(p => p.Records.Select(r => new { r.Kind, r.Mode, r.PayloadCount, r.DeviceBounds, index = (r.Mode & GeometryIndex2D.Indexed) != 0 ? p.Numeric[(int)r.PayloadOffset16 + 1] : default }));
                                await File.WriteAllTextAsync(Path.Combine(directory, label + "-geometry.json"), JsonSerializer.Serialize(records, new JsonSerializerOptions { IncludeFields = true }), cancellationToken);
                            }

                            long start = Stopwatch.GetTimestamp();
                            byte[] pixels = await RenderAsync(device, drawing, (uint)size.X, (uint)size.Y);
                            frameWall[frame] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                            string hash = Convert.ToHexString(SHA256.HashData(pixels));
                            if (!indexed)
                            {
                                expected[frame] = hash;
                            }
                            else if (expected[frame] != hash)
                            {
                                throw new InvalidOperationException($"Geometry-index pixel mismatch: {label}, frame {frame}.");
                            }
                        }

                        double[] gpu = File.ReadLines(path).Select(line =>
                        {
                            using var row = JsonDocument.Parse(line);
                            return row.RootElement.GetProperty("totalMilliseconds").GetDouble();
                        }).ToArray();
                        if (gpu.Length != Frames || gpu.Any(value => !double.IsFinite(value) || value <= 0))
                        {
                            throw new InvalidOperationException("Missing or invalid native GPU timing samples.");
                        }

                        results.Add(new { label, gpuMilliseconds = gpu, gpuMean = gpu.Average(), gpuMax = gpu.Max(), frameWallMilliseconds = frameWall, pixelHashes = expected });
                        Console.WriteLine($"{label}: GPU mean {gpu.Average():F3} ms, max {gpu.Max():F3} ms; {Frames} frames, pixels checked.");
                    }
                }
            }

            await File.WriteAllTextAsync(Path.Combine(directory, "results.json"), JsonSerializer.Serialize(new { width = size.X, height = size.Y, baselineReference = reference, results }, new JsonSerializerOptions { WriteIndented = true }), cancellationToken);
        }
        finally
        {
            AppContext.SetSwitch("Lumyte.Drawing2D.DisableGeometryIndex", false);
            Environment.SetEnvironmentVariable("LUMYTE_WGPU_GPU_TIMINGS", previous);
        }
    }

    private static async Task<byte[]> RenderAsync(IGraphicDevice device, DrawList2D drawing, uint width, uint height)
    {
        using IGraphicsTexture target = device.CreateTexture(new() { Width = width, Height = height, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource });
        using IGraphicsTextureView view = target.CreateView();
        using var renderer = new Renderer2D(device, DrawingCommandRenderers2D.CreateDefault());
        using PreparedDraw2D prepared = await renderer.PrepareAsync(drawing, new() { View = view, PixelScale = 1, LoadOp = AttachmentLoadOp.Clear, ClearColor = new(1, 1, 1, 1) });
        uint alignment = device.GetTextureCopyLayout(TextureFormat.Rgba8Srgb).BytesPerRowAlignment;
        uint pitch = (((width * 4) + alignment - 1) / alignment) * alignment;
        using IGraphicsBuffer<byte> readback = device.CreateBuffer<byte>(new() { Count = pitch * height, Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback });
        using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
        var color = new BarrierScope(PipelineStage.ColorOutput, ResourceAccess.ColorRead | ResourceAccess.ColorWrite);
        var copy = new BarrierScope(PipelineStage.Copy, ResourceAccess.CopyRead);
        commands.Barrier(new TextureBarrierDesc { Texture = target, Range = new(0, 1, 0, 1), Before = default, After = color, BeforeState = TextureState.Undefined, AfterState = TextureState.ColorAttachment });
        prepared.Record(commands);
        commands.Barrier(new TextureBarrierDesc { Texture = target, Range = new(0, 1, 0, 1), Before = color, After = copy, BeforeState = TextureState.ColorAttachment, AfterState = TextureState.CopySource });
        commands.CopyTextureToBuffer(new() { Texture = target, Width = width, Height = height }, new() { Buffer = readback.SliceElements(0, readback.Count), BytesPerRow = pitch, RowsPerImage = height });
        commands.Finish();
        using IGraphicsSubmission submission = device.Queue.Submit([commands]);
        await submission.WaitAsync();
        await readback.MapAsync();
        byte[] padded = new byte[readback.Count];
        readback.CopyTo(padded);
        readback.Unmap();
        byte[] pixels = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        {
            padded.AsSpan((int)(y * pitch), (int)(width * 4)).CopyTo(pixels.AsSpan((int)(y * width * 4)));
        }

        return pixels;
    }

    private sealed class SelectionCanvas : DrawingCanvas2D
    {
        internal static DrawList2D Select(DrawList2D source, string layer, Vector2 offset)
        {
            var canvas = new SelectionCanvas();
            canvas.Begin();
            foreach (DrawingCommand2D command in source.Commands)
            {
                bool geometry = command is FillPathCommand2D or StrokePathCommand2D;
                if ((layer == "water" && command is not FillPathCommand2D) || (layer == "roads" && command is not StrokePathCommand2D))
                {
                    continue;
                }

                canvas.AddCommand(geometry ? command with { State = command.State with { Transform = command.State.Transform * Matrix3x2.CreateTranslation(offset) } } : command);
            }

            return canvas.CompleteRecording();
        }
    }
}
