using Lumyte.Maps.Mvt;
using Lumyte.Memory.DependencyInjection;
using Lumyte.Resources;
using Lumyte.Resources.DependencyInjection;
using Microsoft.Extensions.DependencyInjection;

namespace Lumyte.Maps.UI.Tests;

/// <summary>Record-only public UI adapter and borrowed lifetime checks; no GPU claims.</summary>
public sealed partial class MapViewTests
{
    private static ServiceProvider Services()
    {
        var services = new ServiceCollection();
        services.AddMemoryManagement();
        services.AddSingleton(new LocalMvtRegistration("ui-tests", "v1", new("tests"), new Dictionary<MapTileId, string>()));
        services.AddResources(resources => resources.UseSource<LocalMvtSource>().AddSourcePipeline<MapTileContent, MvtResourceStage>());
        return services.BuildServiceProvider();
    }

    private static MapSession Create(ServiceProvider services)
    {
        LocalMvtRegistration registration = services.GetRequiredService<LocalMvtRegistration>();
        return new(services.GetRequiredService<ResourceManager>(), new Tiles(registration), new(MvtDecoder.SchemaId, "v1", new(0, 0, 0, 1), []), new(), []);
    }

    private sealed class Tiles(LocalMvtRegistration registration) : MapTileSet("ui-tests", "v1", MvtDecoder.SchemaId, 0, 2, "hand-authored", registration.Profile)
    {
        public override ResourceKey<MapTileContent> GetKey(MapTileId id) => registration.GetKey(id);
    }
}
