using Lumyte.Memory.DependencyInjection;
using Lumyte.Resources.DependencyInjection;
using Lumyte.Resources.Execution;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Lumyte.Resources.Tests;

/// <summary>Verifies per-stage execution selection and the lifetime of selected runtime services.</summary>
public sealed partial class ResourceStageRuntimeTests
{
    /// <summary>A singleton manager rejects a selected scoped environment when DI scope validation is enabled.</summary>
    /// <returns>Completion of the rejected provider configuration.</returns>
    [Fact]
    public async Task DependencyInjectionRejectsScopedEnvironmentAsync()
    {
        ServiceCollection services = new();
        services.AddMemoryManagement();
        services.AddScoped(provider => new RecordingRuntime(provider.GetRequiredService<ResourceRuntime>(), "scoped"));
        services.AddResources(builder => builder.UseSource<UnusedSource>()
            .AddSourcePipeline<LeafValue, LeafStage>().UseStageRuntime<LeafValue, RecordingRuntime>());
        await using ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        Assert.Throws<InvalidOperationException>(() => provider.GetRequiredService<ResourceManager>());
    }

    /// <summary>The registration builder rejects unknown and duplicate stage runtime selections.</summary>
    [Fact]
    public void DependencyInjectionRejectsUnknownAndDuplicateSelections()
    {
        Assert.Throws<ArgumentException>(() => new ServiceCollection().AddResources(builder => builder
            .UseSource<UnusedSource>().AddSourcePipeline<LeafValue, LeafStage>()
            .UseStageRuntime<ParentValue, ResourceRuntime>()));
        Assert.Throws<ArgumentException>(() => new ServiceCollection().AddResources(builder => builder
            .UseSource<UnusedSource>().AddSourcePipeline<LeafValue, LeafStage>()
            .UseStageRuntime<LeafValue, ResourceRuntime>().UseStageRuntime<LeafValue, ResourceRuntime>()));
    }
}
