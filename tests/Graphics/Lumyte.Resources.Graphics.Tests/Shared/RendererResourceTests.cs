using Lumyte.Graphics.Hosting;
using Lumyte.Memory.DependencyInjection;
using Lumyte.Resources.DependencyInjection;
using Lumyte.Resources.Graphics.Drawing2D;
using Microsoft.Extensions.DependencyInjection;

namespace Lumyte.Resources.Graphics.Tests;

/// <summary>Checks the public resource-to-renderer path without program maps or per-frame shader setup.</summary>
public sealed partial class RendererResourceTests
{
    private static ServiceProvider CreateServices(GraphicsTestState state, MutableShaderSource source, bool custom, Action<IServiceCollection>? configure = null, bool afterDefaults = false)
    {
        var services = new ServiceCollection();
        services.AddSingleton(state);
        services.AddSingleton(source);
        services.AddMemoryManagement();
        services.AddGraphicsDevice<TestFactory>(ServiceLifetime.Singleton);
        if (custom)
        {
            services.UseGraphicsShaders<Renderer2DResource>(new("vertex"), new("fragment"));
        }

        if (!afterDefaults)
        {
            configure?.Invoke(services);
        }

        services.AddResources(builder => builder.UseSource<MutableShaderSource>()
            .AddShaderPipeline().AddGraphics2D()
            .ConfigureHotReload(new() { DebounceDelay = TimeSpan.Zero, MaximumBatchDelay = TimeSpan.FromMilliseconds(10) }));
        services.AddResourceGraphics();
        if (afterDefaults)
        {
            configure?.Invoke(services);
        }

        return services.BuildServiceProvider();
    }
}
