using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Wgpu;
using Lumyte.UI;
using Lumyte.UI.Automation;
using Lumyte.UI.SampleSupport;

namespace Lumyte.Maps.Sample;

internal static class StrokeMethodBenchmark
{
    internal static async Task RunAsync(IUiAutomationHost host, Func<MapCamera> camera, string directory, CancellationToken cancellationToken)
    {
        float panStep = float.Parse(Environment.GetEnvironmentVariable("LUMYTE_STROKE_PAN_STEP") ?? "2", CultureInfo.InvariantCulture);
        if (!float.IsFinite(panStep) || panStep <= 0 || panStep > 64)
        {
            throw new InvalidOperationException("The comparison pan step must be in (0,64] logical pixels.");
        }

        Directory.CreateDirectory(directory);
        var inputs = new List<object>();
        var snapshots = new List<DrawList2D>();
        Vector2 logicalSize = await host.RunOnUiThreadAsync(surface => surface.RootElement.Size, cancellationToken);
        MapCamera before = await host.RunOnUiThreadAsync(_ => camera(), cancellationToken);
        bool moved = false, allConsumed = true;
        await using (IUiAutomationInputLease lease = await host.AcquireInputAsync(cancellationToken))
        {
            snapshots.Add(await CaptureAsync());
            await DispatchAsync(UiPointerPhase.Down, Vector2.Zero);
            for (int step = 1; step <= 12; step++)
            {
                float offset = step <= 6 ? step * panStep : (12 - step) * panStep;
                await DispatchAsync(UiPointerPhase.Move, new(offset, offset * 0.5f));
                snapshots.Add(await CaptureAsync());
                await Task.Delay(TimeSpan.FromMilliseconds(1000.0 / 60), cancellationToken);
            }

            await DispatchAsync(UiPointerPhase.Up, Vector2.Zero);

            async Task DispatchAsync(UiPointerPhase phase, Vector2 offset)
            {
                object sample = await host.RunOnUiThreadAsync(
                    surface =>
                {
                    Vector2 point = new Vector2(320, 240) + offset;
                    bool consumed = lease.Dispatch(surface, new UiPointerInput(lease.PointerId, phase, point));
                    MapCamera current = camera();
                    moved |= Math.Abs(before.Longitude - current.Longitude) > 0.000001 || Math.Abs(before.Latitude - current.Latitude) > 0.000001;
                    allConsumed &= consumed;
                    return new { phase = phase.ToString(), x = point.X, y = point.Y, consumed, camera = current };
                },
                    cancellationToken);
                inputs.Add(sample);
            }

            async Task<DrawList2D> CaptureAsync() => await host.RunOnUiThreadAsync(
                surface =>
            {
                surface.UpdateLayout();
                var canvas = new Canvas2D();
                canvas.Begin();
                surface.Record(canvas);
                return canvas.End();
            },
                cancellationToken);
        }

        MapCamera after = await host.RunOnUiThreadAsync(_ => camera(), cancellationToken);
        if (!moved || !allConsumed || Math.Abs(before.Longitude - after.Longitude) > 0.000001 || Math.Abs(before.Latitude - after.Latitude) > 0.000001)
        {
            throw new InvalidOperationException("The comparison input sequence did not restore the camera.");
        }

        await File.WriteAllTextAsync(Path.Combine(directory, "inputs.json"), JsonSerializer.Serialize(new { before, after, moved, allConsumed, panStep, inputs }, new JsonSerializerOptions { WriteIndented = true }), cancellationToken);
        var frames = new List<(string Phase, DrawList2D Source)>();
        frames.AddRange(Enumerable.Repeat(("warmup", snapshots[0]), 15));
        frames.AddRange(Enumerable.Repeat(("static", snapshots[0]), 8));
        frames.AddRange(snapshots.Skip(1).Select(source => ("pan", source)));
        frames.AddRange(Enumerable.Repeat(("settle", snapshots[^1]), 8));
        const float Scale = 1.5f;
        uint width = (uint)(logicalSize.X * Scale), height = (uint)(logicalSize.Y * Scale);
        var target = new DrawingTargetInfo2D { PixelScale = Scale, Description = new() { Width = width, Height = height, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource } };
        var references = new Dictionary<DrawList2D, byte[]>(ReferenceEqualityComparer.Instance);
        string? previous = Environment.GetEnvironmentVariable("LUMYTE_WGPU_GPU_TIMINGS");
        var results = new List<object>();
        bool pixelsValid = true;
        try
        {
            Environment.SetEnvironmentVariable("LUMYTE_WGPU_GPU_TIMINGS", Path.Combine(directory, "startup.jsonl"));
            using var device = WgpuDevice.Create();
            StrokeRenderingMethod2D[] methods = Enum.GetValues<StrokeRenderingMethod2D>();
            string? selected = Environment.GetEnvironmentVariable("LUMYTE_STROKE_METHOD");
            if (selected is not null)
            {
                methods = [Enum.Parse<StrokeRenderingMethod2D>(selected)];
            }

            string? allRegionsOption = Environment.GetEnvironmentVariable("LUMYTE_STROKE_ALL_REGIONS");
            int run = 0;
            foreach (StrokeRenderingMethod2D method in methods.Concat(methods.Reverse()))
            {
                int round = run++ / methods.Length;
                string timingPath = Path.Combine(directory, method + "-" + round + ".jsonl");
                File.WriteAllText(timingPath, string.Empty);
                Environment.SetEnvironmentVariable("LUMYTE_WGPU_GPU_TIMINGS", timingPath);
                using var renderer = new StrokeMethodRenderer2D(device, target, method, partition: Environment.GetEnvironmentVariable("LUMYTE_STROKE_REGIONS") != "0", retainPlacements: Environment.GetEnvironmentVariable("LUMYTE_STROKE_PLACEMENTS") != "0", allRegions: allRegionsOption is null ? null : allRegionsOption != "0", tuning: Environment.GetEnvironmentVariable("LUMYTE_STROKE_TUNING") != "0");
                Environment.SetEnvironmentVariable("LUMYTE_WGPU_GPU_TIMINGS", Path.Combine(directory, method + "-" + round + "-prewarm.jsonl"));
                long prewarmStarted = Stopwatch.GetTimestamp();
                int prewarmFrames = 0;
                do
                {
                    await renderer.RenderFrameAsync(snapshots[prewarmFrames % snapshots.Count], cancellationToken, capturePixels: false);
                    prewarmFrames++;
                }
                while (prewarmFrames < snapshots.Count * 2 || Stopwatch.GetElapsedTime(prewarmStarted).TotalSeconds < 5);

                double prewarmMilliseconds = Stopwatch.GetElapsedTime(prewarmStarted).TotalMilliseconds;
                Environment.SetEnvironmentVariable("LUMYTE_WGPU_GPU_TIMINGS", timingPath);
                var measured = new List<(string Phase, StrokeMethodFrameResult2D Frame, DrawList2D Source)>();
                foreach ((string phase, DrawList2D source) in frames)
                {
                    StrokeMethodFrameResult2D frame = await renderer.RenderFrameAsync(source, cancellationToken, capturePixels: false);
                    measured.Add((phase, frame, source));
                    Console.WriteLine($"stroke-method {method}/{phase}: prepare={frame.PrepareMilliseconds:F2} ms, frame={frame.FrameMilliseconds:F2} ms, upload={frame.UploadBytes}, allocated={frame.AllocatedBytes}, strips={frame.Strips}, atlases={frame.AtlasPages}");
                }

                var timings = File.ReadLines(timingPath).Select(line =>
                {
                    using var row = JsonDocument.Parse(line);
                    return new
                    {
                        Total = row.RootElement.GetProperty("totalMilliseconds").GetDouble(),
                        Compute = row.RootElement.GetProperty("computeMilliseconds").GetDouble(),
                        Render = row.RootElement.GetProperty("renderMilliseconds").GetDouble(),
                        ComputePasses = row.RootElement.GetProperty("targets").EnumerateArray().Count(target => target.GetProperty("kind").GetString() == "compute"),
                    };
                }).ToArray();
                double[] gpu = timings.Select(timing => timing.Total).ToArray();
                if (gpu.Length != measured.Count)
                {
                    throw new InvalidOperationException($"GPU timing count mismatch: {method}: {gpu.Length}/{measured.Count}");
                }

                if (method == StrokeRenderingMethod2D.ComputeTiles && timings.Any(timing => timing.Compute <= 0 || timing.ComputePasses == 0))
                {
                    throw new InvalidOperationException("Compute work is missing from GPU timestamp capture.");
                }

                Environment.SetEnvironmentVariable("LUMYTE_WGPU_GPU_TIMINGS", Path.Combine(directory, method + "-" + round + "-validation.jsonl"));
                if (references.Count == 0)
                {
                    using var baseline = new StrokeMethodRenderer2D(device, target, StrokeRenderingMethod2D.CpuTriangles, partition: false, tuning: false);
                    foreach (DrawList2D source in snapshots)
                    {
                        references.Add(source, (await baseline.RenderFrameAsync(source, cancellationToken)).Pixels);
                    }
                }

                var validation = new Dictionary<DrawList2D, (object Quality, string Hash)>(ReferenceEqualityComparer.Instance);
                for (int index = 0; index < snapshots.Count; index++)
                {
                    DrawList2D source = snapshots[index];
                    StrokeMethodFrameResult2D frame = await renderer.RenderFrameAsync(source, cancellationToken);
                    byte[] reference = references[source];

                    object quality = Quality(reference, frame.Pixels, out bool valid);
                    pixelsValid &= valid;
                    validation.Add(source, (quality, Convert.ToHexString(SHA256.HashData(frame.Pixels))));
                    if (round == 0 && (index == 0 || index == 6))
                    {
                        string image = method + (index == 0 ? "-static.png" : "-pan.png");
                        await File.WriteAllBytesAsync(Path.Combine(directory, image), UiSampleScreenshot.Encode(width, height, frame.Pixels), cancellationToken);
                    }
                }

                object[] data = measured.Select((sample, index) => (object)new
                {
                    phase = sample.Phase,
                    sample.Frame.PrepareMilliseconds,
                    sample.Frame.RecordSubmitWaitMilliseconds,
                    sample.Frame.FrameMilliseconds,
                    sample.Frame.ReadbackMilliseconds,
                    sample.Frame.UploadBytes,
                    sample.Frame.AllocatedBytes,
                    sample.Frame.Shapes,
                    sample.Frame.Primitives,
                    sample.Frame.Strips,
                    sample.Frame.AtlasPages,
                    sample.Frame.Preparation,
                    sample.Frame.CommonPrepareMilliseconds,
                    sample.Frame.RecordMilliseconds,
                    sample.Frame.SubmitWaitMilliseconds,
                    gpuMilliseconds = gpu[index],
                    computeMilliseconds = timings[index].Compute,
                    renderMilliseconds = timings[index].Render,
                    computePasses = timings[index].ComputePasses,
                    quality = validation[sample.Source].Quality,
                    hash = validation[sample.Source].Hash,
                }).ToArray();
                results.Add(new
                {
                    method = method.ToString(),
                    round,
                    allRegions = renderer.RetainsAllRegions,
                    prewarmFrames,
                    prewarmMilliseconds,
                    frames = data,
                    phases = new[] { "static", "pan", "settle" }.Select(phase => new
                    {
                        phase,
                        prepare = Summary(measured.Where(sample => sample.Phase == phase).Select(sample => sample.Frame.PrepareMilliseconds)),
                        frame = Summary(measured.Where(sample => sample.Phase == phase).Select(sample => sample.Frame.FrameMilliseconds)),
                        gpu = Summary(measured.Select((sample, index) => (sample.Phase, Time: gpu[index])).Where(sample => sample.Phase == phase).Select(sample => sample.Time)),
                        compute = Summary(measured.Select((sample, index) => (sample.Phase, Time: timings[index].Compute)).Where(sample => sample.Phase == phase).Select(sample => sample.Time)),
                    }).ToArray(),
                });
                bool regionPartition = Environment.GetEnvironmentVariable("LUMYTE_STROKE_REGIONS") != "0";
                await File.WriteAllTextAsync(Path.Combine(directory, "results.json"), JsonSerializer.Serialize(new { width, height, scale = Scale, panStep, validationOutsideTiming = true, regionPartition, retainedPlacements = Environment.GetEnvironmentVariable("LUMYTE_STROKE_PLACEMENTS") != "0", allRegions = allRegionsOption, tuning = Environment.GetEnvironmentVariable("LUMYTE_STROKE_TUNING") != "0", results }, new JsonSerializerOptions { WriteIndented = true }), cancellationToken);
            }

            if (!pixelsValid)
            {
                throw new InvalidOperationException("Stroke-method pixel comparison exceeded the declared tolerance; see results.json.");
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable("LUMYTE_WGPU_GPU_TIMINGS", previous);
        }
    }

    private static object Quality(byte[] reference, byte[] actual, out bool valid)
    {
        int differingPixels = 0;
        double maxLinearError = 0;
        for (int offset = 0; offset < reference.Length; offset += 4)
        {
            bool different = false;
            for (int channel = 0; channel < 4; channel++)
            {
                different |= reference[offset + channel] != actual[offset + channel];
                double error = channel == 3 ? Math.Abs(reference[offset + channel] - actual[offset + channel]) / 255.0
                    : Math.Abs(Decode(reference[offset + channel]) - Decode(actual[offset + channel]));
                maxLinearError = Math.Max(maxLinearError, error);
            }

            differingPixels += different ? 1 : 0;
        }

        valid = maxLinearError <= (1.0 / 16) + 0.008;
        return new { differingPixels, maxLinearError, withinOneSample = valid };

        static double Decode(byte value)
        {
            double v = value / 255.0;
            return v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        }
    }

    private static object Summary(IEnumerable<double> source)
    {
        double[] values = source.Order().ToArray();
        return new { count = values.Length, mean = values.Average(), p50 = values[(values.Length - 1) / 2], p95 = values[(int)((values.Length - 1) * 0.95)], p99 = values[(int)((values.Length - 1) * 0.99)], max = values[^1], overBudget = values.Count(value => value > 1000.0 / 60) };
    }
}
