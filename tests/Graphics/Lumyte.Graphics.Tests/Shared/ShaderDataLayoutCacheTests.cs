using System.Runtime.CompilerServices;
using System.Text.Json;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Shared;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks sharing, isolation and lifetime of immutable shader metadata.</summary>
public sealed partial class ShaderDataLayoutCacheTests
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (WeakReference Artifact, WeakReference Target) PopulateCache()
    {
        ShaderArtifact artifact = Artifact(4);
        ShaderTargetData target = artifact.GetTarget(ShaderTarget.Wgsl);
        _ = ShaderDataLayout.Data(artifact, ShaderTarget.Wgsl, "CacheValue");
        _ = ShaderDataLayout.Root(target, "arguments");
        return (new(artifact), new(target));
    }

    private static ShaderArtifact Artifact(int size)
    {
        var type = new
        {
            kind = "struct",
            name = "CacheValue",
            sizes = new[] { new { kind = "uniform", value = size, alignment = 4 } },
            fields = new[] { new { name = "Value", type = new { kind = "scalar", scalarType = "uint32" }, binding = new { offset = 0, size = 4 } } },
        };
        string json = JsonSerializer.Serialize(new
        {
            lumyteAbi = 1,
            parameters = new object[]
            {
                new { name = "arguments", type = new { kind = "constantBuffer", elementType = type } },
                new { name = "__lumyte_schema_CacheValue", type = new { kind = "resource", resultType = new { kind = "pointer", valueType = type } } },
            },
        });
        return ShaderArtifact.PackTargets([
            new(ShaderTarget.Wgsl, ShaderStage.Compute, "main", "test", "row-major", [1], json),
            new(ShaderTarget.Dxil, ShaderStage.Compute, "main", "test", "row-major", [1], json),
        ]);
    }
}
