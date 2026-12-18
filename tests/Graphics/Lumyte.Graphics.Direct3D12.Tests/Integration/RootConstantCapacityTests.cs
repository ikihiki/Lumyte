using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Shaders;
using Lumyte.Graphics.Shared;
using Xunit;

namespace Lumyte.Graphics.Direct3D12.Tests;

/// <summary>Category-specific test cases.</summary>
public sealed partial class RootConstantCapacityTests
{
    /// <summary>Validates compiled logical schemas before pipeline creation, without a Windows device.</summary>
    /// <param name="bytes">The logical root size.</param>
    /// <returns>The completed compiler and managed validation checks.</returns>
    [Theory]
    [InlineData(232)]
    [InlineData(236)]
    public async Task ShaderLogicalCapacityIsCheckedAsync(int bytes)
    {
        int words = bytes / 4;
        string fields = string.Join(" ", Enumerable.Range(0, words).Select(i => $"uint V{i};"));
        string source = "#include \"lumyte.slang\"\n" + $"struct Root {{ {fields} }}; ConstantBuffer<Root> customPayload; RWByteAddressBuffer output; [numthreads(1,1,1)] void main() {{ output.Store(0, customPayload.V{words - 1}); }}";
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        ShaderArtifact artifact = await new SlangShaderCompiler().CompileAsync(new() { Source = source, Target = ShaderTarget.Dxil }, timeout.Token);
        ShaderTargetData target = artifact.GetTarget(ShaderTarget.Dxil);
        Assert.Equal(bytes, ShaderDataLayout.Root(target, "customPayload").Size);
        if (bytes == 232)
        {
            PipelineValidation.RootCapacity(target);
            Assert.Equal(58, Direct3D12ShaderTransfer.ValidateRootSize(bytes));
        }
        else
        {
            Assert.Throws<NotSupportedException>(() => PipelineValidation.RootCapacity(target));
        }
    }
}
