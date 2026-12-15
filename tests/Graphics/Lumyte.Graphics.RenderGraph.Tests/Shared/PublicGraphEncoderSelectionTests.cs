using System.Runtime.InteropServices;
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.RenderGraph.Tests;

/// <summary>Verifies separated logical argument selection from the consumer boundary.</summary>
public sealed partial class PublicGraphEncoderConsumerTests
{
    private static float ReadFloat(ShaderValueSnapshot snapshot) => MemoryMarshal.Read<float>(snapshot.Data.Span[snapshot.GetDiagnosticFields().Single(field => field.Path == "Float").Offset..]);
}
