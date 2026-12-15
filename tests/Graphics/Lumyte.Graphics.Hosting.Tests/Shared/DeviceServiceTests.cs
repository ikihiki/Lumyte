using Microsoft.Extensions.DependencyInjection;

namespace Lumyte.Graphics.Hosting.Tests;

/// <summary>Tests DI ownership, generation recovery, cancellation and failed cleanup.</summary>
public sealed partial class DeviceServiceTests
{
    private static ServiceProvider CreateProvider(TestFactoryState state)
    {
        var services = new ServiceCollection();
        services.AddSingleton(state);
        services.AddGraphicsDevice<TestFactory>();
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
    }
}
