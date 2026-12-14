using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Large joined resource groups retain materialization and retirement semantics after later merges.</summary>
public sealed partial class JoinedResourceChainTests
{
    private sealed class JoinedResources(ShaderResources resources) : ShaderResources(resources)
    {
        internal void Join(ShaderResources other) => JoinOperation(other);
    }
}
