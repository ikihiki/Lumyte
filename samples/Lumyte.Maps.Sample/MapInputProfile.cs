using System.Diagnostics;
using System.Diagnostics.Tracing;
using System.Text.Json;
using Lumyte.UI;
using Lumyte.UI.Automation;

namespace Lumyte.Maps.Sample;

/// <summary>Replays a fixed logical pointer path through normal UI dispatch, without OS mouse input.</summary>
internal static class MapInputProfile
{
    internal static async Task RunAsync(IUiAutomationHost host, Func<MapCamera> camera, string output, CancellationToken cancellationToken)
    {
        const int Steps = 60;
        const double IntervalMilliseconds = 1000.0 / 60;
        var clock = Stopwatch.StartNew();
        var samples = new List<InputSample>();
        await using IUiAutomationInputLease lease = await host.AcquireInputAsync(cancellationToken);
        MapCamera before = await host.RunOnUiThreadAsync(_ => camera(), cancellationToken);
        Phase("idle-before");
        await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
        Phase("drag");
        await DispatchAsync(UiPointerPhase.Down, 320, 240, 0);
        double dragStart = clock.Elapsed.TotalMilliseconds;
        for (int step = 1; step <= Steps; step++)
        {
            // Fixed event count and coordinates; slow dispatch stretches time rather than dropping inputs.
            double due = dragStart + (step * IntervalMilliseconds);
            double remaining = due - clock.Elapsed.TotalMilliseconds;
            if (remaining > 0)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(remaining), cancellationToken);
            }

            double offset = step <= Steps / 2 ? step * 2 : (Steps - step) * 2;
            await DispatchAsync(UiPointerPhase.Move, 320 + offset, 240 + (offset / 2), step);
        }

        await DispatchAsync(UiPointerPhase.Up, 320, 240, Steps + 1);
        Phase("idle-after");
        await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
        MapCamera after = await host.RunOnUiThreadAsync(_ => camera(), cancellationToken);
        bool moved = samples.Any(sample => Math.Abs(sample.Camera.Longitude - before.Longitude) > 0.000001);
        bool restored = Math.Abs(after.Longitude - before.Longitude) < 0.000001
            && Math.Abs(after.Latitude - before.Latitude) < 0.000001;
        Phase("complete");
        string json = JsonSerializer.Serialize(
            new
            {
                scenario = "pointer-pan-return-v1",
                targetHz = 60,
                steps = Steps,
                before,
                after,
                moved,
                restored,
                elapsedMilliseconds = clock.Elapsed.TotalMilliseconds,
                samples,
            },
            new JsonSerializerOptions { WriteIndented = true });
        await File.WriteAllTextAsync(output, json, cancellationToken);
        if (!moved || !restored)
        {
            throw new InvalidOperationException("Injected drag did not move and restore the map camera; see the input profile JSON.");
        }

        async Task DispatchAsync(UiPointerPhase phase, double x, double y, int step)
        {
            double queued = clock.Elapsed.TotalMilliseconds;
            InputSample sample = await host.RunOnUiThreadAsync(
                surface =>
            {
                bool consumed = lease.Dispatch(surface, new UiPointerInput(lease.PointerId, phase, new((float)x, (float)y)));
                return new InputSample(step, phase.ToString(), x, y, queued, clock.Elapsed.TotalMilliseconds, consumed, camera());
            },
                cancellationToken);
            samples.Add(sample);
        }

        void Phase(string name)
        {
            MapInputProfileEvents.Log.Phase(name);
            Console.WriteLine($"Map input profile: {name} ({clock.Elapsed.TotalMilliseconds:F1} ms)");
        }
    }

    private sealed record InputSample(int Step, string Phase, double X, double Y, double QueuedMilliseconds, double DispatchedMilliseconds, bool Consumed, MapCamera Camera);

    [EventSource(Name = "Lumyte-Maps-Input-Profiling")]
    private sealed class MapInputProfileEvents : EventSource
    {
        internal static readonly MapInputProfileEvents Log = new();

        [Event(1, Level = EventLevel.Informational)]
        public void Phase(string name) => WriteEvent(1, name);
    }
}
