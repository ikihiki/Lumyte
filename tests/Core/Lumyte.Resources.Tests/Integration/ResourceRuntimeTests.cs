using Lumyte.Execution;
using Lumyte.Memory.DependencyInjection;
using Lumyte.Resources.DependencyInjection;
using Lumyte.Resources.Execution;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Lumyte.Resources.Tests;

/// <summary>Verifies default job dispatch, asynchronous stage progress and resource runtime ownership.</summary>
public sealed partial class ResourceRuntimeTests
{
    /// <summary>Scopes share one manager and default runtime while independent roots own separate endpoints.</summary>
    /// <returns>Completion of both providers and their resource managers.</returns>
    [Trait("Execution", "Integration")]
    [Fact]
    public async Task DependencyInjectionSharesPerProviderAndIsolatesIndependentHostsAsync()
    {
        ServiceCollection services = new();
        services.AddMemoryManagement();
        services.AddResources(builder => builder.UseSource<UnusedSource>().AddSourcePipeline<Value, ConstantStage>());

        await using ServiceProvider first = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        await using ServiceProvider second = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        Assert.Same(first.GetRequiredService<ResourceRuntime>(), first.GetRequiredService<IResourceRuntime>());
        Assert.NotSame(first.GetRequiredService<IResourceRuntime>(), second.GetRequiredService<IResourceRuntime>());
        Assert.Same(first.GetRequiredService<ResourceRuntime>(), Assert.Single(first.GetServices<IExecutionModule>(), module => module.Name == "Resources"));
        Assert.Same(second.GetRequiredService<ResourceRuntime>(), Assert.Single(second.GetServices<IExecutionModule>(), module => module.Name == "Resources"));
        await using ResourceExecutionHost firstHost = new(first);
        await using ResourceExecutionHost secondHost = new(second);
        await using AsyncServiceScope firstScope = first.CreateAsyncScope();
        await using AsyncServiceScope secondScope = second.CreateAsyncScope();
        ResourceManager firstManager = first.GetRequiredService<ResourceManager>();
        ResourceManager secondManager = second.GetRequiredService<ResourceManager>();
        Assert.Same(firstManager, firstScope.ServiceProvider.GetRequiredService<ResourceManager>());
        Assert.Same(secondManager, secondScope.ServiceProvider.GetRequiredService<ResourceManager>());
        Assert.NotSame(firstManager, secondManager);
        Assert.NotEqual(firstManager.ManagerId, secondManager.ManagerId);
        foreach (ResourceManager manager in new[] { firstManager, secondManager })
        {
            using (ResourceReference<Value> reference = await manager.RetainAsync(Key("value")))
            using (ResourceLease<Value> lease = reference.Pin())
            {
                Assert.Equal("constant", lease.Value.Label);
            }

            await manager.DisposeAsync();
        }
    }
}
