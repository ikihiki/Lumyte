using System.Numerics;
using System.Text.Json;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Direct3D12;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Wgpu;
using Lumyte.UI;
using Lumyte.UI.Automation;
using Lumyte.UI.SampleSupport;

namespace Lumyte.Maps.Sample;

internal static class FillMethodBenchmark
{
    internal static async Task RunAsync(string directory, IReadOnlyList<(string Phase, DrawList2D Source)>? captured = null, Vector2 capturedSize = default, bool staticOnly = false, bool gpuTimings = true, string backend = "Wgpu")
    {
        if (captured is not null && Environment.GetEnvironmentVariable("LUMYTE_FILL_PROGRESSIVE_COMPARE") == "1")
        {
            if (Environment.GetEnvironmentVariable("LUMYTE_FILL_PROGRESSIVE_PROFILE") == "1" && Environment.GetEnvironmentVariable("LUMYTE_FILL_GPU_TIMINGS") == "Compare")
            {
                try
                {
                    Environment.SetEnvironmentVariable("LUMYTE_FILL_GPU_TIMINGS", "0");
                    await ProgressiveFillBenchmark.RunAsync(Path.Combine(directory, "cpu"), captured, capturedSize, backend);
                    Environment.SetEnvironmentVariable("LUMYTE_FILL_GPU_TIMINGS", "1");
                    await ProgressiveFillBenchmark.RunAsync(Path.Combine(directory, "gpu"), captured, capturedSize, backend);
                }
                finally
                {
                    Environment.SetEnvironmentVariable("LUMYTE_FILL_GPU_TIMINGS", "Compare");
                }

                return;
            }

            await ProgressiveFillBenchmark.RunAsync(directory, captured, capturedSize, backend);
            return;
        }

        Directory.CreateDirectory(directory);
        string timingVariable = backend == "Direct3D12" ? "LUMYTE_DIRECT3D12_GPU_TIMINGS" : "LUMYTE_WGPU_GPU_TIMINGS";
        string? previous = Environment.GetEnvironmentVariable(timingVariable);
        string? timingOverride = Environment.GetEnvironmentVariable("LUMYTE_FILL_GPU_TIMINGS");
        if (timingOverride is not null)
        {
            gpuTimings = timingOverride == "1";
        }

        EventHandler<System.Runtime.ExceptionServices.FirstChanceExceptionEventArgs>? diagnostic = null;
        if (backend == "Direct3D12" && Environment.GetEnvironmentVariable("LUMYTE_FILL_DIAGNOSTICS") == "1")
        {
            diagnostic = (_, args) =>
            {
                Console.Error.WriteLine(args.Exception);
                Console.Error.WriteLine(Environment.StackTrace);
            };
            AppDomain.CurrentDomain.FirstChanceException += diagnostic;
        }

        var results = new List<object>();
        bool valid = true;
        bool validationOnly = Environment.GetEnvironmentVariable("LUMYTE_FILL_VALIDATE_ONLY") == "1";
        try
        {
            (int, int, int, bool)[] workloads = captured is null ? [(768, 576, 1, true), (1536, 1152, 1, true), (1024, 768, 4, false)] : [((int)(capturedSize.X * 1.5f), (int)(capturedSize.Y * 1.5f), 1, true)];
            foreach ((int width, int height, int copies, bool mixed) in workloads)
            {
                string workload = $"{width}x{height}-{(mixed ? "mixed" : "fills")}-{copies}";
                var target = new DrawingTargetInfo2D { PixelScale = captured is null ? 1 : 1.5f, Description = new() { Width = (uint)width, Height = (uint)height, Format = Lumyte.Graphics.Abstractions.TextureFormat.Rgba8Srgb, Usage = Lumyte.Graphics.Abstractions.TextureUsage.RenderAttachment } };
                DrawList2D initial = captured?[0].Source ?? FillExperimentScenes2D.Create(width, height, Vector2.Zero, mixed: mixed, copies: copies);
                List<(string Phase, DrawList2D Source)> sources = captured?.ToList() ?? [];
                if (captured is null)
                {
                    sources.AddRange(Enumerable.Repeat(("static", initial), 6));
                    for (int index = 1; index <= 6; index++)
                    {
                        sources.Add(("pan", FillExperimentScenes2D.Create(width, height, new(index * 11.375f, -index * 3.125f), mixed: mixed, copies: copies)));
                    }

                    for (int index = 1; index <= 6; index++)
                    {
                        sources.Add(("zoom", FillExperimentScenes2D.Create(width, height, new(-17.25f, 8.125f), 1 + (index * 0.0375f), mixed, copies)));
                    }
                }

                SetTiming(Path.Combine(directory, "startup.jsonl"));
                using IDisposable deviceOwner = backend switch
                {
                    "Wgpu" => WgpuDevice.Create(),
                    "Direct3D12" => Direct3D12Device.Create(new() { AdapterIndex = uint.Parse(Environment.GetEnvironmentVariable("LUMYTE_D3D12_ADAPTER_INDEX") ?? "0", System.Globalization.CultureInfo.InvariantCulture), EnableDebugLayer = Environment.GetEnvironmentVariable("LUMYTE_FILL_DIAGNOSTICS") == "1" }),
                    _ => throw new ArgumentException("Choose Wgpu or Direct3D12."),
                };
                var device = (IGraphicDevice)deviceOwner;
                Console.WriteLine($"fill-backend: {backend}; device={device.GetType().FullName}");

                // Reference rendering may exceed the diagnostic query capacity.
                Environment.SetEnvironmentVariable(timingVariable, null);
                byte[][] references;
                int[] checkedFrames = staticOnly ? [0] : [0, 7, 11, 17];
                using (var baseline = new FillMethodRenderer2D(device, target, FillMethod2D.CpuScanline))
                {
                    var pixels = new List<byte[]>();
                    foreach (int index in checkedFrames)
                    {
                        pixels.Add((await baseline.RenderAsync(sources[index].Source)).Pixels);
                    }

                    references = pixels.ToArray();
                    await File.WriteAllBytesAsync(Path.Combine(directory, workload + "-reference.png"), UiSampleScreenshot.Encode((uint)width, (uint)height, references[0]));
                }

                FillMethod2D[] methods = Enum.GetValues<FillMethod2D>();
                string? selectedMethod = Environment.GetEnvironmentVariable("LUMYTE_FILL_METHOD");
                if (selectedMethod is not null)
                {
                    methods = [Enum.Parse<FillMethod2D>(selectedMethod, ignoreCase: true)];
                }

                int run = 0;
                bool compareBatching = Environment.GetEnvironmentVariable("LUMYTE_SCANLINE_COMPARE") == "1";
                bool compareRetention = Environment.GetEnvironmentVariable("LUMYTE_SCANLINE_RETAIN_COMPARE") == "1";
                bool compareRowPlans = Environment.GetEnvironmentVariable("LUMYTE_SCANLINE_ROW_PLAN_COMPARE") == "1";
                bool compareCpuPreparation = Environment.GetEnvironmentVariable("LUMYTE_FILL_CPU_PREPARATION_COMPARE") == "1";
                if ((compareCpuPreparation ? 1 : 0) + (compareBatching ? 1 : 0) + (compareRetention ? 1 : 0) + (compareRowPlans ? 1 : 0) > 1)
                {
                    throw new ArgumentException("Compare batching, geometry retention, row plans and CPU preparation in separate runs.");
                }

                IEnumerable<FillMethod2D> runs = validationOnly ? methods : methods.Concat(methods.Reverse());
                if (compareBatching || compareRetention || compareRowPlans || compareCpuPreparation)
                {
                    runs = Enumerable.Repeat(FillMethod2D.GpuScanline, 4);
                }

                foreach (FillMethod2D method in runs)
                {
                    int round = run++ / (compareBatching || compareRetention || compareRowPlans || compareCpuPreparation ? 1 : methods.Length);
                    bool scanlineBatched = !compareBatching || round == 1 || round == 2;
                    bool scanlineRetained = !compareRetention || round == 1 || round == 2;
                    bool scanlineRowPlans = compareRowPlans && (round == 1 || round == 2);
                    bool retainedCpuPreparation = !compareCpuPreparation || round == 1 || round == 2;
                    string label = $"{workload}-{method}-{round}";
                    using var renderer = new FillMethodRenderer2D(device, target, method, batchScanline: scanlineBatched, retainScanline: scanlineRetained, retainRowPlans: scanlineRowPlans, retainCpuPreparation: retainedCpuPreparation);
                    SetTiming(Path.Combine(directory, "startup.jsonl"));
                    var warmup = new List<object>();
                    foreach ((string phase, DrawList2D source) in validationOnly ? [] : sources)
                    {
                        FillMethodFrame2D frame = await renderer.RenderAsync(source, capturePixels: false);
                        warmup.Add(new { phase, frame.PrepareMilliseconds, frame.RecordMilliseconds, frame.UploadBytes, frame.Preparation });
                    }

                    // Return to static geometry before collecting the static interval.
                    if (!validationOnly)
                    {
                        await renderer.RenderAsync(initial, capturePixels: false);
                    }

                    string timing = Path.Combine(directory, label + ".jsonl");
                    File.WriteAllText(timing, string.Empty);
                    SetTiming(timing);
                    var measured = new List<object>();
                    foreach ((string phase, DrawList2D source) in validationOnly ? [] : sources)
                    {
                        object? argumentStatisticsBefore = device.GetType().GetProperty("ArgumentStatistics", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.GetValue(device);
                        FillMethodFrame2D frame = await renderer.RenderAsync(source, capturePixels: false);
                        measured.Add(new { phase, frame.PrepareMilliseconds, frame.RecordMilliseconds, frame.SubmitWaitMilliseconds, frame.FrameMilliseconds, frame.UploadBytes, frame.DataBytes, frame.ScratchBytes, frame.GeometryCount, frame.Candidates, frame.Preparation, argumentStatisticsBefore, argumentStatistics = device.GetType().GetProperty("ArgumentStatistics", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.GetValue(device) });
                        Console.WriteLine($"fill-method {label}/{phase}: frame={frame.FrameMilliseconds:F3}, prepare={frame.PrepareMilliseconds:F3}, submit={frame.SubmitWaitMilliseconds:F3} ms");
                    }

                    SetTiming(Path.Combine(directory, "startup.jsonl"));
                    var comparisons = new List<object>();
                    for (int index = 0; index < checkedFrames.Length; index++)
                    {
                        byte[] pixels = (await renderer.RenderAsync(sources[checkedFrames[index]].Source)).Pixels;
                        (double maximum, double mean, int large) = Compare(references[index], pixels);
                        bool passed = large == 0;
                        valid &= passed;
                        comparisons.Add(new { frame = checkedFrames[index], maximumLinearError = maximum, meanLinearError = mean, largeErrorChannels = large, passed });
                        if (round == 0 && index == 0)
                        {
                            await File.WriteAllBytesAsync(Path.Combine(directory, label + ".png"), UiSampleScreenshot.Encode((uint)width, (uint)height, pixels));
                        }

                        Console.WriteLine($"fill-pixels {label}/{checkedFrames[index]}: max={maximum:F6}, mean={mean:F8}, large={large}");
                    }

                    results.Add(new { backend, workload, method = method.ToString(), round, scanlineBatched, scanlineRetained, scanlineRowPlans, retainedCpuPreparation, width, height, copies, mixed, warmup, measured, comparisons, gpuTimings = timing });
                    await SaveAsync();
                }
            }

            await SaveAsync();
            if (!valid)
            {
                throw new InvalidOperationException("Fill comparisons exceeded the one-sample linear error tolerance; see results.json.");
            }
        }
        finally
        {
            AppDomain.CurrentDomain.FirstChanceException -= diagnostic;
            Environment.SetEnvironmentVariable(timingVariable, previous);
        }

        void SetTiming(string path) => Environment.SetEnvironmentVariable(timingVariable, gpuTimings ? path : null);

        async Task SaveAsync() => await File.WriteAllTextAsync(Path.Combine(directory, "results.json"), JsonSerializer.Serialize(new { backend, valid, validationOnly, gpuTimingsEnabled = gpuTimings, staticOnly, samplesPerPixel = 16, reference = "CPU scanline, flattened at 1/512 physical pixel; independent winding oracle is exercised by GPU tests", results }, new JsonSerializerOptions { WriteIndented = true }));
    }

    internal static async Task RunMapAsync(IUiAutomationHost host, Func<Task> waitForTiles, string directory)
    {
        var sources = new List<(string Phase, DrawList2D Source)>();
        Vector2 size = await host.RunOnUiThreadAsync(surface => surface.RootElement.Size);
        DrawList2D initial = await CaptureAsync();
        Directory.CreateDirectory(directory);
        var geometryChecks = new List<object>();
        foreach (FillPathCommand2D fill in initial.Commands.OfType<FillPathCommand2D>())
        {
            Matrix3x2 transform = fill.State.Transform * Matrix3x2.CreateScale(1.5f);
            Vector4[] edges = FillExperimentGeometry2D.Edges(fill.Path, transform).Where(edge => edge.Y != edge.W).ToArray();
            Vector4[] curves = FillExperimentGeometry2D.Curves(fill.Path, transform);
            bool allLines = fill.Path.Segments.All(segment => segment.Verb is PathVerb2D.Move or PathVerb2D.Line or PathVerb2D.Close);
            if (allLines && !edges.SequenceEqual(curves.Where((_, index) => index % 3 == 0)))
            {
                geometryChecks.Add(new { segments = fill.Path.Segments.Count, edges, curves });
            }
        }

        await File.WriteAllTextAsync(Path.Combine(directory, "inputs.json"), JsonSerializer.Serialize(new { fills = initial.Commands.OfType<FillPathCommand2D>().Count(), strokes = initial.Commands.OfType<StrokePathCommand2D>().Count(), geometryChecks }, new JsonSerializerOptions { WriteIndented = true, IncludeFields = true }));
        int movementSteps = Environment.GetEnvironmentVariable("LUMYTE_FILL_PROGRESSIVE_PROFILE") == "1" ? 60 : 6;
        sources.AddRange(Enumerable.Repeat(("static", initial), 6));
        await using (IUiAutomationInputLease lease = await host.AcquireInputAsync())
        {
            await DispatchAsync(UiPointerPhase.Down, new(500, 350));
            for (int index = 1; index <= movementSteps; index++)
            {
                await DispatchAsync(UiPointerPhase.Move, new(500 - (index * 72f / movementSteps), 350));
                await waitForTiles();
                sources.Add(("pan", await CaptureAsync()));
            }

            await DispatchAsync(UiPointerPhase.Move, new(500, 350));
            await DispatchAsync(UiPointerPhase.Up, new(500, 350));
            for (int index = 0; index < movementSteps; index++)
            {
                await host.RunOnUiThreadAsync(surface => lease.Dispatch(surface, new UiWheelInput(new(500, 350), new(0, 120f / movementSteps))));
                await waitForTiles();
                sources.Add(("zoom", await CaptureAsync()));
            }

            await host.RunOnUiThreadAsync(surface => lease.Dispatch(surface, new UiWheelInput(new(500, 350), new(0, -120))));
            await waitForTiles();

            async Task DispatchAsync(UiPointerPhase phase, Vector2 point) => await host.RunOnUiThreadAsync(surface => lease.Dispatch(surface, new UiPointerInput(lease.PointerId, phase, point)));
        }

        string[] backends = Environment.GetEnvironmentVariable("LUMYTE_FILL_BACKEND") switch
        {
            "Compare" => ["Wgpu", "Direct3D12"],
            "Direct3D12" => ["Direct3D12"],
            null or "Wgpu" => ["Wgpu"],
            _ => throw new ArgumentException("LUMYTE_FILL_BACKEND must be Wgpu, Direct3D12 or Compare."),
        };
        foreach (string backend in backends)
        {
            await RunAsync(backends.Length == 1 ? directory : Path.Combine(directory, backend), sources, size, backend: backend);
        }

        async Task<DrawList2D> CaptureAsync() => await host.RunOnUiThreadAsync(
            surface =>
        {
            surface.UpdateLayout();
            var canvas = new Canvas2D();
            canvas.Begin();
            surface.Record(canvas);
            return canvas.End();
        });
    }

    private static (double Maximum, double Mean, int Large) Compare(byte[] expected, byte[] actual)
    {
        double maximum = 0, sum = 0;
        int large = 0;
        for (int index = 0; index < expected.Length; index++)
        {
            double error = Math.Abs(Linear(expected[index], index % 4 == 3) - Linear(actual[index], index % 4 == 3));
            maximum = Math.Max(maximum, error);
            sum += error;
            if (error > (1.0 / 16) + 0.009)
            {
                large++;
            }
        }

        return (maximum, sum / expected.Length, large);
    }

    private static double Linear(byte value, bool alpha)
    {
        double channel = value / 255.0;
        return alpha ? channel : channel <= 0.04045 ? channel / 12.92 : Math.Pow((channel + 0.055) / 1.055, 2.4);
    }
}
