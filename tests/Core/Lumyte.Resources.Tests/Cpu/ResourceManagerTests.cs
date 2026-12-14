using Lumyte.Memory.DependencyInjection;
using Lumyte.Resources.DependencyInjection;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Lumyte.Resources.Tests;

/// <summary>Exercises resource ownership, dependency graphs and generation publication through public contracts.</summary>
public sealed partial class ResourceManagerTests
{
    /// <summary>Duplicate registrations and mutation after configuration fail before manager use.</summary>
    [Fact]
    public void DependencyInjectionRejectsDuplicateAndLateConfiguration()
    {
        ServiceCollection services = new();
        ResourceRegistrationBuilder? captured = null;
        services.AddResources(builder =>
        {
            captured = builder;
            builder.UseSource<CountingSource>().AddSourcePipeline<TestValue, CountingStage<TestValue>>();
            Assert.Throws<InvalidOperationException>(() => builder.UseSource<CountingSource>());
            Assert.Throws<ArgumentException>(() => builder.AddSourcePipeline<TestValue, CountingStage<TestValue>>());
        });
        Assert.Throws<ArgumentException>(() => services.AddResources(_ => { }));
        Assert.Throws<InvalidOperationException>(() => captured!.AddSourcePipeline<TestValue, CountingStage<TestValue>>());
    }

    /// <summary>A pre-existing scoped source cannot be captured by the singleton manager.</summary>
    /// <returns>Completion of the rejected provider configuration.</returns>
    [Fact]
    public async Task DependencyInjectionRejectsScopedSourceAsync()
    {
        ServiceCollection services = new();
        services.AddSingleton(new ServiceCounts());
        services.AddMemoryManagement();
        services.AddScoped<CountingSource>();
        services.AddResources(builder => builder.UseSource<CountingSource>()
            .AddSourcePipeline<TestValue, CountingStage<TestValue>>());
        await using ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        Assert.Throws<InvalidOperationException>(() => provider.GetRequiredService<ResourceManager>());
    }

    /// <summary>Manager resolution requires the exact static input type; an unrelated output type cannot satisfy it.</summary>
    /// <param name="missing">Whether there is no other producer instead of a producer for an unrelated type.</param>
    /// <returns>Completion of service provider disposal.</returns>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DependencyInjectionRejectsInvalidTransformInputAsync(bool missing)
    {
        ServiceCollection services = new();
        services.AddSingleton(new BuildPlan());
        services.AddSingleton(new SourceStore());
        services.AddMemoryManagement();
        services.AddResources(builder =>
        {
            builder.UseSource<FakeSource>().AddTransformPipeline<DocumentValue, CpuValue, CpuStage>();
            if (!missing)
            {
                builder.AddSourcePipeline<TestValue, PlannedStage>();
            }
        });
        await using ServiceProvider provider = services.BuildServiceProvider();
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        Assert.ThrowsAny<ArgumentException>(() => scope.ServiceProvider.GetRequiredService<ResourceManager>());
    }

    /// <summary>Runtime provider IDs must match the manager registration.</summary>
    /// <returns>Completion of service provider disposal.</returns>
    [Fact]
    public async Task DependencyInjectionRejectsMismatchedRuntimeIdentifierAsync()
    {
        ServiceCollection services = new();
        services.AddSingleton(new BuildPlan());
        services.AddSingleton(new SourceStore());
        services.AddSingleton(new RuntimeState());
        services.AddMemoryManagement();
        services.AddResources(builder => builder.UseSource<FakeSource>()
            .AddSourcePipeline<TestValue, PlannedStage>().UseRuntimeDependency<FakeRuntime>("other"));
        await using ServiceProvider provider = services.BuildServiceProvider();
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        Assert.Throws<InvalidOperationException>(() => scope.ServiceProvider.GetRequiredService<ResourceManager>());
    }

    /// <summary>Logical source identifiers cannot escape their source or embed platform-specific addressing.</summary>
    /// <param name="value">The rejected identifier.</param>
    [Theory]
    [InlineData("")]
    [InlineData("/asset")]
    [InlineData("asset/")]
    [InlineData("asset//mesh")]
    [InlineData("./asset")]
    [InlineData("asset/../mesh")]
    [InlineData("asset\\mesh")]
    [InlineData("asset\nmesh")]
    [InlineData("asset:mesh")]
    [InlineData("asset?mesh")]
    [InlineData("asset#mesh")]
    public void ResourceIdRejectsInvalidLogicalNames(string value)
        => Assert.Throws<ArgumentException>(() => new ResourceId(value));

    /// <summary>Identifier equality remains ordinal without case folding or Unicode normalization.</summary>
    [Fact]
    public void ResourceIdPreservesOrdinalIdentity()
    {
        Assert.NotEqual(new ResourceId("Asset"), new ResourceId("asset"));
        Assert.NotEqual(new ResourceId("caf\u00e9"), new ResourceId("cafe\u0301"));
        Assert.Equal("images/%20", new ResourceId("images/%20").Value);
    }
}
