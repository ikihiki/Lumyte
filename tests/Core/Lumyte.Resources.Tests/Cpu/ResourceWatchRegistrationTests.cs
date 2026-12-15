using Lumyte.Resources.DependencyInjection;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Lumyte.Resources.Tests;

/// <summary>Exercises shared watcher ownership, shutdown ordering and notification filtering through public contracts.</summary>
public sealed partial class ResourceWatchRegistrationTests
{
    /// <summary>Reload settings cannot be duplicated or mutated after the configuration callback.</summary>
    [Fact]
    public void ReloadConfigurationRejectsDuplicateAndLateConfiguration()
    {
        ServiceCollection services = new();
        ResourceRegistrationBuilder? captured = null;
        services.AddResources(builder =>
        {
            captured = builder;
            builder.UseSource<TrackedSource>()
                .AddSourcePipeline<Value, ValueStage>()
                .ConfigureHotReload(new ResourceReloadOptions());
            Assert.Throws<InvalidOperationException>(() => builder.ConfigureHotReload(new ResourceReloadOptions()));
        });

        Assert.Throws<InvalidOperationException>(() => captured!.ConfigureHotReload(new ResourceReloadOptions()));
    }
}
