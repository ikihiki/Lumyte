using System.Collections.Concurrent;
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Drawing2D;

/// <summary>Provides the device-independent embedded artifacts implementing the 2D drawing ABI.</summary>
public static class DrawingShaders2D
{
    // Only fixed resource names from this assembly are used. Share the immutable
    // binary and validation work, while each device still owns its GPU shaders.
    private static readonly ConcurrentDictionary<string, Lazy<ShaderArtifact>> _artifacts = new(StringComparer.Ordinal);

    /// <summary>Gets the embedded drawing vertex artifact.</summary>
    public static ShaderArtifact Vertex => Get("drawing-vertex");

    /// <summary>Gets the embedded paint/coverage fragment artifact.</summary>
    public static ShaderArtifact Fragment => Get("drawing-fragment");

    internal static bool IsCompactComposite(IReadOnlyList<DrawingInstruction> instructions) => instructions.Count is > 0 and <= 8
        && instructions.All(instruction => instruction.Kind is 0 or 16 or 17);

    internal static ShaderArtifact Get(string name) => _artifacts.GetOrAdd(name, static key =>
        new Lazy<ShaderArtifact>(() => ShaderArtifact.LoadEmbedded(typeof(DrawingShaders2D).Assembly, $"Lumyte.Drawing2D.{key}.lshader"))).Value;
}
