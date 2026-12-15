using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks actual compiler-native varying signatures, rather than invented declaration locations.</summary>
[Trait("Execution", "Integration")]
public sealed partial class MeshLinkageTests
{
    private const string Mesh = """
        struct Vertex { float4 position : SV_Position; nointerpolation uint value : COLOR0; };
        [shader("mesh")] [numthreads(1,1,1)] [outputtopology("triangle")]
        void main(out vertices Vertex vertices[3], out indices uint3 indices[1])
        {
            SetMeshOutputCounts(3,1);
            for(uint i=0;i<3;i++) { vertices[i].position=float4(0,0,0,1); vertices[i].value=7; }
            indices[0]=uint3(0,1,2);
        }
        """;
}
