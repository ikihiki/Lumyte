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
        int steps = int.TryParse(Environment.GetEnvironmentVariable("LUMYTE_MAP_INPUT_STEPS"), out int requestedSteps) ? requestedSteps : 60;
        double idleSeconds = double.TryParse(Environment.GetEnvironmentVariable("LUMYTE_MAP_INPUT_IDLE_SECONDS"), System.Globalization.CultureInfo.InvariantCulture, out double requestedIdle) ? requestedIdle : 2;
        if (steps <= 0 || !double.IsFinite(idleSeconds) || idleSeconds <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(output), "Profile steps and idle duration must be positive.");
        }

        const double IntervalMilliseconds = 1000.0 / 60;
        var clock = Stopwatch.StartNew();
        var samples = new List<InputSample>();
        using var frames = new DesktopFrames();
        await using IUiAutomationInputLease lease = await host.AcquireInputAsync(cancellationToken);
        MapCamera before = await host.RunOnUiThreadAsync(_ => camera(), cancellationToken);
        Phase("idle-before");
        await Task.Delay(TimeSpan.FromSeconds(idleSeconds), cancellationToken);
        Phase("drag");
        await DispatchAsync(UiPointerPhase.Down, 320, 240, 0);
        double dragStart = clock.Elapsed.TotalMilliseconds;
        for (int step = 1; step <= steps; step++)
        {
            // Fixed event count and coordinates; slow dispatch stretches time rather than dropping inputs.
            double due = dragStart + (step * IntervalMilliseconds);
            double remaining = due - clock.Elapsed.TotalMilliseconds;
            if (remaining > 0)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(remaining), cancellationToken);
            }

            double offset = step <= steps / 2 ? step * 2 : (steps - step) * 2;
            await DispatchAsync(UiPointerPhase.Move, 320 + offset, 240 + (offset / 2), step);
        }

        await DispatchAsync(UiPointerPhase.Up, 320, 240, steps + 1);
        Phase("idle-after");
        await Task.Delay(TimeSpan.FromSeconds(idleSeconds), cancellationToken);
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
                steps,
                idleSeconds,
                before,
                after,
                moved,
                restored,
                elapsedMilliseconds = clock.Elapsed.TotalMilliseconds,
                samples,
                desktopFrames = frames.Snapshot(),
                graphStages = frames.GraphSnapshot(),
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
            frames.Phase = name;
            Console.WriteLine($"Map input profile: {name} ({clock.Elapsed.TotalMilliseconds:F1} ms)");
        }
    }

    private sealed record InputSample(int Step, string Phase, double X, double Y, double QueuedMilliseconds, double DispatchedMilliseconds, bool Consumed, MapCamera Camera);

    private sealed class DesktopFrames : EventListener
    {
        private readonly object _gate = new();
        private readonly Dictionary<(string Source, long Span), (long Started, string Phase, int Stage)> _pending = [];
        private readonly List<object> _frames = [];
        private readonly List<object> _graph = [];

        internal string Phase { get; set; } = "warmup";

        internal object[] Snapshot()
        {
            lock (_gate)
            {
                return _frames.ToArray();
            }
        }

        internal object[] GraphSnapshot()
        {
            lock (_gate)
            {
                return _graph.ToArray();
            }
        }

        protected override void OnEventSourceCreated(EventSource source)
        {
            if (source.Name is "Lumyte-UI-Application-Profiling" or "Lumyte-RenderGraph-Profiling")
            {
                EnableEvents(source, EventLevel.Informational, (EventKeywords)2);
            }
        }

        protected override void OnEventWritten(EventWrittenEventArgs data)
        {
            bool graph = data.EventSource.Name == "Lumyte-RenderGraph-Profiling";
            if (data.Payload is not { Count: >= 5 } payload || payload[2] is not long span || payload[4] is not int stage || (!graph && stage is not (8 or 9 or 13 or 14 or 15)))
            {
                return;
            }

            lock (_gate)
            {
                if (data.EventId == 1)
                {
                    _pending[(data.EventSource.Name, span)] = (Stopwatch.GetTimestamp(), Phase, stage);
                }
                else if (data.EventId == 2 && _pending.Remove((data.EventSource.Name, span), out (long Started, string Phase, int Stage) start))
                {
                    (graph ? _graph : _frames).Add(new { phase = start.Phase, stage, milliseconds = Stopwatch.GetElapsedTime(start.Started).TotalMilliseconds, finishedTimestamp = Stopwatch.GetTimestamp() });
                }
            }
        }
    }

    [EventSource(Name = "Lumyte-Maps-Input-Profiling")]
    private sealed class MapInputProfileEvents : EventSource
    {
        internal static readonly MapInputProfileEvents Log = new();

        [Event(1, Level = EventLevel.Informational)]
        public void Phase(string name) => WriteEvent(1, name);
    }
}
