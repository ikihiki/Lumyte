using Lumyte.Diagnostics;
using Lumyte.Diagnostics.RenderGraph;
using Lumyte.Graphics.Pipelines;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Lumyte.Graphics.RenderGraph.Tests;

/// <summary>Verifies bounded captures and aggregate monitoring through the existing diagnostic pump.</summary>
public sealed partial class RenderGraphDiagnosticsTests
{
    private static ServiceProvider Build(TestClock clock, bool diagnosticsEnabled = true, bool adapterEnabled = true, Action<RenderGraphDiagnosticOptions>? configure = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton<TimeProvider>(clock);
        services.AddLumyteDiagnostics(options =>
        {
            options.Enabled = diagnosticsEnabled;
            options.TraceSampleRatio = 1;
            options.AllowedMeterNames = [RenderGraphDiagnostics.TelemetryName];
            options.AllowedActivitySourceNames = [RenderGraphDiagnostics.TelemetryName];
            options.AllowedLogCategoryPrefixes = [RenderGraphDiagnostics.TelemetryName];
        });
        services.AddDiagnosticExecutionPoint<BeforeRender>("graphics.before-render");
        services.AddRenderGraphDiagnostics<BeforeRender>(configure: options =>
        {
            options.Enabled = adapterEnabled;
            configure?.Invoke(options);
        });
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
    }

    private static void Compile(RenderGraphDiagnostics observer, string name, long frameId = 0, bool record = false, bool expectCapture = false)
    {
        var graph = new GraphicsPipelineBuilder(name: name, observer: observer);
        graph.AddPass("draw", _ => { }).KeepAlive();
        using CompiledGraphicsPipeline plan = graph.Compile(frameId);
        Assert.Equal(expectCapture, plan.Snapshot is not null);
        if (record)
        {
            using var commands = new RecordingCommands();
            plan.Record(commands);
            commands.Complete();
        }
    }

    private static string Request(IDiagnosticPump<BeforeRender> pump, string name = "")
    {
        DiagnosticOperationResult result = Dispatch(pump, "request-capture", new() { ["graph-name"] = DiagnosticValue.From(name) });
        Assert.Equal("success", result.Status);
        return result.Values!["capture-id"].String!;
    }

    private static DiagnosticOperationResult Capture(IDiagnosticPump<BeforeRender> pump, string id)
        => Dispatch(pump, "get-capture", new() { ["capture-id"] = DiagnosticValue.From(id) });

    private static Dictionary<string, DiagnosticValue> Details(string id, long index = 0)
        => new() { ["capture-id"] = DiagnosticValue.From(id), ["index"] = DiagnosticValue.From(index) };

    private static List<DiagnosticEvent> Drain(DiagnosticTelemetry telemetry)
    {
        var events = new List<DiagnosticEvent>();
        while (telemetry.TryRead(out DiagnosticEvent? item))
        {
            events.Add(item!);
        }

        return events;
    }

    private static DiagnosticOperationResult Dispatch(IDiagnosticPump<BeforeRender> pump, string operation, Dictionary<string, DiagnosticValue>? arguments = null, bool observe = true)
    {
        var request = new DiagnosticRequest("graphics.render-graph", operation, new(Guid.NewGuid(), Guid.NewGuid(), default, "developer", null, default), arguments ?? [], observe ? new HashSet<DiagnosticPermission> { DiagnosticPermission.Observe } : [], long.MaxValue);
        Task<DiagnosticOperationResult> pending = pump.SubmitAsync(request);
        pump.Pump(default, new(TimeSpan.FromSeconds(1), 8));
        Assert.True(pending.IsCompleted);
        return pending.GetAwaiter().GetResult();
    }

    private sealed class BeforeRender;

    private sealed class TestClock : TimeProvider
    {
        private long _ticks;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => _ticks;

        public void Advance(TimeSpan interval) => _ticks += interval.Ticks;
    }
}
