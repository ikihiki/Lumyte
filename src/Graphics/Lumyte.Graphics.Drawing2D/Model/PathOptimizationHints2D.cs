namespace Lumyte.Graphics.Drawing2D;

/// <summary>Optional workload hints; renderers may ignore them without changing path semantics.</summary>
[Flags]
public enum PathOptimizationHints2D
{
    /// <summary>Uses the renderer's default policy.</summary>
    None = 0,

    /// <summary>The same immutable path is expected to be drawn repeatedly.</summary>
    ReuseGeometry = 1,

    /// <summary>Preparation cost matters because placement or contents change frequently.</summary>
    PreferLowPreparationCost = 2,
}
