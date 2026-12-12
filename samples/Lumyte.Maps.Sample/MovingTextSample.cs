using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Text.Json;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Direct3D12;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.Pipelines;
using Lumyte.Graphics.Text;
using Lumyte.Graphics.Text.Parley;

namespace Lumyte.Maps.Sample;

/// <summary>Exercises retained text with deterministic motion and no map data.</summary>
internal static class MovingTextSample
{
    private const int Columns = 16;
    private const int Rows = 48;
    private const int Width = 1536;
    private const int Height = 1020;

    internal static async Task RunAsync(string fontPath, string outputDirectory, int labelCount, int movingFrames, bool variableSize, TextRenderingQuality2D quality)
    {
        if (labelCount is < 1 or > Columns * Rows || movingFrames is < 1 or > 3600)
        {
            throw new ArgumentOutOfRangeException(nameof(labelCount), "Use 1–768 labels and 1–3600 moving frames.");
        }

        string directory = Path.GetFullPath(outputDirectory);
        Directory.CreateDirectory(directory);
        string gpuPath = Path.Combine(directory, "gpu.jsonl");
        using (File.Create(gpuPath))
        {
        }

        Environment.SetEnvironmentVariable("LUMYTE_DIRECT3D12_GPU_TIMINGS", gpuPath);
        using var device = Direct3D12Device.Create(new());
        using var engine = new ParleyTextEngine2D();
        using FileStream font = File.OpenRead(fontPath);
        string family = engine.AddFont(font);
        var options = new ParleyTextOptions2D { FontFamily = family, FontSize = 12, Locale = "ja-JP", NormalizeForMtsdf = true };
        var ink = PaintGraph2D.Solid(new(0.08f, 0.17f, 0.28f, 1));
        var halo = new GlyphRunStyle2D { HaloWidth = 1.25f, Quality = quality };
        await using var text = new TextDrawingContext2D(device, new() { UseDistanceFields = true });
        using var scene = new DrawingScene2D();
        DrawingNodeId2D group = scene.AddGroup(scene.Root, 0);
        DrawingViewport2D viewport = scene.AddViewport(group, 0, new(0, 0, Width, Height));
        FixedSizeTextStyle2D? fixedStyle = variableSize ? null : engine.CreateFixedSizeStyle(text, options, ink, halo);
        VariableSizeTextStyle2D? variableStyle = variableSize ? engine.CreateVariableSizeStyle(text, options, ink, halo) : null;
        string[] labels = new string[labelCount];
        long preparation = Stopwatch.GetTimestamp();
        for (int index = 0; index < labelCount; index++)
        {
            string label = $"東京駅{index.ToString("D6", CultureInfo.InvariantCulture)}";
            labels[index] = label;
            if (variableStyle is null)
            {
                fixedStyle!.Prepare(label);
            }
            else
            {
                variableStyle.Prepare(label, options.FontSize);
            }
        }

        int distanceFieldCommands = 0;
        int glyphCount = 0;
        for (int index = 0; index < labelCount; index++)
        {
            string label = labels[index];
            PreparedText2D prepared = variableStyle is null
                ? await fixedStyle!.GetDrawingAsync(label)
                : await variableStyle.GetDrawingAsync(label, options.FontSize);
            DrawList2D drawing = prepared.Commands;
            glyphCount += drawing.Count / 2;
            if (drawing.Count == 0 || drawing.Commands.Any(command => command is not FillRectCommand2D { Paint.Root: DistanceFieldPaintNode2D })
                || DrawingBounds2D.ContentBounds(drawing) is not { Width: > 0, Height: > 0 } bounds)
            {
                throw new InvalidOperationException("Use a font that provides all sample glyphs as retained distance-field rectangles.");
            }

            distanceFieldCommands += drawing.Count;
            DrawingNodeId2D node = viewport.Insert(index, drawing, bounds);
            int slot = index * Columns * Rows / labelCount;
            viewport.SetWorldOffset(node, new(30 + (92 * (slot % Columns)), 36 + (20 * (slot / Columns))));
        }

        double preparationMilliseconds = Stopwatch.GetElapsedTime(preparation).TotalMilliseconds;
        var description = new TextureDesc { Width = Width, Height = Height, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource };
        using IGraphicsTexture texture = device.CreateTexture(description);
        using var resources = new DrawingPipelineResources2D(device);
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new() { MaxResidentBytes = 512L * 1024 * 1024 });
        using DrawingRenderer2D renderer = MapTextRendering.Builder().Build(session);
        var definition = new SceneDefinition(renderer, resources);
        var frames = new List<Frame>();
        bool initialized = false;
        using var process = Process.GetCurrentProcess();

        await RenderAsync("cold", 0);
        for (int index = 0; index < 24; index++)
        {
            SetMotion(index);
            await RenderAsync("warmup", index);
        }

        scene.SetTransform(group, Matrix3x2.Identity);
        for (int index = 0; index < 48; index++)
        {
            await RenderAsync("static", index);
        }

        process.Refresh();
        TimeSpan cpuStart = process.TotalProcessorTime;
        for (int index = 0; index < movingFrames; index++)
        {
            await RenderAsync("moving", index);
        }

        process.Refresh();
        double processCpuMilliseconds = (process.TotalProcessorTime - cpuStart).TotalMilliseconds;
        await MapSceneViewportProfile.SaveImageAsync(device, texture, directory);

        // Measure retrieval separately so it cannot alter frame or GPU timings.
        const int LookupPasses = 120;
        long lookupBytesBefore = GC.GetAllocatedBytesForCurrentThread();
        long lookupStart = Stopwatch.GetTimestamp();
        int lookupCommands = 0;
        for (int pass = 0; pass < LookupPasses; pass++)
        {
            foreach (string label in labels)
            {
                bool ready = variableStyle is null
                    ? fixedStyle!.TryGetDrawing(label, 1, out PreparedText2D drawing)
                    : variableStyle.TryGetDrawing(label, options.FontSize, 1, out drawing);
                if (!ready)
                {
                    throw new InvalidOperationException("A prepared label was not retained.");
                }

                lookupCommands += drawing.Commands.Count;
            }
        }

        double lookupMilliseconds = Stopwatch.GetElapsedTime(lookupStart).TotalMilliseconds;
        long lookupAllocatedBytes = GC.GetAllocatedBytesForCurrentThread() - lookupBytesBefore;
        int lookupCount = labelCount * LookupPasses;
        var result = new { Width, Height, labelCount, glyphCount, distanceFieldCommands, movingFrames, preparationMilliseconds, processCpuMilliseconds, variableSize, quality = quality.ToString(), lookupMilliseconds, lookupAllocatedBytes, lookupCount, lookupCommands, Stopwatch.Frequency, text.Statistics, frames };
        await File.WriteAllTextAsync(Path.Combine(directory, "results.json"), JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine(FormattableString.Invariant($"Moving text ({quality}, {text.Statistics.CoverageBlocks} coverage blocks): {labelCount} labels, {glyphCount} glyphs, {distanceFieldCommands} distance-field commands, CPU {processCpuMilliseconds / movingFrames:F2} ms/frame. {directory}"));

        void SetMotion(int index)
        {
            float phase = index * 0.083f;
            Vector2 center = new(Width / 2f, Height / 2f);
            Matrix3x2 transform = Matrix3x2.CreateRotation(0.014f * MathF.Sin(phase * 0.7f), center)
                * Matrix3x2.CreateTranslation(22 * MathF.Sin(phase), 12 * MathF.Cos(phase));
            scene.SetTransform(group, transform);
        }

        async Task RenderAsync(string phase, int index)
        {
            long started = Stopwatch.GetTimestamp();
            if (phase == "moving")
            {
                SetMotion(index);
            }

            using DrawingSceneReadLease2D read = scene.Borrow();
            double placementMilliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            var target = new DrawingTarget2D
            {
                Description = description,
                Image = new(texture, initialized ? TextureState.ColorAttachment : TextureState.Undefined, initialized ? new(PipelineStage.ColorOutput, ResourceAccess.ColorWrite) : default),
                PixelScale = 1,
                LoadOp = AttachmentLoadOp.Clear,
                ClearColor = new(0.92f, 0.95f, 0.98f, 1),
            };
            await session.ExecuteAsync(definition, (read, target));
            initialized = true;
            frames.Add(new(phase, index, started, Stopwatch.GetTimestamp(), placementMilliseconds, definition.AppendMilliseconds));
        }
    }

    private sealed record Frame(string Phase, int Index, long Started, long Completed, double PlacementMilliseconds, double AppendMilliseconds);

    private sealed class SceneDefinition(DrawingRenderer2D renderer, DrawingPipelineResources2D resources) : IGraphicsPipelineDefinition<(DrawingSceneReadLease2D Scene, DrawingTarget2D Target)>
    {
        internal double AppendMilliseconds { get; private set; }

        public void AppendTo(GraphicsPipelineBuilder builder, (DrawingSceneReadLease2D Scene, DrawingTarget2D Target) input, CancellationToken cancellationToken = default)
        {
            long started = Stopwatch.GetTimestamp();
            renderer.AppendTo(builder, input.Scene, input.Target, resources, cancellationToken);
            AppendMilliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        }
    }
}
