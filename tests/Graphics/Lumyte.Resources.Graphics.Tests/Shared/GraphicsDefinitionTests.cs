using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Hosting;
using Lumyte.Memory.DependencyInjection;
using Lumyte.Resources.DependencyInjection;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Lumyte.Resources.Graphics.Tests;

/// <summary>Checks keyed definitions, native compilation options, dependency ownership and arbitrary composite outputs.</summary>
public sealed partial class GraphicsDefinitionTests
{
    private static readonly ResourceKey<GraphicsResource<IGraphicsShader>> _vertex = new("shared-vertex");
    private static readonly ResourceKey<GraphicsResource<IGraphicsShader>> _fragment = new("shared-fragment");
    private static readonly ResourceKey<GraphicsResource<IGraphicsPipeline>> _first = new("first");
    private static readonly ResourceKey<GraphicsResource<IGraphicsPipeline>> _second = new("second");
    private static readonly ResourceKey<GraphicsResource<IGraphicsSampler>> _sampler = new("sampler");
    private static readonly ResourceKey<GraphicsResource<TrackedAsset>> _asset = new("custom-asset");

    private static ServiceProvider CreateServices(GraphicsTestState state, Action<IServiceCollection> configure)
    {
        var services = new ServiceCollection();
        services.AddSingleton(state);
        services.AddMemoryManagement();
        services.AddGraphicsDevice<TestFactory>(ServiceLifetime.Singleton);
        configure(services);
        services.AddResources(builder => builder.UseSource<TestSource>().AddGraphicsResources().AddGraphicsResources()
            .AddGraphicsResourcePipeline<TrackedAsset>());
        services.AddResourceGraphics();
        return services.BuildServiceProvider();
    }

    private static void RegisterShaders(IServiceCollection services)
    {
        services.AddGraphicsResource(_vertex, new GraphicsShaderDefinition(static () => Artifact(ShaderStage.Vertex)));
        services.AddGraphicsResource(_fragment, new GraphicsShaderDefinition(static () => Artifact(ShaderStage.Fragment)));
    }

    private static ShaderArtifact Artifact(ShaderStage stage) => ShaderArtifact.PackTarget(ShaderTarget.Wgsl, stage, "main", "test", [1], "{}");

    private sealed class AssetDefinition(ResourceKey<GraphicsResource<IGraphicsSampler>> sampler) : GraphicsResourceDefinition<TrackedAsset>
    {
        public override async ValueTask<TrackedAsset> CreateAsync(IGraphicDevice device, ResourceBuildContext context, CancellationToken cancellationToken)
        {
            GraphicsResource<IGraphicsSampler> dependency = await context.RequireAsync(sampler, cancellationToken: cancellationToken);
            return new(Assert.IsType<TestSampler>(dependency.Value));
        }
    }

    private sealed class TrackedAsset(TestSampler sampler) : IDisposable
    {
        internal TestSampler Sampler { get; } = sampler;

        internal bool FailOnce { get; set; }

        internal bool Disposed { get; private set; }

        public void Dispose()
        {
            Assert.False(Sampler.Disposed);
            if (FailOnce)
            {
                FailOnce = false;
                throw new InvalidOperationException("Injected asset cleanup failure.");
            }

            Disposed = true;
        }
    }
}
