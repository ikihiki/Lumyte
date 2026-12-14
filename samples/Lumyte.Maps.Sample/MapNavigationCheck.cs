using System.Numerics;
using System.Text.Json;
using Lumyte.UI;
using Lumyte.UI.Automation;

namespace Lumyte.Maps.Sample;

internal static class MapNavigationCheck
{
    internal static async Task RunAsync(IUiAutomationHost host, MapSession map, UiAutomationPage page, Func<Task> waitForTiles, string directory, CancellationToken cancellationToken, Func<Task>? waitForDrawing, MapSceneDiagnostics diagnostics)
    {
        Directory.CreateDirectory(directory);
        var states = new List<object>();
        await using IUiAutomationInputLease lease = await host.AcquireInputAsync(cancellationToken);
        await CaptureAsync("initial");
        if (Environment.GetEnvironmentVariable("LUMYTE_MAP_CACHE_REVISIT") == "1")
        {
            MapCamera origin = await host.RunOnUiThreadAsync(_ => map.Camera, cancellationToken);
            await DragAsync(-960);
            await waitForTiles();
            await CaptureAsync("cache-away");
            long? visibleRenders = diagnostics.LastVisibleRenders;
            long beforeReturn = FillMethodDesktopPreview.LastFrame?.PreparationBuilds ?? 0;
            long uploadsBeforeReturn = FillMethodDesktopPreview.LastFrame?.TotalUploadBytes ?? 0;
            await host.RunOnUiThreadAsync(
                _ =>
            {
                map.SetCamera(origin);
                return true;
            },
                cancellationToken);
            await waitForTiles();
            await CaptureAsync("cache-return");
            if (visibleRenders is { } before)
            {
                if (diagnostics.LastVisibleRenders != before)
                {
                    throw new InvalidOperationException("The return trip started new renders for previously visible tiles.");
                }

                Console.WriteLine("cache-return: the ring supplied all visible tiles.");
            }
            else
            {
                ProgressiveCacheReturn(beforeReturn, uploadsBeforeReturn);
            }
        }

        if (int.TryParse(Environment.GetEnvironmentVariable("LUMYTE_MAP_PAN_STRESS"), out int cycles))
        {
            cycles = Math.Clamp(cycles, 1, 128);
            Vector2[] moves = [new(-960, 0), new(1920, 0), new(-960, 0), new(0, -768), new(0, 1536), new(0, -768), new(-4096, -2048), new(4096, 2048)];
            MapCamera origin = await host.RunOnUiThreadAsync(_ => map.Camera, cancellationToken);
            for (int cycle = 0; cycle < cycles; cycle++)
            {
                foreach (Vector2 move in moves)
                {
                    await host.RunOnUiThreadAsync(
                        surface =>
                    {
                        var start = new Vector2(500, 350);
                        lease.Dispatch(surface, new UiPointerInput(lease.PointerId, UiPointerPhase.Down, start));
                        lease.Dispatch(surface, new UiPointerInput(lease.PointerId, UiPointerPhase.Move, start + move));
                        lease.Dispatch(surface, new UiPointerInput(lease.PointerId, UiPointerPhase.Up, start + move));
                        return true;
                    },
                        cancellationToken);
                    await Task.Delay(16, cancellationToken);
                }

                Console.WriteLine($"pan-stress: cycle={cycle + 1}/{cycles}; pans={(cycle + 1) * moves.Length}");
            }

            await host.RunOnUiThreadAsync(
                _ =>
            {
                map.SetCamera(origin);
                return true;
            },
                cancellationToken);
            await waitForTiles();
            await CaptureAsync("stress-restored");
        }

        await DragAsync(-520);
        await waitForTiles();
        await CaptureAsync("new-tiles");
        await DragAsync(520);
        await waitForTiles();
        await WheelAsync(320);
        await waitForTiles();
        await CaptureAsync("zoom-12");
        await WheelAsync(-160);
        await waitForTiles();
        await CaptureAsync("zoom-13");
        await WheelAsync(-160);
        await waitForTiles();
        await CaptureAsync("zoom-14");
        await DragAsync(-4096);
        await CaptureAsync("outside-registration");
        await DragAsync(4096);
        await waitForTiles();
        await CaptureAsync("restored");
        await File.WriteAllTextAsync(Path.Combine(directory, "navigation.json"), JsonSerializer.Serialize(states, new JsonSerializerOptions { WriteIndented = true }), cancellationToken);

        async Task DragAsync(float delta)
        {
            await host.RunOnUiThreadAsync(
                surface =>
            {
                var start = new Vector2(500, 350);
                lease.Dispatch(surface, new UiPointerInput(lease.PointerId, UiPointerPhase.Down, start));
                lease.Dispatch(surface, new UiPointerInput(lease.PointerId, UiPointerPhase.Move, start + new Vector2(delta, 0)));
                lease.Dispatch(surface, new UiPointerInput(lease.PointerId, UiPointerPhase.Up, start + new Vector2(delta, 0)));
                return true;
            },
                cancellationToken);
        }

        async Task WheelAsync(float delta) => await host.RunOnUiThreadAsync(surface => lease.Dispatch(surface, new UiWheelInput(new(500, 350), new(0, delta))), cancellationToken);

        async Task CaptureAsync(string name)
        {
            if (waitForDrawing is not null)
            {
                await waitForDrawing();
            }

            object state = await host.RunOnUiThreadAsync(
                _ => new
                {
                    name,
                    map.Camera,
                    map.SourceZoom,
                    map.ReadyVisibleTiles,
                    visible = map.VisibleTiles,
                    map.InFlightTiles,
                    visibleRenders = diagnostics.LastVisibleRenders,
                    drawing = FillMethodDesktopPreview.LastFrame is { } frame ? new { frame.DesiredGroups, frame.VisibleGroups, frame.CurrentGroups, frame.PendingGroups, frame.DeferredGroups, frame.FailedGroups, frame.Complete, frame.Error, frame.CpuResidentBytes, frame.ResidentBytes, frame.CachedAssets, frame.CachedPreparingAssets, frame.CacheHits, frame.CacheEvictions, frame.PreparationBuilds, frame.UploadBytes, frame.TotalUploadBytes } : null,
                    failures = map.Failures.Select(failure => failure.ToString()).ToArray(),
                },
                cancellationToken);
            byte[] png = await page.ScreenshotAsync(cancellationToken);
            await File.WriteAllBytesAsync(Path.Combine(directory, name + ".png"), png, cancellationToken);
            states.Add(state);
            Console.WriteLine($"navigation-check: {JsonSerializer.Serialize(state)}");
        }

        void ProgressiveCacheReturn(long beforeReturn, long uploadsBeforeReturn)
        {
            long added = FillMethodDesktopPreview.LastFrame!.PreparationBuilds - beforeReturn;
            long uploaded = FillMethodDesktopPreview.LastFrame.TotalUploadBytes - uploadsBeforeReturn;
            Console.WriteLine($"cache-return: builds={added}; uploads={uploaded}; hits={FillMethodDesktopPreview.LastFrame.CacheHits}");
            if (added != 0 || uploaded != 0)
            {
                throw new InvalidOperationException("The warm cache return rebuilt or uploaded drawing assets.");
            }
        }
    }
}
