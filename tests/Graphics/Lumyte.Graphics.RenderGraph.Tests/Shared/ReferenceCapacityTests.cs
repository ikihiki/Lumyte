using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.RenderGraph.Tests;

/// <summary>Checks that reference-bearing storage keeps capacity independently of active array length.</summary>
public sealed partial class ReferenceCapacityTests
{
    private sealed class LinkDevice : TestDevice
    {
        internal List<ulong> Created { get; } = [];

        public override IGraphicsShaderDataBuffer<T> CreateShaderDataBuffer<T>(ShaderArtifact artifact, ulong count, MemoryPreference memory = MemoryPreference.Automatic)
        {
            Created.Add(count);
            return (IGraphicsShaderDataBuffer<T>)(object)new ConsumerLinkBuffer(artifact, count, memory);
        }
    }
}
