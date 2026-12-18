using Lumyte.Graphics.Abstractions;

namespace Lumyte.Tests.Graphics;

internal sealed class CpuShader(Fake3D owner, ShaderArtifact artifact) : CpuResource(owner), IGraphicsShader
{
    public ShaderArtifact Artifact => artifact;
}
