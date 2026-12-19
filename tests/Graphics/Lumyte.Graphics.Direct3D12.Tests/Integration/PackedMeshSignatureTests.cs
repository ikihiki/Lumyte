using System.Text;
using System.Text.Json;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Shaders;
using Xunit;

namespace Lumyte.Graphics.Direct3D12.Tests;

/// <summary>Category-specific test cases.</summary>
public sealed partial class PackedMeshSignatureTests
{
    /// <summary>More than 32 scalar declarations still fit the packed native signature.</summary>
    /// <returns>The asynchronous compiler-backed verification.</returns>
    [Fact]
    public async Task PackedScalarOutputsAreAdmittedAsync()
    {
        var source = new StringBuilder("struct Vertex { float4 position : SV_Position;");
        for (int i = 0; i < 33; i++)
        {
            source.Append($"float f{i} : TEXCOORD{i};");
        }

        source.Append("}; [shader(\"mesh\")][numthreads(1,1,1)][outputtopology(\"triangle\")] void main(out vertices Vertex vertices[3], out indices uint3 triangles[1]) { SetMeshOutputCounts(3,1); vertices[0].position=float4(0,0,0,1);");
        for (int i = 0; i < 33; i++)
        {
            source.Append($"vertices[0].f{i}={i};");
        }

        source.Append("triangles[0]=uint3(0,1,2); }");
        ShaderTargetData mesh = (await new SlangShaderCompiler().CompileAsync(new() { Source = source.ToString(), Stage = ShaderStage.Mesh, Target = ShaderTarget.Dxil })).GetTarget(ShaderTarget.Dxil);
        JsonElement metadata = Lumyte.Graphics.Shared.MeshShaderValidation.Read(mesh);
        Assert.Equal(34, metadata.GetProperty("outputs").GetArrayLength());
        Assert.Equal(10UL, Direct3D12MeshPipeline.ReadOutputSignatureRows(mesh.Code));
        Direct3D12MeshPipeline.ValidateNativeOutput(metadata, mesh.Code);
    }

    /// <summary>Primitive scalars share their own row and culling has no allocated register.</summary>
    /// <returns>The asynchronous compiler-backed verification.</returns>
    [Fact]
    public async Task PrimitiveSignaturePackingAndCullAreReadAsync()
    {
        const string Source = """
            struct V { float4 p : SV_Position; };
            struct P { float a:TEXCOORD0; float b:TEXCOORD1; bool c:SV_CullPrimitive; };
            [shader("mesh")][numthreads(1,1,1)][outputtopology("triangle")]
            void main(out vertices V v[3], out indices uint3 t[1], out primitives P p[1])
            { SetMeshOutputCounts(3,1); v[0].p=0; t[0]=uint3(0,1,2); p[0].a=1; p[0].b=2; p[0].c=false; }
            """;
        ShaderTargetData mesh = (await new SlangShaderCompiler().CompileAsync(new() { Source = Source, Stage = ShaderStage.Mesh, Target = ShaderTarget.Dxil })).GetTarget(ShaderTarget.Dxil);
        Assert.Equal(2UL, Direct3D12MeshPipeline.ReadOutputSignatureRows(mesh.Code));
        Direct3D12MeshPipeline.ValidateNativeOutput(Lumyte.Graphics.Shared.MeshShaderValidation.Read(mesh), mesh.Code);
    }
}
