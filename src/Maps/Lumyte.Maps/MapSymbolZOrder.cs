namespace Lumyte.Maps;

/// <summary>Symbol painter ordering within one style pass.</summary>
public enum MapSymbolZOrder
{
    /// <summary>Prefer an explicit sort key, otherwise viewport Y when overlap is possible.</summary>
    Auto,

    /// <summary>Paint by anchor viewport Y when overlap is possible, ignoring explicit sort keys.</summary>
    ViewportY,

    /// <summary>Retain source traversal unless an explicit sort key is configured.</summary>
    Source,
}
