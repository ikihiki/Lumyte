namespace Lumyte.Maps;

/// <summary>Pitch-dependent policies whose valid modes coincide for the current zero-pitch map camera.</summary>
public enum MapFlatPitchProperty
{
    /// <summary>Circle plane, map or viewport.</summary>
    CircleAlignment,

    /// <summary>Circle perspective scale, map or viewport.</summary>
    CircleScale,

    /// <summary>Icon plane, auto, map or viewport.</summary>
    IconAlignment,

    /// <summary>Text plane, auto, map or viewport.</summary>
    TextAlignment,
}
