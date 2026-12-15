namespace Lumyte.Maps.Http;

/// <summary>Immutable explicit application identity and decoder limits for one selected vector source.</summary>
public sealed class MapLibreVectorSourceBinding
{
    /// <summary>Initializes a new instance of the <see cref="MapLibreVectorSourceBinding"/> class.</summary>
    /// <param name="dataSetId">Distinct nonsecret dataset identity, at most256 characters.</param>
    /// <param name="contentVersion">Nonsecret application revision, at most256 characters.</param>
    /// <param name="profile">Immutable decoder/input/reservation limits.</param>
    /// <param name="fallbackAttribution">Required credit when the source omits it, at most4096 characters.</param>
    public MapLibreVectorSourceBinding(string dataSetId, string contentVersion, MapTileLoadProfile profile, string fallbackAttribution)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataSetId);
        ArgumentException.ThrowIfNullOrWhiteSpace(contentVersion);
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentException.ThrowIfNullOrWhiteSpace(fallbackAttribution);
        if (dataSetId.Length > 256 || contentVersion.Length > 256 || fallbackAttribution.Length > 4096)
        {
            throw new ArgumentException("Source binding metadata capacity exceeded.");
        }

        DataSetId = dataSetId;
        ContentVersion = contentVersion;
        Profile = profile;
        FallbackAttribution = fallbackAttribution;
    }

    /// <summary>Gets the application dataset identity, distinct across selected bindings.</summary>
    public string DataSetId { get; }

    /// <summary>Gets the explicit nonsecret application revision.</summary>
    public string ContentVersion { get; }

    /// <summary>Gets immutable source decoder and reservation limits.</summary>
    public MapTileLoadProfile Profile { get; }

    /// <summary>Gets explicit credit used only when the manifest omits attribution.</summary>
    public string FallbackAttribution { get; }
}
