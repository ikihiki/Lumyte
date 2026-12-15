using System.Diagnostics;
using Lumyte.Graphics.Pipelines;
using Xunit;

namespace Lumyte.Graphics.RenderGraph.Tests;

/// <summary>Category-specific test cases.</summary>
public sealed partial class RenderGraphProfilingTests
{
    /// <summary>Uses compile-time correlation after recording on another thread under a different Activity.</summary>
    /// <returns>The asynchronous recording verification.</returns>
    [Trait("Execution", "Integration")]
    [Fact]
    public async Task DelayedRecordRetainsCompileCorrelationAcrossThreadsAsync()
    {
        using var listener = new Capture(0xF);
        var runId = Guid.NewGuid();
        CompiledGraphicsPipeline plan;
        using (var frame = new Activity("profile-frame"))
        {
            frame.SetCustomProperty("Lumyte.Profiling.RunId", runId);
            frame.SetCustomProperty("Lumyte.Profiling.FrameId", 87L);
            frame.Start();
            using Activity logicalChild = new Activity("logical-child").Start();
            var graph = new GraphicsPipelineBuilder();
            graph.AddPass("live", _ => { }).KeepAlive();
            plan = graph.Compile(87);
        }

        await Task.Run(() =>
        {
            using var unrelated = new Activity("unrelated-frame");
            unrelated.SetCustomProperty("Lumyte.Profiling.RunId", Guid.NewGuid());
            unrelated.SetCustomProperty("Lumyte.Profiling.FrameId", 900L);
            unrelated.Start();
            using var commands = new RecordingCommands();
            plan.Record(commands);
            commands.Complete();
            plan.Dispose();
        });
        Entry record = Assert.Single(listener.Entries, entry => entry.Id == 4 && entry.Guid("graphRunId") == plan.Run.RunId && entry.Number("operation") == 2);
        Assert.Equal(runId, record.Guid("profileRunId"));
        Assert.Equal(87, record.Number("frameId"));
        Assert.Equal(1, record.Number("frameMatch"));
    }
}
