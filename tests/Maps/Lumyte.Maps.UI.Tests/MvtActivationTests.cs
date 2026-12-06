using Lumyte.Maps.Mvt;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Lumyte.Maps.UI.Tests;

/// <summary>Checks constructor injection for native, portable and transport MVT registration routes.</summary>
public sealed class MvtActivationTests
{
    /// <summary>A single registration resolves without an implicit empty collection competing for activation.</summary>
    /// <param name="mode">Local, portable memory or bounded transport registration.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void SingleRegistrationActivates(int mode)
    {
        var services = new ServiceCollection();
        if (mode == 0)
        {
            services.AddSingleton(new LocalMvtRegistration("local", "v1", new("p"), new Dictionary<MapTileId, string>()));
        }
        else if (mode == 1)
        {
            services.AddSingleton(new InMemoryMvtRegistration("memory", "v1", new("p"), new Dictionary<MapTileId, ReadOnlyMemory<byte>>()));
        }
        else
        {
            services.AddSingleton(new BoundedMvtRegistration("bounded", "v1", new("p"), []));
        }

        services.AddSingleton<MvtResourceStage>();
        using ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        Assert.Same(provider.GetRequiredService<MvtResourceStage>(), provider.GetRequiredService<MvtResourceStage>());
    }

    /// <summary>Explicit multi-source activation retains finite route validation without relying on DI enumeration.</summary>
    [Fact]
    public void MultiSourceActivationIsExplicit()
    {
        var first = new BoundedMvtRegistration("first", "v1", new("p"), [new(0, 0, 0)]);
        var second = new BoundedMvtRegistration("second", "v1", new("p"), [new(0, 0, 0)]);
        var services = new ServiceCollection();
        services.AddSingleton(_ => MvtResourceStage.FromRegistrations([first, second]));
        using ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        Assert.NotNull(provider.GetRequiredService<MvtResourceStage>());
        Assert.Throws<ArgumentException>(() => MvtResourceStage.FromRegistrations([]));
        Assert.Throws<ArgumentException>(() => MvtResourceStage.FromRegistrations([first, first]));
        Assert.Throws<ArgumentNullException>(() => MvtResourceStage.FromRegistrations(null!));
    }
}
