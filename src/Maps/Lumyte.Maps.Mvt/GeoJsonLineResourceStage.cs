using Lumyte.Resources;

namespace Lumyte.Maps.Mvt;

/// <summary>Capacity-bound CPU source stage accepting only snapshots of its exact GeoJSON registration.</summary>
/// <param name="registration">Exact host-owned immutable registration shared with source/stage.</param>
public sealed class GeoJsonLineResourceStage(GeoJsonLineRegistration registration) : IResourceSourceStage<MapTileContent>
{
    private readonly GeoJsonLineRegistration _registration = registration ?? throw new ArgumentNullException(nameof(registration));

    /// <inheritdoc />
    public async ValueTask<MapTileContent> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
    {
        _registration.Validate(context.Address);
        ResourceSourceSnapshot snapshot = await context.OpenSourceAsync(context.Address.Id, cancellationToken: cancellationToken);
        if (snapshot is not GeoJsonLineSource.Snapshot memory || !ReferenceEquals(memory.Registration, _registration))
        {
            throw new InvalidOperationException("GeoJSON stage requires its own exact registered memory snapshot.");
        }

        return GeoJsonLinePreparation.Parse(memory.Content, _registration.Profile, _registration.LayerName, snapshot.Revision, cancellationToken);
    }

    /// <inheritdoc />
    public ValueTask ReleaseAsync(MapTileContent resource) => ValueTask.CompletedTask;
}
