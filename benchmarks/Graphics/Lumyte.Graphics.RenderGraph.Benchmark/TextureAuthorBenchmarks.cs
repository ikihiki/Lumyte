using BenchmarkDotNet.Attributes;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Benchmarks.Testing;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.RenderGraph.Benchmark.Compilation;

/// <summary>Fresh public texture declarations expose validation-only author work separately from full compilation.</summary>
[BenchmarkCategory("Screening", "Comparison", "Diagnostic")]
public class TextureAuthorBenchmarks
{
    private CpuGraphicsDevice _device = null!;
    private IGraphicsTexture _source = null!;

    /// <summary>Gets or sets the authored copy count.</summary>
    [Params(4, 32, 128)]
    public int PassCount { get; set; }

    /// <summary>Creates the borrowed concrete input outside the measurement.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _device = new();
        _source = _device.CreateTexture(Description());
    }

    /// <summary>Authors and disposes without compiling or allocating temporary textures.</summary>
    [Benchmark]
    public void AuthorOnly()
    {
        using RenderGraph graph = Define();
    }

    /// <summary>Authors, binds, admits and compiles a new plan on every invocation.</summary>
    /// <returns>The fixed-size compiled statistics.</returns>
    [Benchmark]
    public GraphicsPipelineStatistics BuildCompile()
    {
        using RenderGraph graph = Define();
        using GraphicsBoundPipelineTemplate template = graph.CompileToTemplate();
        using var execution = new GraphicsPipelineBuilder(_device);
        execution.Invoke(template);
        using CompiledGraphicsPipeline plan = execution.Compile();
        return plan.Statistics;
    }

    /// <summary>Releases the input after all fresh owners were discarded.</summary>
    [GlobalCleanup]
    public void Cleanup()
    {
        _source.Dispose();
        _device.Dispose();
    }

    private static TextureDesc Description() => new() { Width = 4, Height = 4, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.CopySource | TextureUsage.CopyDestination | TextureUsage.Sampled };

    private RenderGraph Define()
    {
        var graph = new RenderGraph(_device);
        RenderGraphTexture previous = graph.ImportTexture(_source, TextureState.CopySource, new(PipelineStage.Copy, ResourceAccess.CopyRead));
        for (int index = 0; index < PassCount; index++)
        {
            RenderGraphTexture input = previous;
            RenderGraphTexture output = graph.CreateTexture(Description(), $"copy-{index}");
            graph.AddPass($"copy-{index}", context => context.Commands.CopyTexture(new() { Texture = context.GetTexture(input), Width = 4, Height = 4 }, new() { Texture = context.GetTexture(output), Width = 4, Height = 4 }))
                .UseTexture(input, TextureState.CopySource, new(PipelineStage.Copy, ResourceAccess.CopyRead))
                .UseTexture(output, TextureState.CopyDestination, new(PipelineStage.Copy, ResourceAccess.CopyWrite));
            previous = output;
        }

        graph.ExportTexture(previous, TextureState.Sampled, new(PipelineStage.FragmentShader, ResourceAccess.ShaderRead));
        return graph;
    }
}
