using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;
using Xunit;

namespace Lumyte.Graphics.RenderGraph.Tests;

/// <summary>Checks concrete bound composition through the ordinary execution engine.</summary>
public sealed partial class RenderGraphCompositionTests
{
    /// <summary>Admission consumes a definition once and preserves borrowed ownership.</summary>
    [Fact]
    public void ConcreteImportsAreBoundAndAdmittedOnce()
    {
        var device = new TestDevice();
        using var graph = new RenderGraph(device);
        using var buffer = new TestBuffer();
        RenderGraphBuffer<uint> source = graph.ImportBuffer(buffer, default);
        graph.AddPass("observe", context => Assert.Same(buffer, context.GetBuffer(source)))
            .UseBuffer(source, new(PipelineStage.Copy, ResourceAccess.CopyRead)).KeepAlive();
        using GraphicsBoundPipelineTemplate template = graph.CompileToTemplate();
        graph.Dispose();
        using var foreign = new GraphicsPipelineBuilder(new TestDevice());
        Assert.Throws<ArgumentException>(() => foreign.Invoke(template));
        using var execution = new GraphicsPipelineBuilder(device);
        execution.Invoke(template);
        using CompiledGraphicsPipeline plan = execution.Compile();
        using var second = new GraphicsPipelineBuilder(device);
        Assert.Throws<InvalidOperationException>(() => second.Invoke(template));
        using var commands = new RecordingCommands();
        plan.Record(commands);
        commands.Dispose();
    }

    /// <summary>After preflight, even a failed attempt consumes admission and releases definition retention once.</summary>
    [Fact]
    public void FailedAttemptConsumesBoundDefinition()
    {
        var device = new TestDevice();
        int released = 0;
        var failure = new InvalidOperationException("admission failed");
        using var template = new GraphicsBoundPipelineTemplate(device, (_, _) => throw failure, () => released++);
        using var execution = new GraphicsPipelineBuilder(device);
        Assert.Throws<ArgumentOutOfRangeException>(() => execution.Invoke(template, (GraphicsOutputSelection)(-1)));
        Assert.Equal(0, released);
        Assert.Same(failure, Assert.Throws<InvalidOperationException>(() => execution.Invoke(template)));
        Assert.Equal(1, released);
        Assert.Throws<InvalidOperationException>(() => execution.Invoke(template));
        template.Dispose();
        Assert.Equal(1, released);
    }

    /// <summary>Disposing an unadmitted template closes future admissions.</summary>
    [Fact]
    public void DisposedBoundDefinitionCannotBeAdmitted()
    {
        var device = new TestDevice();
        using var graph = new RenderGraph(device);
        graph.AddPass("observe", _ => { }).KeepAlive();
        GraphicsBoundPipelineTemplate template = graph.CompileToTemplate();
        template.Dispose();
        using var execution = new GraphicsPipelineBuilder(device);
        Assert.Throws<InvalidOperationException>(() => execution.Invoke(template));
    }
}
