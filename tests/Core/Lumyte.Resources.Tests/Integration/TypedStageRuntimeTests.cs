using Lumyte.Memory;
using Lumyte.Memory.DependencyInjection;
using Lumyte.Resources.DependencyInjection;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Lumyte.Resources.Tests;

/// <summary>Verifies typed runtime delivery and construction-time environment validation.</summary>
public sealed partial class TypedStageRuntimeTests
{
    /// <summary>Existing pipeline registration supports typed source and transform stages, including async continuations.</summary>
    /// <returns>Completion of construction and manager cleanup.</returns>
    [Trait("Execution", "Integration")]
    [Fact]
    public async Task SourceAndTransformReceiveTheirDeclaredRuntimeAsync()
    {
        ServiceCollection services = new();
        services.AddMemoryManagement();
        services.AddSingleton<IEnvironment>(static provider => new EnvironmentRuntime(provider.GetRequiredService<IResourceRuntime>()));
        services.AddResources(builder => builder.UseSource<UnusedSource>()
            .AddSourcePipeline<Leaf, SourceStage>()
            .AddTransformPipeline<Leaf, Parent, TransformStage>()
            .UseStageRuntime<Leaf, IEnvironment>()
            .UseStageRuntime<Parent, IEnvironment>());
        await using ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        await using ResourceExecutionHost execution = new(provider);
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        ResourceManager manager = scope.ServiceProvider.GetRequiredService<ResourceManager>();
        using ResourceReference<Parent> reference = await manager.RetainAsync(new ResourceKey<Parent>("asset"));
        using ResourceLease<Parent> lease = reference.Pin();
        IEnvironment expected = provider.GetRequiredService<IEnvironment>();
        Assert.Same(expected, lease.Value.Runtime);
        Assert.Same(expected, lease.Value.Input.Runtime);
        Assert.Equal(1, expected.Builds);

        lease.Dispose();
        reference.Dispose();
        await manager.DisposeAsync();
        Assert.Equal(2, expected.Releases);
    }

    /// <summary>Wrong explicit bindings and incompatible defaults fail before any stage is dispatched.</summary>
    /// <param name="explicitBinding">Whether the incompatible runtime was explicitly selected.</param>
    /// <returns>Completion of the borrowed host's shutdown.</returns>
    [Trait("Execution", "Integration")]
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task IncompatibleEnvironmentIsRejectedBeforeBuildAsync(bool explicitBinding)
    {
        await using MemoryManager memory = new();
        await using ResourceExecutionHost execution = new();
        var stage = new SourceStage();
        ArgumentException error = Assert.Throws<ArgumentException>(() => new ResourceManager(
            "invalid",
            new UnusedSource(),
            [stage],
            memory,
            execution.Resources,
            stageRuntimes: explicitBinding ? [new(typeof(Leaf), execution.Resources)] : null));
        Assert.Contains(nameof(IEnvironment), error.Message, StringComparison.Ordinal);
        Assert.Equal("stageRuntimes", error.ParamName);
        Assert.False(stage.Called);
    }

    /// <summary>A stage may declare the shared default runtime type without selecting an override.</summary>
    /// <returns>Completion of the default build and cleanup.</returns>
    [Trait("Execution", "Integration")]
    [Fact]
    public async Task TypedStageCanUseTheDefaultEnvironmentAsync()
    {
        await using MemoryManager memory = new();
        await using ResourceExecutionHost execution = new();
        await using ResourceManager manager = new("default", new UnusedSource(), [new DefaultStage()], memory, execution.Resources);
        using ResourceReference<DefaultValue> reference = await manager.RetainAsync(new ResourceKey<DefaultValue>("asset"));
        using ResourceLease<DefaultValue> lease = reference.Pin();
        Assert.Same(execution.Resources, lease.Value.Runtime);
    }
}
