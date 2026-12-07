using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Direct3D12;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Wgpu;
using Lumyte.UI.SampleSupport;

namespace Lumyte.Maps.Sample;

internal static class ProgressiveFillBenchmark
{
    internal static async Task RunAsync(string directory, IReadOnlyList<(string Phase, DrawList2D Source)> sources, Vector2 size, string backend)
    {
        Directory.CreateDirectory(directory);
        if (Environment.GetEnvironmentVariable("LUMYTE_FILL_PROGRESSIVE_PROFILE") == "1")
        {
            await ProfileAsync(directory, sources, size, backend);
            return;
        }

        var target = new DrawingTargetInfo2D { PixelScale = 1.5f, Description = new() { Width = (uint)(size.X * 1.5f), Height = (uint)(size.Y * 1.5f), Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment } };
        using IDisposable owner = backend == "Direct3D12" ? Direct3D12Device.Create(new() { AdapterIndex = uint.Parse(Environment.GetEnvironmentVariable("LUMYTE_D3D12_ADAPTER_INDEX") ?? "0", System.Globalization.CultureInfo.InvariantCulture) }) : WgpuDevice.Create();
        var device = (IGraphicDevice)owner;
        var baselineFrames = new List<object>();
        byte[] expected;
        using (var baseline = new FillMethodRenderer2D(device, target, FillMethod2D.GpuScanline))
        {
            foreach ((string _, DrawList2D source) in sources)
            {
                await baseline.RenderAsync(source, capturePixels: false);
            }

            await baseline.RenderAsync(sources[0].Source, capturePixels: false);

            foreach ((string phase, DrawList2D source) in sources)
            {
                FillMethodFrame2D frame = await baseline.RenderAsync(source, capturePixels: false);
                baselineFrames.Add(new { phase, frame.PrepareMilliseconds, frame.RecordMilliseconds, frame.SubmitWaitMilliseconds, frame.FrameMilliseconds });
            }

            expected = (await baseline.RenderAsync(sources[^1].Source)).Pixels;
            for (int index = 0; index < 12; index++)
            {
                FillMethodFrame2D frame = await baseline.RenderAsync(sources[^1].Source, capturePixels: false);
                baselineFrames.Add(new { phase = "final-ready", frame.PrepareMilliseconds, frame.RecordMilliseconds, frame.SubmitWaitMilliseconds, frame.FrameMilliseconds });
            }
        }

        var frames = new List<object>();
        var checks = new List<object>();
        using var progressive = new ProgressiveFillRenderer2D(device, target);
        long started = Stopwatch.GetTimestamp();
        int firstVisible = -1;
        int sequence = 0;
        await SettleAsync(sources[0].Source, "initial");
        double initialMilliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        foreach ((string phase, DrawList2D source) in sources)
        {
            await FrameAsync(source, phase);
        }

        long settling = Stopwatch.GetTimestamp();
        await SettleAsync(sources[^1].Source, "settle");
        double settleMilliseconds = Stopwatch.GetElapsedTime(settling).TotalMilliseconds;
        ProgressiveFillFrame2D final = await progressive.RenderAsync(sources[^1].Source, true);
        int differentBytes = expected.Zip(final.Pixels).Count(pair => pair.First != pair.Second);
        int maximumByteError = expected.Zip(final.Pixels).Max(pair => Math.Abs(pair.First - pair.Second));
        double maximumLinearError = expected.Zip(final.Pixels).Select((pair, index) => Math.Abs(Linear(pair.First, index % 4 == 3) - Linear(pair.Second, index % 4 == 3))).Max();
        checks.Add(new { phase = "final", differentBytes, maximumByteError, maximumLinearError, expectedBytes = expected.Length, actualBytes = final.Pixels.Length });
        using (var reference = new FillMethodRenderer2D(device, target, FillMethod2D.CpuScanline))
        {
            byte[] oracle = (await reference.RenderAsync(sources[^1].Source)).Pixels;
            double oracleError = oracle.Zip(final.Pixels).Select((pair, index) => Math.Abs(Linear(pair.First, index % 4 == 3) - Linear(pair.Second, index % 4 == 3))).Max();
            checks.Add(new { phase = "cpu-reference", maximumLinearError = oracleError });
            if (oracleError > (1.0 / 16) + .009)
            {
                throw new InvalidOperationException($"Progressive result exceeds the existing linear coverage tolerance: {oracleError}.");
            }
        }

        await File.WriteAllBytesAsync(Path.Combine(directory, "baseline-final.png"), UiSampleScreenshot.Encode(target.Description.Width, target.Description.Height, expected));
        await File.WriteAllBytesAsync(Path.Combine(directory, "progressive-final.png"), UiSampleScreenshot.Encode(target.Description.Width, target.Description.Height, final.Pixels));
        for (int index = 0; index < 12; index++)
        {
            await FrameAsync(sources[^1].Source, "ready");
        }

        await File.WriteAllTextAsync(Path.Combine(directory, "results.json"), JsonSerializer.Serialize(new { backend, preparationBudgetMilliseconds = 2, firstVisible, initialMilliseconds, settleMilliseconds, baselineFrames, frames, checks }, new JsonSerializerOptions { WriteIndented = true }));
        if (maximumLinearError > (1.0 / 16) + .009)
        {
            throw new InvalidOperationException($"Progressive result differs in {differentBytes} bytes.");
        }

        async Task<ProgressiveFillFrame2D> FrameAsync(DrawList2D source, string phase)
        {
            ProgressiveFillFrame2D frame = await progressive.RenderAsync(source);
            if (firstVisible < 0 && frame.VisibleGroups > 0)
            {
                firstVisible = sequence;
            }

            frames.Add(new { sequence = sequence++, phase, elapsedMilliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds, frame = frame with { Pixels = [] } });
            if (frame.Error is not null)
            {
                throw new InvalidOperationException(frame.Error);
            }

            if (frame.PublishedGroups > 0 || phase == "ready")
            {
                Console.WriteLine($"progressive {phase}: {frame.VisibleGroups}/{frame.DesiredGroups}, pending={frame.PendingGroups}, prepare={frame.PreparationMilliseconds:F2}, record={frame.RecordMilliseconds:F2}, frame={frame.FrameMilliseconds:F2} ms");
            }

            return frame;
        }

        async Task SettleAsync(DrawList2D source, string phase)
        {
            long began = Stopwatch.GetTimestamp();
            for (int index = 0; index < 3000 && Stopwatch.GetElapsedTime(began).TotalSeconds < 120; index++)
            {
                if ((await FrameAsync(source, phase)).Complete)
                {
                    return;
                }
            }

            throw new TimeoutException("Progressive preparation did not converge.");
        }
    }

    private static async Task ProfileAsync(string directory, IReadOnlyList<(string Phase, DrawList2D Source)> sources, Vector2 size, string backend)
    {
        string timingVariable = backend == "Direct3D12" ? "LUMYTE_DIRECT3D12_GPU_TIMINGS" : "LUMYTE_WGPU_GPU_TIMINGS";
        string? previousTiming = Environment.GetEnvironmentVariable(timingVariable);
        bool gpuTimings = Environment.GetEnvironmentVariable("LUMYTE_FILL_GPU_TIMINGS") == "1";
        string timingPath = Path.Combine(Path.GetFullPath(directory), "startup.gpu.jsonl");
        Environment.SetEnvironmentVariable(timingVariable, gpuTimings ? timingPath : null);
        try
        {
            var target = new DrawingTargetInfo2D { PixelScale = 1.5f, Description = new() { Width = (uint)(size.X * 1.5f), Height = (uint)(size.Y * 1.5f), Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment } };
            using IDisposable owner = backend == "Direct3D12" ? Direct3D12Device.Create(new() { AdapterIndex = uint.Parse(Environment.GetEnvironmentVariable("LUMYTE_D3D12_ADAPTER_INDEX") ?? "0", System.Globalization.CultureInfo.InvariantCulture) }) : WgpuDevice.Create();
            using var renderer = new ProgressiveFillRenderer2D((IGraphicDevice)owner, target);
            var frames = new List<object>();
            var transitions = new List<object>();
            DrawList2D initial = sources[0].Source;
            await SettleAsync(initial, "initial");
            for (int round = 0; round < 3; round++)
            {
                foreach (string phase in new[] { "static", "pan", "zoom", "return-static" })
                {
                    timingPath = Path.Combine(Path.GetFullPath(directory), $"round-{round}-{phase}.gpu.jsonl");
                    File.WriteAllText(timingPath, string.Empty);
                    Environment.SetEnvironmentVariable(timingVariable, gpuTimings ? timingPath : null);
                    if (phase is "static" or "return-static")
                    {
                        await SettleAsync(initial, $"{round}-{phase}");

                        // Exclude the settle commands from the GPU sample file.
                        File.WriteAllText(timingPath, string.Empty);
                    }

                    IEnumerable<DrawList2D> inputs = phase is "static" or "return-static" ? Enumerable.Repeat(initial, 120) : sources.Where(source => source.Phase == phase).Select(source => source.Source);
                    int index = 0;
                    foreach (DrawList2D source in inputs)
                    {
                        ProgressiveFillFrame2D frame = await renderer.RenderAsync(source);
                        frames.Add(new { round, phase, index = index++, frame = frame with { Pixels = [] } });
                    }

                    Console.WriteLine($"progressive-profile: round={round}, phase={phase}, frames={index}");
                    await SaveAsync();
                }
            }

            ProgressiveFillFrame2D screenshot = await renderer.RenderAsync(initial, true);
            await File.WriteAllBytesAsync(Path.Combine(directory, "final.png"), UiSampleScreenshot.Encode(target.Description.Width, target.Description.Height, screenshot.Pixels));
            await SaveAsync();

            async Task SettleAsync(DrawList2D source, string phase)
            {
                long started = Stopwatch.GetTimestamp();
                for (int count = 1; count <= 3000 && Stopwatch.GetElapsedTime(started).TotalSeconds < 120; count++)
                {
                    ProgressiveFillFrame2D frame = await renderer.RenderAsync(source);
                    if (frame.FailedGroups > 0)
                    {
                        throw new InvalidOperationException(frame.Error ?? "Visible preparation failed.");
                    }

                    if (frame.Complete)
                    {
                        transitions.Add(new { phase, count, milliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds });
                        return;
                    }
                }

                throw new TimeoutException($"Preparation did not converge: {phase}.");
            }

            Task SaveAsync() => File.WriteAllTextAsync(Path.Combine(directory, "results.json"), JsonSerializer.Serialize(new { backend, gpuTimings, scope = "offscreen renderer; captured UI commands; excludes Map recording, presentation and capture", width = target.Description.Width, height = target.Description.Height, transitions, frames }, new JsonSerializerOptions { WriteIndented = true }));
        }
        finally
        {
            Environment.SetEnvironmentVariable(timingVariable, previousTiming);
        }
    }

    private static double Linear(byte value, bool alpha)
    {
        double channel = value / 255.0;
        return alpha ? channel : channel <= .04045 ? channel / 12.92 : Math.Pow((channel + .055) / 1.055, 2.4);
    }
}
