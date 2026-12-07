using Lumyte.Maps.Mvt;
using Lumyte.Resources;

namespace Lumyte.Maps.Sample;

internal sealed class OnlineMapResourceStage(BoundedMvtRegistration registration, OnlineLabelCatalog labels) : IResourceSourceStage<MapTileContent>
{
    private readonly MvtResourceStage _decoder = new(registration);

    public async ValueTask<MapTileContent> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
    {
        MapTileContent content = await _decoder.BuildAsync(context, cancellationToken);
        labels.Observe(content);
        return content;
    }

    public ValueTask ReleaseAsync(MapTileContent resource) => ValueTask.CompletedTask;
}
