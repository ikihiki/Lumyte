using Lumyte.Memory.DependencyInjection;
using Lumyte.Resources.DependencyInjection;
using Lumyte.Resources.Embedded;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Lumyte.Resources.Tests;

/// <summary>Verifies DLL-embedded revisions, independent range readers and pipeline integration.</summary>
public sealed partial class EmbeddedResourceSourceTests
{
    /// <summary>The shared manager reads the embedded source using the ordinary resource build context.</summary>
    /// <returns>Completion of DI acquisition, reference resolution and unchanged reload.</returns>
    [Trait("Execution", "Integration")]
    [Fact]
    public async Task PipelineUsesEmbeddedSourceThroughDependencyInjectionAsync()
    {
        ServiceCollection services = new();
        services.AddMemoryManagement();
        services.AddSingleton(Options());
        services.AddResources(pipelines => pipelines.UseSource<EmbeddedResourceSource>().AddSourcePipeline<TextValue, TextStage>());
        await using ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        await using ResourceExecutionHost execution = new(provider);
        await using ResourceManager manager = provider.GetRequiredService<ResourceManager>();
        Assert.False(manager.IsHotReloadEnabled);
        var key = new ResourceKey<TextValue>(_alias);
        using ResourceReference<TextValue> owner = await manager.RetainAsync(key);
        using ResourceLease<TextValue> first = await manager.AcquireLeaseForTestAsync(key);
        Assert.Equal("0123456789", first.Value.Text.TrimEnd('\r', '\n'));
        Assert.Equal(ResourceReloadStatus.Unchanged, (await manager.ReloadAllForTestAsync()).Status);
        Assert.True(manager.TryAcquireLeaseForTest(owner.Handle, out ResourceLease<TextValue>? second));
        using (second)
        {
            Assert.Same(first.Value, second!.Value);
        }
    }
}
