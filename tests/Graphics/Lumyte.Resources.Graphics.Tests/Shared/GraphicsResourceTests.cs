using Lumyte.Graphics.Hosting;
using Lumyte.Memory.DependencyInjection;
using Lumyte.Resources.DependencyInjection;
using Microsoft.Extensions.DependencyInjection;

namespace Lumyte.Resources.Graphics.Tests;

/// <summary>Verifies resource generations against the real hosting lease and DI contracts.</summary>
public sealed partial class GraphicsResourceTests
{
    private static readonly ResourceKey<CpuValue> _cpuKey = new("models/test");
    private static readonly ResourceKey<GpuValue> _gpuKey = new("models/test");
    private static readonly ResourceKey<ReadbackValue> _readbackKey = new("models/test");

    private static ServiceProvider CreateProvider(GraphicsTestState state, bool separateReadback = false)
    {
        var services = new ServiceCollection();
        services.AddSingleton(state);
        services.AddMemoryManagement();
        services.AddGraphicsDevice<TestFactory>(ServiceLifetime.Singleton);
        if (separateReadback)
        {
            services.AddGraphicsDevice<TestFactory>("readback", ServiceLifetime.Singleton);
        }

        services.AddResources(builder => builder
            .UseSource<TestSource>()
            .AddSourcePipeline<CpuValue, CpuStage>()
            .AddTransformPipeline<CpuValue, GpuValue, GpuStage>()
            .AddSourcePipeline<ReadbackValue, ReadbackStage>()
            .UseStageRuntime<GpuValue, GraphicsResourceRuntime>()
            .UseStageRuntime<ReadbackValue>(provider => separateReadback
                ? provider.GetResourceGraphicsRuntime("readback")
                : provider.GetRequiredService<GraphicsResourceRuntime>()));
        services.AddResourceGraphics();
        if (separateReadback)
        {
            services.AddResourceGraphics("readback");
        }

        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
    }
}
