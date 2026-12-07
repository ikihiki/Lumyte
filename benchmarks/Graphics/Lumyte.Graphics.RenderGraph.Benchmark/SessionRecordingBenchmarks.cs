using BenchmarkDotNet.Attributes;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Benchmarks.Testing;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.RenderGraph.Benchmark;

/// <summary>Compares identical CPU-only sampled-resource recordings, including table materialization.</summary>
[MemoryDiagnoser]
[BenchmarkCategory("Screening", "Comparison")]
public class SessionRecordingBenchmarks
{
    private CpuGraphicsDevice _device = null!;
    private IGraphicsTexture _texture = null!;
    private GraphicsPipelineTemplate<GraphicsStateInput<IGraphicsTexture>, Sample> _template = null!;
    private GraphicsPipelineSession _session = null!;

    /// <summary>Creates one immutable template and borrowed input outside measurement.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _device = new();
        TextureDesc description = new() { Width = 16, Height = 16, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.Sampled };
        _texture = _device.CreateTexture(description);
        var descriptor = GraphicsResourceDescriptor.Texture(description);
        var native = new GraphicsNativeResourceField<GraphicsStateInput<IGraphicsTexture>, IGraphicsTexture>("source", descriptor, frame => frame.Input, _ => new(TextureState.Sampled, new(PipelineStage.FragmentShader, ResourceAccess.ShaderRead)));
        var field = new GraphicsResourceField<Sample, IGraphicsTexture>("image", descriptor, sample => sample.Image);
        var shape = new GraphicsShape<Sample>([field]);
        var root = new GraphicsStageContract<GraphicsStateInput<IGraphicsTexture>, Sample>(new([native]), shape, [new(field, GraphicsResourceSource.Field(native))], [], GraphicsStageEffects.None, inputProjection: projection => new(projection.Resource(native)));
        TextureViewDesc view = new() { MipLevelCount = 1, ArrayLayerCount = 1 };
        var contract = new GraphicsStageContract<Sample, Sample>(shape, shape, [new(field, GraphicsResourceSource.Field(field))], [new(field, GraphicsAccessKind.Read, TextureState.Sampled, new(PipelineStage.FragmentShader, ResourceAccess.ShaderRead), new(view))], GraphicsStageEffects.None, references: [GraphicsReferenceRequirement.Texture(field, view)]);
        var author = new GraphicsPipelineTemplateBuilder();
        GraphicsValue<Sample> input = author.Input(new GraphicsInputStage<GraphicsStateInput<IGraphicsTexture>, Sample>(root));
        GraphicsValue<Sample> output = author.Stage("sample", input, new GraphicsRecordingStage<Sample, Sample>(contract, (_, sample) => sample));
        _template = author.Compile<GraphicsStateInput<IGraphicsTexture>, Sample>(output);
        _session = new(_device, new GraphicsSessionLayoutBuilder().Build(), new());
    }

    /// <summary>Records and retires a fresh independent graph and native table.</summary>
    /// <returns>The asynchronous recording operation.</returns>
    [Benchmark(Baseline = true)]
    public async ValueTask BaselineAsync()
    {
        using var builder = new GraphicsPipelineBuilder(_device);
        builder.Invoke(_template, new(_texture, null!));
        using CompiledGraphicsPipeline plan = builder.Compile();
        using IGraphicsCommandBuffer commands = _device.CreateCommandBuffer(new());
        await plan.RecordAsync(commands);
    }

    /// <summary>Records into a serial session retaining the table, registrations and view.</summary>
    /// <returns>The asynchronous recording operation.</returns>
    [Benchmark]
    public async ValueTask RetainedAsync()
    {
        using IGraphicsCommandBuffer commands = _device.CreateCommandBuffer(new());
        await _session.RecordAsync(_template, _texture, commands);
    }

    /// <summary>Releases all owners after every recorded command has been discarded.</summary>
    /// <returns>The asynchronous retirement operation.</returns>
    [GlobalCleanup]
    public async ValueTask CleanupAsync()
    {
        await _session.DisposeAsync();
        _template.Dispose();
        _texture.Dispose();
        _device.Dispose();
    }

    private sealed record Sample(GraphicsResourceValue<IGraphicsTexture> Image);
}
