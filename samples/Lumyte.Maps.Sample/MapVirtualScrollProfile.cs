using System.Diagnostics;
using System.Text.Json;
using Lumyte.Graphics.Drawing2D;
using Lumyte.UI.Automation;

namespace Lumyte.Maps.Sample;

/// <summary>Profiles identical logical camera paths with independent Map CPU and real-GPU measurements.</summary>
internal static class MapVirtualScrollProfile
{
    internal static async Task RunAsync(IUiAutomationHost host, MapSession map, string output, CancellationToken cancellationToken)
    {
        string directory = Path.GetDirectoryName(Path.GetFullPath(output))!;
        Directory.CreateDirectory(directory);
        MapCamera original = await host.RunOnUiThreadAsync(_ => map.Camera, cancellationToken);
        string? previousGpu = Environment.GetEnvironmentVariable("LUMYTE_WGPU_GPU_TIMINGS");
        var samples = new List<object>();
        var transitions = new List<object>();
        try
        {
            await SettleAsync("initial");
            foreach (string phase in new[] { "static", "near-pan", "tile-pan", "zoom", "return-static" })
            {
                string gpuPath = Path.Combine(directory, Path.GetFileNameWithoutExtension(output) + "-" + phase + ".gpu.jsonl");
                File.WriteAllText(gpuPath, string.Empty);
                Environment.SetEnvironmentVariable("LUMYTE_WGPU_GPU_TIMINGS", gpuPath);
                long lastFrame = -1;
                Console.WriteLine($"virtual-scroll-profile: {phase}");
                for (int step = 0; step < 60; step++)
                {
                    object sample = await host.RunOnUiThreadAsync(
                        _ =>
                    {
                        if (phase is "near-pan" or "tile-pan")
                        {
                            map.SetCamera(original);
                            float distance = phase == "near-pan" ? 64 : 768;
                            float delta = distance * MathF.Sin(MathF.PI * step / 59);
                            map.Pan(new(delta, delta / 4));
                        }
                        else if (phase == "zoom")
                        {
                            map.SetCamera(original with { Zoom = original.Zoom - Math.Sin(Math.PI * step / 59) });
                        }

                        long allocated = GC.GetAllocatedBytesForCurrentThread();
                        long started = Stopwatch.GetTimestamp();
                        map.Advance();
                        double advanceMilliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                        started = Stopwatch.GetTimestamp();
                        var canvas = new Canvas2D();
                        canvas.Begin();
                        map.Record(canvas);
                        DrawList2D drawing = canvas.End();
                        double recordMilliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                        long allocatedBytes = GC.GetAllocatedBytesForCurrentThread() - allocated;
                        long frame = FillMethodDesktopPreview.CompletedFrames;
                        ProgressiveFillFrame2D? gpuFrame = frame != lastFrame ? FillMethodDesktopPreview.LastFrame : null;
                        lastFrame = frame;
                        return (object)new
                        {
                            phase,
                            step,
                            advanceMilliseconds,
                            recordMilliseconds,
                            allocatedBytes,
                            commands = drawing.Count,
                            map.VirtualContentBuilds,
                            map.VirtualContentHits,
                            map.VirtualContentEvictions,
                            map.VirtualPendingContents,
                            map.VirtualFailedContents,
                            map.VirtualBudgetLimitedContents,
                            map.VirtualPrefetchTiles,
                            map.PublishedTiles,
                            map.ReadyDrawingContents,
                            map.PendingDrawingBuilds,
                            map.RetainedDrawingCpuBytes,
                            map.DrawingBuildReservedBytes,
                            map.LastRecordedLabels,
                            gpuFrame = gpuFrame is null ? null : new
                            {
                                frame,
                                gpuFrame.PlanningMilliseconds,
                                gpuFrame.PreparationMilliseconds,
                                gpuFrame.RecordMilliseconds,
                                gpuFrame.SubmitWaitMilliseconds,
                                gpuFrame.FrameMilliseconds,
                                gpuFrame.PendingGroups,
                                gpuFrame.Complete,
                                gpuFrame.UploadBytes,
                            },
                        };
                    },
                        cancellationToken);
                    samples.Add(sample);
                    await Task.Delay(16, cancellationToken);
                }

                await host.RunOnUiThreadAsync(
                    _ =>
                    {
                        map.SetCamera(original);
                        return true;
                    },
                    cancellationToken);
                await SettleAsync(phase);
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable("LUMYTE_WGPU_GPU_TIMINGS", previousGpu);
            await host.RunOnUiThreadAsync(
                    _ =>
                    {
                        map.SetCamera(original);
                        return true;
                    },
                    cancellationToken);
        }

        string json = JsonSerializer.Serialize(
            new
            {
                scenario = "virtual-scroll-camera-v1",
                virtualScroll = Environment.GetEnvironmentVariable("LUMYTE_VIRTUAL_SCROLL") != "0",
                scope = "Map.Advance and Record CPU; preview CPU+submit-wait; separate Wgpu GPU pass timestamps, not presentation FPS",
                original,
                transitions,
                samples,
            },
            new JsonSerializerOptions { WriteIndented = true });
        await File.WriteAllTextAsync(output, json, cancellationToken);
        Console.WriteLine($"virtual-scroll-profile: saved {output}");

        async Task SettleAsync(string phase)
        {
            long started = Stopwatch.GetTimestamp();
            int stable = 0;
            while (stable < 3)
            {
                cancellationToken.ThrowIfCancellationRequested();
                bool ready = await host.RunOnUiThreadAsync(
                    _ =>
                {
                    map.Advance();
                    return map.PendingDrawingBuilds == 0 && map.VirtualPendingContents == 0 && map.InFlightTiles == 0;
                },
                    cancellationToken);
                stable = ready ? stable + 1 : 0;
                if (Stopwatch.GetElapsedTime(started).TotalSeconds > 30)
                {
                    throw new TimeoutException($"Virtual content did not settle after {phase}.");
                }

                await Task.Delay(16, cancellationToken);
            }

            await FillMethodDesktopPreview.WaitForSettledAsync(cancellationToken);
            object state = await host.RunOnUiThreadAsync(
                _ => (object)new
                {
                    phase,
                    milliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds,
                    map.VirtualContentBuilds,
                    map.VirtualContentHits,
                    map.VirtualPendingContents,
                    map.VirtualFailedContents,
                    map.VirtualBudgetLimitedContents,
                    map.ReadyDrawingContents,
                    map.RetainedDrawingCpuBytes,
                    map.LastRecordedLabels,
                    complete = FillMethodDesktopPreview.IsSettled,
                },
                cancellationToken);
            transitions.Add(state);
        }
    }
}
