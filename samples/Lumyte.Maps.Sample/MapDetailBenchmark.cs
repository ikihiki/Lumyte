using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using Lumyte.Graphics.Drawing2D;
using Lumyte.UI.Automation;

namespace Lumyte.Maps.Sample;

internal static class MapDetailBenchmark
{
    internal static async Task RunAsync(IUiAutomationHost host, MapSession map, Action<MapDetail> setDetail, Func<Task> waitForTiles, OnlineLabelCatalog labels, string directory, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(directory);
        var summaries = new List<object>();
        var failures = new List<object>();
        foreach (MapDetail detail in Enum.GetValues<MapDetail>())
        {
            await host.RunOnUiThreadAsync(
                _ =>
            {
                setDetail(detail);
                return true;
            },
                cancellationToken);
            await waitForTiles();
            (DrawList2D drawing, Vector2 size, object statistics) = await host.RunOnUiThreadAsync(
                surface =>
            {
                long started = Stopwatch.GetTimestamp();
                surface.UpdateLayout();
                var canvas = new Canvas2D();
                canvas.Begin();
                surface.Record(canvas);
                DrawList2D drawing = canvas.End();
                double record = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                object stats = new
                {
                    detail = detail.ToString(),
                    acceptedLabels = map.LastRecordedLabels,
                    visibleTiles = map.VisibleTiles.Count,
                    readyTiles = map.ReadyVisibleTiles,
                    labels.PreparedNames,
                    labels.ShapingMilliseconds,
                    recordMilliseconds = record,
                    commands = drawing.Commands.Count,
                    fills = drawing.Commands.OfType<FillPathCommand2D>().Count(),
                    strokes = drawing.Commands.OfType<StrokePathCommand2D>().Count(),
                    fillSegments = drawing.Commands.OfType<FillPathCommand2D>().Sum(fill => fill.Path.Segments.Count),
                };
                return (drawing, surface.RootElement.Size, stats);
            },
                cancellationToken);
            summaries.Add(statistics);
            await File.WriteAllTextAsync(Path.Combine(directory, "details.json"), JsonSerializer.Serialize(summaries, new JsonSerializerOptions { WriteIndented = true }), cancellationToken);
            Console.WriteLine($"detail-input: {JsonSerializer.Serialize(statistics)}");
            try
            {
                await FillMethodBenchmark.RunAsync(Path.Combine(directory, detail.ToString()), Enumerable.Repeat(("static", drawing), 3).ToArray(), size, staticOnly: true, gpuTimings: false);
            }
            catch (InvalidOperationException error) when (error.Message.StartsWith("Fill comparisons exceeded", StringComparison.Ordinal))
            {
                failures.Add(new { detail = detail.ToString(), error = error.Message });
                Console.WriteLine($"detail-validation-failed: {detail}; see per-method pixel comparisons.");
            }

            await File.WriteAllTextAsync(Path.Combine(directory, "validation-failures.json"), JsonSerializer.Serialize(failures, new JsonSerializerOptions { WriteIndented = true }), cancellationToken);
        }
    }
}
