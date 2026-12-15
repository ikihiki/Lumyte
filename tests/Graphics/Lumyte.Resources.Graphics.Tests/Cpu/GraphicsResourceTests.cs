using Lumyte.Graphics.Hosting;
using Lumyte.Memory.DependencyInjection;
using Lumyte.Resources.DependencyInjection;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Lumyte.Resources.Graphics.Tests;

/// <summary>Verifies resource generations against the real hosting lease and DI contracts.</summary>
public sealed partial class GraphicsResourceTests
{
    /// <summary>Bridge registration requires a singleton device and manager and one runtime per device service.</summary>
    [Fact]
    public void InvalidBridgeRegistrationsAreRejected()
    {
        var services = new ServiceCollection();
        services.AddMemoryManagement();
        services.AddSingleton(new GraphicsTestState());
        services.AddResources(builder => builder.UseSource<TestSource>().AddSourcePipeline<CpuValue, CpuStage>());
        Assert.Throws<ArgumentException>(() => services.AddResourceGraphics());
        Assert.Throws<ArgumentException>(() => services.AddResourceGraphics("missing"));
        services.AddGraphicsDevice<TestFactory>(ServiceLifetime.Singleton);
        services.AddGraphicsDevice<TestFactory>("scoped");
        Assert.Throws<ArgumentException>(() => services.AddResourceGraphics("scoped"));
        var withoutManager = new ServiceCollection();
        withoutManager.AddGraphicsDevice<TestFactory>(ServiceLifetime.Singleton);
        Assert.Throws<ArgumentException>(() => withoutManager.AddResourceGraphics());
        services.AddResourceGraphics();
        Assert.ThrowsAny<ArgumentException>(() => services.AddResourceGraphics());
        var scoped = new ServiceCollection();
        scoped.AddResources(builder => builder.UseSource<TestSource>().AddSourcePipeline<CpuValue, CpuStage>());
        scoped.AddGraphicsDevice<TestFactory>();
        Assert.Throws<ArgumentException>(() => scoped.AddResourceGraphics());
    }
}
