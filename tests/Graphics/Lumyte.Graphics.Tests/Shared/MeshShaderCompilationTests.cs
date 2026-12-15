using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Exercises real Mesh/Task compilation and version-one offline artifacts without a GPU.</summary>
[Trait("Execution", "Integration")]
public sealed partial class MeshShaderCompilationTests
{
    private const string MeshSource = """
        struct Vertex { float4 position : SV_Position; float4 color : COLOR0; };
        [shader("mesh")]
        [numthreads(1,1,1)]
        [outputtopology("triangle")]
        void main(out vertices Vertex vertices[3], out indices uint3 triangles[1])
        {
            SetMeshOutputCounts(3,1);
            vertices[0].position=float4(-1,-1,0,1);
            vertices[1].position=float4(0,1,0,1);
            vertices[2].position=float4(1,-1,0,1);
            for(uint i=0;i<3;i++) vertices[i].color=float4(1,0,0,1);
            triangles[0]=uint3(0,1,2);
        }
        """;

    private const string TaskSource = """
        struct Payload { uint value; };
        groupshared Payload payload;
        [shader("amplification")]
        [numthreads(1,1,1)]
        void main() { payload.value=7; DispatchMesh(1,1,1,payload); }
        """;
}
