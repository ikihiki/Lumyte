using System.Diagnostics;
using System.Text.Json;
using Lumyte.Graphics.Drawing2D;
using Lumyte.UI.Automation;

namespace Lumyte.Maps.Sample;

/// <summary>Measures CPU recording only, after bounded asynchronous content preparation.</summary>
internal static class MapDrawingContentProfile
{
    internal static async Task RunAsync(IUiAutomationHost host, MapSession map, string output, CancellationToken cancellationToken)
    {
        int stable = 0;
        for (int attempt = 0; attempt < 1000 && stable < 4; attempt++)
        {
            bool ready = await host.RunOnUiThreadAsync(
                _ =>
            {
                Record();
                map.Advance();
                return map.PendingDrawingBuilds == 0;
            },
                cancellationToken);
            stable = ready ? stable + 1 : 0;
            await Task.Delay(10, cancellationToken);
        }

        object result = await host.RunOnUiThreadAsync(
            _ =>
        {
            MapCamera original = map.Camera;
            var samples = new List<object>();
            foreach (string phase in new[] { "static", "pan", "zoom" })
            {
                for (int index = 0; index < 32; index++)
                {
                    map.SetCamera(original);
                    if (phase == "pan")
                    {
                        map.Pan(new(index * .5f, index * .25f));
                    }
                    else if (phase == "zoom")
                    {
                        map.SetCamera(original with { Zoom = original.Zoom + (index * .002) });
                    }

                    long bytes = GC.GetAllocatedBytesForCurrentThread();
                    long started = Stopwatch.GetTimestamp();
                    DrawList2D drawing = Record();
                    double milliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                    long allocated = GC.GetAllocatedBytesForCurrentThread() - bytes;
                    samples.Add(new { phase, index, milliseconds, allocatedBytes = allocated, directCommands = drawing.Count, leafCommands = drawing.Commands.Count, labels = map.LastRecordedLabels });
                }
            }

            map.SetCamera(original);
            Record();
            return (object)new { scope = "MapSession.Record CPU only; no GPU/FPS claim", map.ReadyDrawingContents, map.PendingDrawingBuilds, map.RetainedDrawingCpuBytes, map.DrawingBuildReservedBytes, drawingError = map.DrawingBuildError?.Message, samples };
        },
            cancellationToken);
        string json = JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true });
        await File.WriteAllTextAsync(output, json, cancellationToken);
        Console.WriteLine($"drawing-content-profile: {output}");

        DrawList2D Record()
        {
            var canvas = new Canvas2D();
            canvas.Begin();
            map.Record(canvas);
            return canvas.End();
        }
    }
}
