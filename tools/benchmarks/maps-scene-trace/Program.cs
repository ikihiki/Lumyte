using System.Text.Json;
using Microsoft.Diagnostics.Tracing;
using Microsoft.Diagnostics.Tracing.Etlx;

string input = Path.GetFullPath(args[0]), output = Path.GetFullPath(args[1]);
string etlx = Path.ChangeExtension(input, ".etlx");
if (!File.Exists(etlx)) TraceLog.CreateFromEventPipeDataFile(input, etlx, new TraceLogOptions { KeepAllEvents = true });
using var log = new TraceLog(etlx);
if (log.EventsLost != 0) throw new InvalidOperationException($"Trace lost {log.EventsLost} events; repeat collection with a larger buffer.");
if (args.Length > 2 && args[2] == "allocations") { AllocationAnalysis.Run(log, input, output); return; }
var frames = new List<Frame>();
var pending = new Dictionary<(string Phase, int Index), Frame>();
var stages = new Dictionary<long, (int Stage, double Start)>();
var spans = new List<(int Stage, double Start, double End)>();
var controls = new Dictionary<long,(int Operation,double Start)>();
var controlSpans = new List<(int Stage,double Start,double End)>();
var inventory = new Dictionary<string, long>();
var examples = new Dictionary<string, Dictionary<string, string?>>();
foreach (TraceEvent ev in log.Events)
{
    string key = ev.ProviderName + "/" + ev.EventName;
    if (ev.ProviderName is "Lumyte-Maps-Scene-Profiling" or "Lumyte-RenderGraph-Profiling" || ev.ProviderName.Contains("SampleProfiler"))
    {
        inventory[key] = inventory.GetValueOrDefault(key) + 1;
        if (!examples.ContainsKey(key)) examples[key] = ev.PayloadNames.ToDictionary(n => n, n => ev.PayloadByName(n)?.ToString());
    }
    if (ev.ProviderName == "Lumyte-Maps-Scene-Profiling" && ev.EventName != "Phase")
    {
        var id = (ev.PayloadByName("phase")!.ToString()!, Convert.ToInt32(ev.PayloadByName("index")));
        if (ev.EventName == "FrameBegin") pending[id] = new Frame(id.Item1, id.Item2, ev.TimeStampRelativeMSec);
        else if (pending.TryGetValue(id, out var frame))
        {
            if (ev.EventName == "RenderBegin") frame.RenderStart = ev.TimeStampRelativeMSec;
            else if (ev.EventName == "RenderEnd") frame.RenderEnd = ev.TimeStampRelativeMSec;
            else if (ev.EventName == "FrameEnd") { frame.End = ev.TimeStampRelativeMSec; frames.Add(frame); pending.Remove(id); }
        }
    }
    if (ev.ProviderName == "Lumyte-RenderGraph-Profiling")
    {
        if (ev.EventName == "GraphRelation") { controls[Convert.ToInt64(ev.PayloadByName("rootSpanId"))] = (Convert.ToInt32(ev.PayloadByName("operation")),ev.TimeStampRelativeMSec); continue; }
        if (ev.EventName == "GraphOperationResult") { if(controls.Remove(Convert.ToInt64(ev.PayloadByName("rootSpanId")),out var c))controlSpans.Add((c.Operation,c.Start,ev.TimeStampRelativeMSec)); continue; }
        long id = Convert.ToInt64(ev.PayloadByName("spanId"));
        if (ev.EventName == "StageBegin") stages[id] = (Convert.ToInt32(ev.PayloadByName("stage")), ev.TimeStampRelativeMSec);
        else if (ev.EventName == "StageEnd" && stages.Remove(id, out var begin)) spans.Add((begin.Stage, begin.Start, ev.TimeStampRelativeMSec));
    }
}
frames.Sort((a,b) => a.Start.CompareTo(b.Start));
if (frames.Count == 0) throw new InvalidOperationException("No complete scene frame markers");
if (frames.Any(f => f.RenderStart < f.Start || f.RenderEnd <= f.RenderStart || f.End < f.RenderEnd)) throw new InvalidOperationException("Incomplete or invalid render markers");
var groups = frames.Select(f => f.Phase).Distinct().ToDictionary(p => p, p => new Group(p));
var timestamps = new Dictionary<int, double>();
var intervals = new List<double>();
double? gcStart = null;
var gcPauses = new List<(double Start,double End)>();
foreach (TraceEvent ev in log.Events)
{
    double time = ev.TimeStampRelativeMSec;
    if (ev.ProviderName == "Microsoft-Windows-DotNETRuntime")
    {
        if (ev.EventName.Contains("SuspendEEStart") && ev.PayloadByName("Reason")?.ToString() == "SuspendForGC") gcStart = time;
        if (ev.EventName.Contains("RestartEEStop") && gcStart is {} begin) { gcPauses.Add((begin,time)); gcStart = null; }
    }
    Frame? frame = FindFrame(frames, time);
    if (frame is null) continue;
    Group g = groups[frame.Phase];
    if (ev.ProviderName == "Microsoft-DotNETCore-SampleProfiler")
    {
        if (timestamps.TryGetValue(ev.ThreadID, out double previous) && time - previous is > 1 and < 30) intervals.Add(time - previous);
        timestamps[ev.ThreadID] = time;
        var stack = new List<string>();
        for (TraceCallStack? call = ev.CallStack(); call is not null && stack.Count < 256; call = call.Caller) stack.Add(call.CodeAddress.FullMethodName);
        string nearest = stack.FirstOrDefault(n => n.StartsWith("Lumyte.", StringComparison.Ordinal)) ?? "[no Lumyte frame]";
        if (ev.PayloadByName("Type")?.ToString() != "Managed") { g.External++; Add(g.ExternalNearest, nearest, 1); continue; }
        g.Managed++;
        Add(g.Self, stack.FirstOrDefault() ?? "[stackless]", 1);
        Add(g.Nearest, nearest, 1);
        foreach (string method in stack.Distinct()) Add(g.Inclusive, method, 1);
        if (time >= frame.RenderStart && time <= frame.RenderEnd)
        {
            g.RenderManaged++;
            Add(g.RenderSelf, stack.FirstOrDefault() ?? "[stackless]", 1);
            foreach (string method in stack.Distinct()) Add(g.RenderInclusive, method, 1);
        }
        else
        {
            g.OutsideRenderManaged++;
            Add(g.OutsideRenderSelf, stack.FirstOrDefault() ?? "[stackless]", 1);
            foreach (string method in stack.Distinct()) Add(g.OutsideRenderInclusive, method, 1);
        }
    }
    else if (ev.ProviderName == "Microsoft-Windows-DotNETRuntime" && ev.EventName.Contains("AllocationTick"))
    {
        long bytes = Convert.ToInt64(ev.PayloadByName("AllocationAmount64"));
        string type = ev.PayloadByName("TypeName")?.ToString() ?? "unknown";
        var allocationStack = new List<string>();
        for (TraceCallStack? call = ev.CallStack(); call is not null && allocationStack.Count < 256; call = call.Caller) allocationStack.Add(call.CodeAddress.FullMethodName);
        string context = allocationStack.Any(m => m.Contains("UnicodeMtsdfBlock2D.Generate")) ? "mtsdf-worker"
            : allocationStack.Any(m => m.StartsWith("Lumyte.Graphics.Pipelines.", StringComparison.Ordinal)) ? "scene-render"
            : allocationStack.Any(m => m.StartsWith("Lumyte.Maps.MapSession", StringComparison.Ordinal) || m.StartsWith("Lumyte.Maps.MapDrawingScene2D", StringComparison.Ordinal)) ? "map-update" : "other/unattributed";
        Add(g.AllocationContexts, context, bytes);
        string site = string.Join(" <- ", allocationStack.Where(m => m.StartsWith("Lumyte.", StringComparison.Ordinal)).Take(3));
        Add(g.AllocationSites, context + " | " + type + " | " + site, bytes);
        Add(g.Allocations, type, bytes);
        Add(time >= frame.RenderStart && time <= frame.RenderEnd ? g.RenderAllocations : g.OutsideRenderAllocations, type, bytes);
    }
}
intervals.Sort();
double interval = intervals.Count > 0 ? intervals[intervals.Count/2] : 0;
var result = new {
    input, log.EventsLost, samplingIntervalMedianMs = interval, inventory, examples,
    phases = groups.Values.Select(g => {
        var selected = frames.Where(f => f.Phase == g.Phase).ToArray();
        return new {
            phase = g.Phase, frames = selected.Length,
            frameWall = Summary(selected.Select(f => f.End - f.Start)), renderWall = Summary(selected.Select(f => f.RenderEnd - f.RenderStart)),
            commandReadyWall = Summary(selected.Select(f => spans.Where(s => s.Stage == 5 && s.Start >= f.RenderStart && s.End <= f.RenderEnd).Select(s => s.End - f.RenderStart).DefaultIfEmpty(double.NaN).Min()).Where(double.IsFinite)),
            beforeRenderWall = Summary(selected.Select(f => f.RenderStart - f.Start)),
            declarationWall = Summary(selected.Select(f => controlSpans.Where(s => s.Stage == 1 && s.Start >= f.RenderStart && s.End <= f.RenderEnd).Select(s => s.Start - f.RenderStart).DefaultIfEmpty(double.NaN).Min()).Where(double.IsFinite)),
            graphOperations = controlSpans.Where(s => selected.Any(f => s.Start >= f.RenderStart && s.End <= f.RenderEnd)).GroupBy(s => s.Stage).Select(s => new { operation = s.Key, duration = Summary(s.Select(v => v.End-v.Start)) }),
            g.Managed, g.External, g.RenderManaged, g.OutsideRenderManaged,
            renderGcPauseMs = gcPauses.Sum(p => selected.Sum(f => Math.Max(0, Math.Min(f.RenderEnd,p.End)-Math.Max(f.RenderStart,p.Start)))),
            gcPauseMs = gcPauses.Sum(p => selected.Sum(f => Math.Max(0, Math.Min(f.End,p.End)-Math.Max(f.Start,p.Start)))),
            managedSelf = Top(g.Self), managedNearest = Top(g.Nearest), managedInclusive = Top(g.Inclusive),
            renderSelf = Top(g.RenderSelf), renderInclusive = Top(g.RenderInclusive), externalNearest = Top(g.ExternalNearest),
            outsideRenderSelf = Top(g.OutsideRenderSelf), outsideRenderInclusive = Top(g.OutsideRenderInclusive),
            renderAllocatedBytes = g.RenderAllocations.Values.Sum(), outsideRenderAllocatedBytes = g.OutsideRenderAllocations.Values.Sum(),
            renderAllocations = g.RenderAllocations.OrderByDescending(p => p.Value).Take(40).Select(p=>new{type=p.Key,bytes=p.Value}),
            outsideRenderAllocations = g.OutsideRenderAllocations.OrderByDescending(p => p.Value).Take(40).Select(p=>new{type=p.Key,bytes=p.Value}),
            allocationContexts = g.AllocationContexts,
            allocationSites = g.AllocationSites.OrderByDescending(p=>p.Value).Take(80).Select(p=>new{site=p.Key,bytes=p.Value}),
            estimatedAllocatedBytes = g.Allocations.Values.Sum(), allocations = g.Allocations.OrderByDescending(p => p.Value).Take(40).Select(p => new { type = p.Key, bytes = p.Value }),
            graphStages = spans.Where(s => selected.Any(f => s.Start >= f.Start && s.End <= f.End)).GroupBy(s => s.Stage).Select(s => new { stage = s.Key, duration = Summary(s.Select(v => v.End-v.Start)) })
        };
    })
};
File.WriteAllText(output, JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine($"frames={frames.Count}; samples={groups.Values.Sum(g=>g.Managed)}; lost={log.EventsLost}; interval={interval:F3}ms");

static Frame? FindFrame(List<Frame> frames, double t) {
    int lo=0,hi=frames.Count-1;
    while(lo<=hi){int mid=(lo+hi)/2; var f=frames[mid]; if(t<f.Start)hi=mid-1;else if(t>f.End)lo=mid+1;else return f;}
    return null;
}
static void Add(Dictionary<string,long> d,string key,long value)=>d[key]=d.GetValueOrDefault(key)+value;
static object Top(Dictionary<string,long> d)=>d.OrderByDescending(p=>p.Value).Take(200).Select(p=>new{method=p.Key,samples=p.Value}).ToArray();
static object Summary(IEnumerable<double> values){var a=values.Order().ToArray();return new{count=a.Length,sum=a.Sum(),mean=a.Length==0?0:a.Average(),p50=a.Length==0?0:a[(a.Length-1)/2],p95=a.Length==0?0:a[(int)((a.Length-1)*.95)]};}
sealed class Frame(string phase,int index,double start){public string Phase=phase;public int Index=index;public double Start=start,End,RenderStart,RenderEnd;}
sealed class Group(string phase){public string Phase=phase;public long Managed,External,RenderManaged,OutsideRenderManaged;public Dictionary<string,long> OutsideRenderSelf=[],OutsideRenderInclusive=[],RenderAllocations=[],OutsideRenderAllocations=[],AllocationContexts=[],AllocationSites=[];public Dictionary<string,long> Self=[],Nearest=[],Inclusive=[],RenderSelf=[],RenderInclusive=[],ExternalNearest=[],Allocations=[];}
