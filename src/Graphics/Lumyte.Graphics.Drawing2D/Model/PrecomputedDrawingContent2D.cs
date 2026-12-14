using System.Numerics;

namespace Lumyte.Graphics.Drawing2D;

/// <summary>An immutable device-independent command analysis, geometry, and spatial-index snapshot.</summary>
public sealed class PrecomputedDrawingContent2D
{
    internal PrecomputedDrawingContent2D(DrawList2D content, Dictionary<Path2D, PrecomputedPath2D> paths, Dictionary<object, long> owners, int deferredPathCount = 0)
    {
        Content = content;
        Paths = paths;
        Owners = owners;
        EstimatedCpuBytes = owners.Values.Sum();
        DeferredPathCount = deferredPathCount;
    }

    /// <summary>Gets the original immutable commands, usable independently of this analysis.</summary>
    public DrawList2D Content { get; }

    /// <summary>Gets a conservative CPU estimate counting shared owners once within this result.</summary>
    public long EstimatedCpuBytes { get; }

    /// <summary>Gets the number of unique input paths whose derived analysis is left to host preparation.</summary>
    public int DeferredPathCount { get; }

    internal IReadOnlyDictionary<Path2D, PrecomputedPath2D> Paths { get; }

    internal IReadOnlyDictionary<object, long> Owners { get; }

    internal PrecomputedPath2D? Find(Path2D path, Matrix3x2 transform)
        => Paths.TryGetValue(path, out PrecomputedPath2D? value) && value.Supports(transform) ? value : null;
}
