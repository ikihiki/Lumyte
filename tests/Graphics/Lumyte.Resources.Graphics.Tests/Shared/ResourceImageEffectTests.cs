using System.Threading.Channels;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Hosting;
using Lumyte.Graphics.ImageEffects;
using Lumyte.Graphics.Pipelines;
using Lumyte.Memory.DependencyInjection;
using Lumyte.Resources.DependencyInjection;
using Lumyte.Resources.Graphics.ImageEffects;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using RenderGraphBuilder = Lumyte.Graphics.Pipelines.GraphicsPipelineBuilder;

namespace Lumyte.Resources.Graphics.Tests;

/// <summary>Verifies managed effects retain a coherent shader pair through preparation and GPU use.</summary>
public sealed partial class ResourceImageEffectTests
{
    private static ServiceProvider CreateProvider(GraphicsTestState state, MutableShaderSource? source = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton(state);
        services.AddMemoryManagement();
        services.AddGraphicsDevice<TestFactory>(ServiceLifetime.Singleton);
        if (source is null)
        {
            services.AddResources(builder => builder.UseSource<UnusedSource>().AddImageEffects());
        }
        else
        {
            services.AddSingleton(source);
            services.UseGraphicsShaders<ImageEffectShaderResource>(new("fullscreen"), new("effects"));
            services.AddResources(builder => builder.UseSource<MutableShaderSource>()
                .AddSourcePipeline<ShaderArtifact, ShaderArtifactStage>()
                .AddImageEffects()
                .ConfigureHotReload(new() { DebounceDelay = TimeSpan.Zero, MaximumBatchDelay = TimeSpan.FromMilliseconds(10) }));
        }

        services.AddResourceGraphics();
        return services.BuildServiceProvider();
    }

    private static EffectImage Source(RenderGraphBuilder graph) => new(
        graph.CreateTexture(new() { Width = 4, Height = 4, Format = TextureFormat.Rgba16Float, Usage = TextureUsage.Sampled | TextureUsage.RenderAttachment }),
        new(0, 0, 4, 4),
        EffectColorSemantic.DisplayLinear);

    private static void AssertRevision(ImageEffectShaders shaders, byte revision)
    {
        Assert.Equal(revision, Assert.Single(shaders.Fullscreen.GetTarget(ShaderTarget.Wgsl).Code));
        Assert.Equal(revision, Assert.Single(shaders.Effects.GetTarget(ShaderTarget.Wgsl).Code));
    }

    private static TestShader[] LiveModules(TestDevice device, ImageEffectShaders shaders)
        => [
            Assert.Single(device.Shaders, shader => !shader.Disposed && ReferenceEquals(shader.Artifact, shaders.Fullscreen)),
            Assert.Single(device.Shaders, shader => !shader.Disposed && ReferenceEquals(shader.Artifact, shaders.Effects)),
        ];

    private static void RecordPreparation(CompiledGraphicsPipeline plan)
    {
        using var commands = new TestGraphCommands();
        plan.Record(commands);
    }

    private sealed class LayerImports(RenderGraphBuilder graph)
    {
        internal ImageEffectsPipelineContext Effects { get; } = graph.GetExtension<ImageEffectsPipelineContext>();

        internal ResourceRenderGraphImports Resources { get; } = graph.ImportResources();

        internal EffectImage Append(FixedResource resource, List<ImageEffectShaders> inspected, EffectImage source)
        {
            using var layer = new ImageEffectSubgraph(graph, source);
            return layer.AppendEffect(new OwningEffect(resource, inspected), layer.Source);
        }
    }

    private sealed record OwningEffect(FixedResource Resource, List<ImageEffectShaders> Inspected) : ImageEffectDefinition
    {
        public override int InputCount => 1;

        public override EffectPixelRect GetOutputBounds(ReadOnlySpan<EffectPixelRect> inputs) => inputs[0];

        public override EffectPixelRect GetRequiredInputBounds(int inputIndex, EffectPixelRect output) => output;

        public override EffectTemplateImage DeclarePasses(EffectTemplateContext context, Lumyte.Graphics.Pipelines.GraphicsPipelineTemplateBuilder plan, ReadOnlySpan<EffectTemplateImage> inputs)
        {
            context.Prepare(plan, owner =>
            {
                Inspected.Add(Assert.IsType<ImageEffectShaders>(owner.Shaders));
                owner.Own(Resource);
            });
            return inputs[0];
        }
    }

    private sealed class FixedResource(bool failOnce = false) : IDisposable
    {
        internal int DisposeCount { get; private set; }

        public void Dispose()
        {
            DisposeCount++;
            if (failOnce && DisposeCount == 1)
            {
                throw new InvalidOperationException("Injected effect cleanup failure.");
            }
        }
    }

    private sealed record FailingEffect(FixedResource Resource, Exception Failure) : ImageEffectDefinition
    {
        public override int InputCount => 1;

        public override EffectPixelRect GetOutputBounds(ReadOnlySpan<EffectPixelRect> inputs) => inputs[0];

        public override EffectPixelRect GetRequiredInputBounds(int inputIndex, EffectPixelRect output) => output;

        public override EffectTemplateImage DeclarePasses(EffectTemplateContext context, Lumyte.Graphics.Pipelines.GraphicsPipelineTemplateBuilder plan, ReadOnlySpan<EffectTemplateImage> inputs)
        {
            context.Prepare(plan, owner =>
            {
                owner.Own(Resource);
                throw Failure;
            });
            return inputs[0];
        }
    }

    private sealed class UnusedSource : IResourceSource
    {
        internal int OpenCount { get; private set; }

        public ValueTask<ResourceSourceSnapshot> OpenSnapshotAsync(ResourceId id, CancellationToken cancellationToken = default)
        {
            OpenCount++;
            throw new InvalidOperationException("Embedded effects must not read the application source.");
        }

        public ValueTask<string?> GetRevisionAsync(ResourceId id, CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("Embedded effects must not query the application source.");
    }

    private sealed class MutableShaderSource : IResourceSource, IResourceChangeSource
    {
        private readonly Channel<ResourceSourceChange> _changes = Channel.CreateUnbounded<ResourceSourceChange>();
        private int _revision = 1;

        public IResourceChangeSource Changes => this;

        internal Action? BeforeRevisionCheck { get; set; }

        public ValueTask<ResourceSourceSnapshot> OpenSnapshotAsync(ResourceId id, CancellationToken cancellationToken = default)
            => new(new ShaderSnapshot(id, Volatile.Read(ref _revision)));

        public ValueTask<string?> GetRevisionAsync(ResourceId id, CancellationToken cancellationToken = default)
        {
            BeforeRevisionCheck?.Invoke();
            return new(Volatile.Read(ref _revision).ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        public IAsyncEnumerable<ResourceSourceChange> WatchAsync(CancellationToken cancellationToken = default)
            => _changes.Reader.ReadAllAsync(cancellationToken);

        internal void Change(int revision)
        {
            Volatile.Write(ref _revision, revision);
            Assert.True(_changes.Writer.TryWrite(ResourceSourceChange.Rescan));
        }
    }

    private sealed class ShaderSnapshot(ResourceId id, int revision) : ResourceSourceSnapshot
    {
        private readonly byte[] _binary = ShaderArtifact.PackTarget(
            ShaderTarget.Wgsl, id.Value == "fullscreen" ? ShaderStage.Vertex : ShaderStage.Fragment, "main", "test", [(byte)revision], "{}").GetBinary();

        public override ResourceId Id => id;

        public override string Revision => revision.ToString(System.Globalization.CultureInfo.InvariantCulture);

        public override long? Length => _binary.Length;

        public override bool CanReadRange => false;

        public override ValueTask<Stream> OpenReadAsync(long offset = 0, long? length = null, CancellationToken cancellationToken = default)
            => new(new MemoryStream(_binary, writable: false));

        public override ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
