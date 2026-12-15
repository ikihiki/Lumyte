using System.Text.Json;
using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.Graphics.Direct3D12.Tests;

/// <summary>Category-specific test cases.</summary>
public sealed partial class MeshPipelineTests
{
    /// <summary>An unsupported device must remain constructible and reject mesh explicitly.</summary>
    [Fact]
    public void UnsupportedDeviceDoesNotClaimMeshSupport()
    {
        using var device = new Direct3D12Device(new FakeQueueDriver());
        Assert.Equal((GraphicsFeatures)0, device.Caps.Features & (GraphicsFeatures.MeshShader | GraphicsFeatures.TaskShader));
        Assert.Null(device.Caps.MeshShaderLimits);
        Assert.Null(device.Caps.TaskShaderLimits);
        Assert.Throws<NotSupportedException>(() => device.CreateMeshPipeline(new() { MeshShader = null! }));
    }

    /// <summary>Mesh and Task shader reads are valid dependency access classes.</summary>
    [Fact]
    public void MeshShaderReadScopesAreAccepted()
    {
        CommandValidation.Scope(new(PipelineStage.MeshShader, ResourceAccess.ShaderRead));
        CommandValidation.Scope(new(PipelineStage.TaskShader, ResourceAccess.ShaderRead));
        Assert.Throws<ArgumentException>(() => CommandValidation.Scope(new(PipelineStage.MeshShader, ResourceAccess.IndexRead)));
    }

    /// <summary>D3D12 block-rounded output memory is checked independently of portable byte counts.</summary>
    [Fact]
    public void NativeOutputRoundingIsCheckedBeforePsoCreation()
    {
        using var document = JsonDocument.Parse("""
            { "maxOutputVertices": 129, "maxOutputPrimitives": 1, "payloadBytes": 0,
              "outputs": [
                { "type": "float4", "perPrimitive": false },
                { "type": "float4", "perPrimitive": false },
                { "type": "float4", "perPrimitive": false },
                { "type": "float4", "perPrimitive": false },
                { "type": "float4", "perPrimitive": false },
                { "type": "float4", "perPrimitive": false },
                { "type": "float4", "perPrimitive": false },
                { "type": "float4", "perPrimitive": false },
                { "type": "float4", "perPrimitive": false },
                { "type": "float4", "perPrimitive": false },
                { "type": "float4", "perPrimitive": false },
                { "type": "float4", "perPrimitive": false },
                { "type": "float4", "perPrimitive": false }
              ] }
            """);
        Assert.Throws<NotSupportedException>(() => Direct3D12MeshPipeline.ValidateNativeOutput(document.RootElement));
    }
}
