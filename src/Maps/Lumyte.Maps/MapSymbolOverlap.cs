namespace Lumyte.Maps;

/// <summary>Collision policy for a symbol against previously accepted symbols.</summary>
public enum MapSymbolOverlap
{
    /// <summary>Reject overlap with every nonignored earlier symbol.</summary>
    Never,

    /// <summary>Accept overlap with all earlier symbols.</summary>
    Always,

    /// <summary>Reject only overlap with earlier symbols placed using Never.</summary>
    Cooperative,
}
