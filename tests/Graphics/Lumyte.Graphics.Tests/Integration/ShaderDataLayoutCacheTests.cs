using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Shared;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks sharing, isolation and lifetime of immutable shader metadata.</summary>
public sealed partial class ShaderDataLayoutCacheTests
{
    /// <summary>Concurrent buffers and root bindings share their initialized layouts.</summary>
    [Trait("Execution", "Integration")]
    [Fact]
    public void ConcurrentAccessSharesLayouts()
    {
        ShaderArtifact artifact = Artifact(4);
        ShaderTargetData target = artifact.GetTarget(ShaderTarget.Wgsl);
        var data = new ShaderDataLayout[64];
        var roots = new ShaderDataLayout[64];
        Parallel.For(0, data.Length, i =>
        {
            data[i] = ShaderDataLayout.Data(artifact, ShaderTarget.Wgsl, "CacheValue");
            roots[i] = ShaderDataLayout.Root(target, "arguments");
            Assert.True(ShaderDataLayout.HasRoot(target));
            Assert.True(ShaderDataLayout.HasRoot(target, "arguments"));
            Assert.False(ShaderDataLayout.HasRoot(target, "missing"));
        });
        Assert.All(data, layout => Assert.Same(data[0], layout));
        Assert.All(roots, layout => Assert.Same(roots[0], layout));
        Assert.Equal(4, data[0].Size);
        Assert.Equal(4, roots[0].Size);
    }
}
