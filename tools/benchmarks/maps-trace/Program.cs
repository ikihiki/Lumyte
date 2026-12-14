using System.Text.Json;
using Microsoft.Diagnostics.Tracing;
using Microsoft.Diagnostics.Tracing.Etlx;

string input = Path.GetFullPath(args[0]);
string output = Path.GetFullPath(args[1]);
string converted = Path.ChangeExtension(input, ".etlx");
if (!File.Exists(converted) || File.GetLastWriteTimeUtc(converted) < File.GetLastWriteTimeUtc(input))
    TraceLog.CreateFromEventPipeDataFile(input, converted, new TraceLogOptions { KeepAllEvents = true });
using var log = new TraceLog(converted);
double selectedStart = 0, selectedEnd = double.MaxValue;
if (args.Length > 2)
{
    bool found = false;
    foreach (TraceEvent ev in log.Events)
    {
        if (ev.ProviderName != "Lumyte-Maps-Input-Profiling" || ev.EventName != "Phase") continue;
        if (found) { selectedEnd = ev.TimeStampRelativeMSec; break; }
        if (ev.PayloadByName("name")?.ToString() == args[2]) { selectedStart = ev.TimeStampRelativeMSec; found = true; }
    }
    if (!found || selectedEnd == double.MaxValue) throw new InvalidOperationException("Requested complete input phase was not found.");
}
var fillFrames = new List<object>();
var gcPauses = new List<double>();
double? gcSuspended = null;
string? gcReason = null;
var inventory = new Dictionary<string, long>();
var examples = new Dictionary<string, Dictionary<string, string?>>();
var begins = new Dictionary<(string Provider, long Span), (int Stage, double Start, int Thread)>();
var stages = new Dictionary<string, List<double>>();
var counters = new Dictionary<string, long>();
var managedSelf = new Dictionary<string, long>();
var managedNearest = new Dictionary<string, long>();
var managedInclusive = new Dictionary<string, long>();
var externalNearest = new Dictionary<string, long>();
var allocations = new Dictionary<string, long>();
var allocationCallers = new Dictionary<string, long>();
var frameBegins = new Dictionary<(Guid Run, long Frame), double>();
var completedFrames = new List<(double Time, double Duration)>();
var phaseMarkers = new List<(string Name, double Time)>();
long accepted = 0, managed = 0, external = 0;
double start = double.MaxValue, end = 0;
foreach (TraceEvent ev in log.Events)
{
    if (ev.TimeStampRelativeMSec < selectedStart || ev.TimeStampRelativeMSec >= selectedEnd) continue;
    string name = ev.ProviderName + "/" + ev.EventName;
    inventory[name] = inventory.GetValueOrDefault(name) + 1;
    start = Math.Min(start, ev.TimeStampRelativeMSec);
    end = Math.Max(end, ev.TimeStampRelativeMSec);
    bool lumyte = ev.ProviderName.StartsWith("Lumyte-", StringComparison.Ordinal);
    if (ev.ProviderName == "Lumyte-Maps-Fill-Preview" && ev.EventName == "Frame")
    {
        using var json = JsonDocument.Parse(ev.PayloadByName("json")!.ToString()!);
        fillFrames.Add(new { time = ev.TimeStampRelativeMSec, measurements = json.RootElement.Clone() });
    }
    if (ev.ProviderName == "Microsoft-Windows-DotNETRuntime")
    {
        if (ev.EventName.Contains("SuspendEEStart"))
        {
            gcSuspended = ev.TimeStampRelativeMSec;
            gcReason = ev.PayloadNames.Contains("Reason") ? ev.PayloadByName("Reason")?.ToString() : null;
        }
        if (ev.EventName.Contains("RestartEEStop") && gcSuspended is { } pauseStart)
        {
            if (gcReason == "SuspendForGC") gcPauses.Add(ev.TimeStampRelativeMSec - pauseStart);
            gcSuspended = null;
        }
    }
    if (ev.ProviderName == "Lumyte-Maps-Input-Profiling" && ev.EventName == "Phase")
        phaseMarkers.Add((ev.PayloadByName("name")?.ToString() ?? "unknown", ev.TimeStampRelativeMSec));
    if (lumyte && !examples.ContainsKey(name))
        examples[name] = ev.PayloadNames.ToDictionary(n => n, n => ev.PayloadByName(n)?.ToString());
    if (lumyte && ev.EventName == "StageBegin")
        begins[(ev.ProviderName, Long(ev, "spanId"))] = ((int)Long(ev, "stage"), ev.TimeStampRelativeMSec, ev.ThreadID);
    else if (lumyte && ev.EventName == "StageEnd" && begins.Remove((ev.ProviderName, Long(ev, "spanId")), out var began))
    {
        string stage = ev.ProviderName + "/" + began.Stage;
        if (!stages.TryGetValue(stage, out var values)) stages[stage] = values = [];
        values.Add(ev.TimeStampRelativeMSec - began.Start);
    }
    else if (lumyte && ev.EventName == "StageCounter")
    {
        string key = ev.ProviderName + "/" + Long(ev, "stage") + "/" + Long(ev, "counterId");
        counters[key] = counters.GetValueOrDefault(key) + Long(ev, "value");
    }
    else if (ev.ProviderName == "Lumyte-UI-Application-Profiling" && ev.EventName == "FrameAccepted")
    {
        accepted++;
        frameBegins[((Guid)ev.PayloadByName("profileRunId"), Long(ev, "frameId"))] = ev.TimeStampRelativeMSec;
    }
    else if (ev.ProviderName == "Lumyte-UI-Application-Profiling" && ev.EventName == "FrameFinished"
        && frameBegins.Remove(((Guid)ev.PayloadByName("profileRunId"), Long(ev, "frameId")), out double frameStart))
        completedFrames.Add((ev.TimeStampRelativeMSec, ev.TimeStampRelativeMSec - frameStart));
    else if (ev.ProviderName == "Microsoft-DotNETCore-SampleProfiler")
    {
        List<string> stack = Stack(ev);
        string nearest = stack.FirstOrDefault(n => n.StartsWith("Lumyte.", StringComparison.Ordinal)) ?? "[no Lumyte frame]";
        if (ev.PayloadByName("Type")?.ToString() == "Managed")
        {
            managed++;
            Add(managedSelf, stack.FirstOrDefault() ?? "[stackless]", 1);
            Add(managedNearest, nearest, 1);
            foreach (string method in stack.Where(n => n.StartsWith("Lumyte.", StringComparison.Ordinal)).Distinct())
                Add(managedInclusive, method, 1);
        }
        else { external++; Add(externalNearest, nearest, 1); }
    }
    else if (ev.ProviderName == "Microsoft-Windows-DotNETRuntime" && ev.EventName.Contains("AllocationTick", StringComparison.Ordinal))
    {
        long bytes = Long(ev, "AllocationAmount64");
        Add(allocations, ev.PayloadByName("TypeName")?.ToString() ?? "unknown", bytes);
        Add(allocationCallers, Stack(ev).FirstOrDefault(n => n.StartsWith("Lumyte.", StringComparison.Ordinal)) ?? "[no Lumyte frame]", bytes);
    }
}
double[] finished = completedFrames.Select(f => f.Time).Order().ToArray();
double[] intervals = finished.Zip(finished.Skip(1), (a, b) => b - a).ToArray();
var result = new
{
    input, log.EventsLost, startMilliseconds = start, endMilliseconds = end,
    selectedPhase = args.Length > 2 ? args[2] : "all", fillFrames, gcPauses = Summary(gcPauses.ToArray()),
    frameAccepted = accepted, frameCompleted = completedFrames.Count,
    completedFrameIntervals = Summary(intervals),
    frameWall = Summary(completedFrames.Select(f => f.Duration).ToArray()),
    inputPhases = phaseMarkers.Zip(phaseMarkers.Skip(1), (a, b) => new
    {
        phase = a.Name, startMilliseconds = a.Time, endMilliseconds = b.Time,
        completedFrames = completedFrames.Count(f => f.Time >= a.Time && f.Time < b.Time),
        frameWall = Summary(completedFrames.Where(f => f.Time - f.Duration >= a.Time && f.Time < b.Time).Select(f => f.Duration).ToArray()),
    }),
    stages = stages.OrderByDescending(p => p.Value.Sum()).Select(p => new { p.Key, values = Summary(p.Value.ToArray()) }),
    counters,
    sampledThreadTime = new { managedSamples = managed, externalSamples = external, managedSelf = Top(managedSelf), managedNearest = Top(managedNearest), managedInclusive = Top(managedInclusive), externalNearest = Top(externalNearest) },
    estimatedAllocationBytes = allocations.Values.Sum(), allocationTypes = Top(allocations), allocationCallers = Top(allocationCallers),
    inventory, examples,
};
File.WriteAllText(output, JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine($"frames={completedFrames.Count}; managed samples={managed}; lost={log.EventsLost}; estimated allocations={allocations.Values.Sum()}");

static long Long(TraceEvent ev, string field) => Convert.ToInt64(ev.PayloadByName(field));
static void Add(Dictionary<string, long> values, string key, long value) => values[key] = values.GetValueOrDefault(key) + value;
static object Top(Dictionary<string, long> values) => values.OrderByDescending(p => p.Value).Take(40).Select(p => new { p.Key, p.Value }).ToArray();
static object Summary(double[] values)
{
    Array.Sort(values);
    return new { count = values.Length, sum = values.Sum(), mean = values.Length == 0 ? 0 : values.Average(), p50 = values.Length == 0 ? 0 : values[(values.Length - 1) / 2], p95 = values.Length == 0 ? 0 : values[(int)((values.Length - 1) * 0.95)], max = values.Length == 0 ? 0 : values[^1] };
}
static List<string> Stack(TraceEvent ev)
{
    var frames = new List<string>();
    for (TraceCallStack? stack = ev.CallStack(); stack is not null && frames.Count < 160; stack = stack.Caller)
        frames.Add(stack.CodeAddress.FullMethodName);
    return frames;
}
