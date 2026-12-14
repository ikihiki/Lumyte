using Lumyte.Resources;

namespace Lumyte.Maps.Mvt;

/// <summary>Reusable Resources stage accepting only the bounded snapshot owned by its exact registration.</summary>
public sealed class MvtResourceStage : IResourceSourceStage<MapTileContent>
{
    private readonly BoundedMvtRegistration? _bounded;
    private readonly Dictionary<ResourceId, BoundedMvtRegistration>? _registrations;
    private readonly LocalMvtRegistration? _local;
    private readonly InMemoryMvtRegistration? _memory;

    /// <summary>Initializes a new instance of the <see cref="MvtResourceStage"/> class for local files.</summary>
    /// <param name="registration">Registration shared with the source.</param>
    public MvtResourceStage(LocalMvtRegistration registration)
    {
        _local = registration ?? throw new ArgumentNullException(nameof(registration));
    }

    /// <summary>Initializes a new instance of the <see cref="MvtResourceStage"/> class for portable memory input.</summary>
    /// <param name="registration">Registration shared with the source.</param>
    public MvtResourceStage(InMemoryMvtRegistration registration)
    {
        _memory = registration ?? throw new ArgumentNullException(nameof(registration));
    }

    /// <summary>Initializes a new instance of the <see cref="MvtResourceStage"/> class for bounded transport input.</summary>
    /// <param name="registration">Exact registration shared with the source.</param>
    public MvtResourceStage(BoundedMvtRegistration registration)
    {
        _bounded = registration ?? throw new ArgumentNullException(nameof(registration));
    }

    /// <summary>Initializes a new instance of the <see cref="MvtResourceStage"/> class routing finite bounded sources.</summary>
    /// <param name="registrations">At most16 exact registrations and4096 aggregate tile identities.</param>
    private MvtResourceStage(IEnumerable<BoundedMvtRegistration> registrations)
    {
        ArgumentNullException.ThrowIfNull(registrations);
        _registrations = [];
        int count = 0;
        foreach (BoundedMvtRegistration registration in registrations)
        {
            ArgumentNullException.ThrowIfNull(registration);
            if (++count > 16)
            {
                throw new ArgumentException("Source registration capacity exceeded.");
            }

            foreach (MapTileId tile in registration.TileIds)
            {
                if (_registrations.Count >= 4096 || !_registrations.TryAdd(registration.GetKey(tile).Address.Id, registration))
                {
                    throw new ArgumentException("Duplicate or excessive source tile identities.");
                }
            }
        }

        if (count == 0)
        {
            throw new ArgumentException("At least one registration is required.");
        }
    }

    /// <summary>Creates a stage routing finite bounded sources without an ambiguous DI collection constructor.</summary>
    /// <param name="registrations">At most16 exact registrations and4096 aggregate tile identities.</param>
    /// <returns>A stage retaining only the validated registration routes.</returns>
    public static MvtResourceStage FromRegistrations(IEnumerable<BoundedMvtRegistration> registrations) => new(registrations);

    /// <inheritdoc />
    public async ValueTask<MapTileContent> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
    {
        BoundedMvtRegistration? selected = _bounded;
        if (_registrations is not null && !_registrations.TryGetValue(context.Address.Id, out selected))
        {
            throw new FileNotFoundException("Tile does not belong to any registered source.");
        }

        if (selected is not null)
        {
            selected.Validate(context.Address);
        }
        else if (_local is not null)
        {
            _local.Validate(context.Address);
        }
        else
        {
            _memory!.Validate(context.Address);
        }

        ResourceSourceSnapshot snapshot = await context.OpenSourceAsync(context.Address.Id, cancellationToken: cancellationToken);
        if (snapshot is LocalMvtSource.Snapshot local && ReferenceEquals(local.Registration, _local))
        {
            return MvtDecoder.Decode(local.Content, _local!.Profile, snapshot.Revision, _local.Schema);
        }

        if (snapshot is InMemoryMvtSource.Snapshot memory && ReferenceEquals(memory.Registration, _memory))
        {
            return MvtDecoder.Decode(memory.Content, _memory!.Profile, snapshot.Revision);
        }

        if (snapshot is BoundedMvtRegistration.Snapshot bounded && ReferenceEquals(bounded.Registration, selected))
        {
            return MvtDecoder.Decode(bounded.Content, selected!.Profile, snapshot.Revision, selected.Schema);
        }

        throw new InvalidOperationException("The registered source must supply its own bounded memory snapshot.");
    }

    /// <inheritdoc />
    public ValueTask ReleaseAsync(MapTileContent resource) => ValueTask.CompletedTask;
}
