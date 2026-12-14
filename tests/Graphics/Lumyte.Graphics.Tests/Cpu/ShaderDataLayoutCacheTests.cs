using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Shared;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks sharing, isolation and lifetime of immutable shader metadata.</summary>
public sealed partial class ShaderDataLayoutCacheTests
{
    /// <summary>Identically named types in different artifacts and targets stay independent.</summary>
    [Fact]
    public void ArtifactsAndTargetsKeepDistinctSchemas()
    {
        ShaderArtifact small = Artifact(4);
        ShaderArtifact large = Artifact(8);
        var before = ShaderDataLayout.Data(small, ShaderTarget.Wgsl, "CacheValue");
        Assert.Equal(8, ShaderDataLayout.Data(large, ShaderTarget.Wgsl, "CacheValue").Size);
        Assert.Same(before, ShaderDataLayout.Data(small, ShaderTarget.Wgsl, "CacheValue"));
        Assert.NotSame(before, ShaderDataLayout.Data(small, ShaderTarget.Dxil, "CacheValue"));
        Assert.Throws<NotSupportedException>(() => ShaderDataLayout.Data(small, ShaderTarget.SpirV, "CacheValue"));
        Assert.Throws<NotSupportedException>(() => ShaderDataLayout.Data(small, ShaderTarget.Wgsl, "missing"));
        Assert.Throws<ArgumentException>(() => ShaderDataLayout.Root(small.GetTarget(ShaderTarget.Wgsl), "missing"));
        ShaderTargetData extracted = small.GetTarget(ShaderTarget.Wgsl);
        extracted.Code[0] = 0;
        Assert.NotEqual(0, small.GetTarget(ShaderTarget.Wgsl).Code[0]);
        ShaderTargetData unsupported = extracted with { ReflectionJson = "{}" };
        Assert.Throws<NotSupportedException>(() => ShaderDataLayout.Data(unsupported, "CacheValue"));
    }

    /// <summary>Changing immutable target metadata creates a separate cached layout.</summary>
    [Fact]
    public void TargetCopiesDoNotAliasLayouts()
    {
        ShaderTargetData target = Artifact(4).GetTarget(ShaderTarget.Wgsl);
        ShaderTargetData copy = target with { ReflectionJson = Artifact(8).GetTarget(ShaderTarget.Wgsl).ReflectionJson };
        Assert.Equal(4, ShaderDataLayout.Data(target, "CacheValue").Size);
        Assert.Equal(8, ShaderDataLayout.Data(copy, "CacheValue").Size);
        Assert.Same(ShaderDataLayout.Data(target, "CacheValue"), ShaderDataLayout.Data(target, "CacheValue"));
    }

    /// <summary>Process-wide caches do not keep abandoned shader owners alive.</summary>
    [Fact]
    public void CacheDoesNotRetainOwners()
    {
        (WeakReference artifact, WeakReference target) = PopulateCache();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Assert.False(artifact.IsAlive);
        Assert.False(target.IsAlive);
    }
}
