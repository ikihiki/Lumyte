using System.Runtime.CompilerServices;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Shared;

namespace Lumyte.Graphics.Pipelines;

// Artifacts are immutable, but GetTarget returns a fresh copy. Cache the binding
// requirement by the artifact owner rather than parsing a fresh reflection per draw.
internal static class GraphicsShaderRootCache
{
    private static readonly ConditionalWeakTable<ShaderArtifact, Targets> _artifacts = new();

    internal static bool HasRoot(ShaderArtifact artifact, ShaderTarget target)
        => _artifacts.GetValue(artifact, static _ => new()).HasRoot(artifact, target);

    private sealed class Targets
    {
        private readonly Dictionary<ShaderTarget, bool> _values = [];

        internal bool HasRoot(ShaderArtifact artifact, ShaderTarget target)
        {
            lock (_values)
            {
                if (!_values.TryGetValue(target, out bool result))
                {
                    result = ShaderDataLayout.HasRoot(artifact.GetTarget(target));
                    _values.Add(target, result);
                }

                return result;
            }
        }
    }
}
