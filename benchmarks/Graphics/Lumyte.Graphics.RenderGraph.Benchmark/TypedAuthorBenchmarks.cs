using BenchmarkDotNet.Attributes;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Benchmarks.Testing;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.RenderGraph.Benchmark.Compilation;

/// <summary>Fresh typed eight-resource stages expose correspondence and child-boundary author work.</summary>
[BenchmarkCategory("Screening", "Comparison", "Diagnostic")]
public class TypedAuthorBenchmarks
{
    private CpuGraphicsDevice _device = null!;
    private IGraphicsBuffer<uint>[] _inputs = null!;

    /// <summary>Gets or sets the authored stage count.</summary>
    [Params(4, 32, 128)]
    public int PassCount { get; set; }

    /// <summary>Gets or sets a value indicating whether every fourth stage is a child boundary.</summary>
    [Params(false, true)]
    public bool SubPipelines { get; set; }

    /// <summary>Creates eight distinct borrowed allocations outside the measured author work.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _device = new();
        _inputs = Enumerable.Range(0, 8).Select(_ => _device.CreateBuffer<uint>(Description())).ToArray();
    }

    /// <summary>Authors all typed stages without compiling or invoking the definition.</summary>
    [Benchmark]
    public void AuthorOnly() => _ = Define();

    /// <summary>Authors, compiles, invokes and compiles the final execution on every call.</summary>
    /// <returns>The value-type execution statistics.</returns>
    [Benchmark]
    public GraphicsPipelineStatistics BuildCompile()
    {
        (GraphicsPipelineTemplateBuilder author, GraphicsValue<Payload> output) = Define();
        using GraphicsPipelineTemplate<IGraphicsBuffer<uint>[], Payload> template = author.Compile<IGraphicsBuffer<uint>[], Payload>(output);
        using var execution = new GraphicsPipelineBuilder(_device);
        execution.Invoke(template, _inputs);
        using CompiledGraphicsPipeline plan = execution.Compile();
        return plan.Statistics;
    }

    /// <summary>Releases inputs after all independently authored definitions are gone.</summary>
    [GlobalCleanup]
    public void Cleanup()
    {
        foreach (IGraphicsBuffer<uint> input in _inputs)
        {
            input.Dispose();
        }

        _device.Dispose();
    }

    private static BufferDesc<uint> Description() => new() { Count = 64, Usage = BufferUsage.CopySource | BufferUsage.CopyDestination };

    private (GraphicsPipelineTemplateBuilder Author, GraphicsValue<Payload> Output) Define()
    {
        var descriptor = GraphicsResourceDescriptor.Buffer(Description());
        GraphicsNativeResourceField<IGraphicsBuffer<uint>[], IGraphicsBuffer<uint>>[] native = Enumerable.Range(0, 8).Select(index => new GraphicsNativeResourceField<IGraphicsBuffer<uint>[], IGraphicsBuffer<uint>>($"native-{index}", descriptor, frame => frame[index], _ => new(TextureState.Undefined, new(PipelineStage.Copy, ResourceAccess.CopyRead)))).ToArray();
        GraphicsResourceField<Payload, IGraphicsBuffer<uint>>[] fields = Enumerable.Range(0, 8).Select(index => new GraphicsResourceField<Payload, IGraphicsBuffer<uint>>($"field-{index}", descriptor, value => value.Resources[index])).ToArray();
        var shape = new GraphicsShape<Payload>(fields);
        var root = new GraphicsStageContract<IGraphicsBuffer<uint>[], Payload>(new(native), shape, fields.Select((field, index) => new GraphicsResourceOrigin(field, GraphicsResourceSource.Field(native[index]))).ToArray(), [], GraphicsStageEffects.None, inputProjection: projection => new(native.Select(field => projection.Resource(field)).ToArray()));
        var contract = new GraphicsStageContract<Payload, Payload>(shape, shape, fields.Select(field => new GraphicsResourceOrigin(field, GraphicsResourceSource.Field(field))).ToArray(), fields.Select(field => new GraphicsResourceAccess(field, GraphicsAccessKind.Read, TextureState.Undefined, new(PipelineStage.Copy, ResourceAccess.CopyRead), GraphicsResourceRange.Whole)).ToArray(), GraphicsStageEffects.None);
        var author = new GraphicsPipelineTemplateBuilder();
        GraphicsValue<Payload> value = author.Input(new GraphicsInputStage<IGraphicsBuffer<uint>[], Payload>(root));
        for (int index = 0; index < PassCount; index++)
        {
            if (SubPipelines && index % 4 == 3)
            {
                value = author.SubPipeline($"child-{index}", value, child => child.Stage("stage", child.Input, new GraphicsRecordingStage<Payload, Payload>(contract, (_, input) => input)));
            }
            else
            {
                value = author.Stage($"stage-{index}", value, new GraphicsRecordingStage<Payload, Payload>(contract, (_, input) => input));
            }
        }

        return (author, value);
    }

    private sealed record Payload(GraphicsResourceValue<IGraphicsBuffer<uint>>[] Resources);
}
