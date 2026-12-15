using System.Runtime.InteropServices;
using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Declarations are live ranges; only an explicit CPU transfer captures application values.</summary>
public sealed partial class ExplicitTransferBoundaryTests
{
    /// <summary>Generated capture owns numeric bytes even when its source is a mutable class.</summary>
    [Fact]
    public void GeneratedClassSnapshotsOwnPrivateNumericBacking()
    {
        var value = new ExplicitTransferValue { Value = 7 };
        ShaderValueSnapshot before = IShaderArguments.Capture(in value);
        value.Value = 999;
        ShaderValueSnapshot after = IShaderArguments.Capture(in value);
        Assert.Equal(7u, MemoryMarshal.Read<uint>(before.Data.Span));
        Assert.Equal(999u, MemoryMarshal.Read<uint>(after.Data.Span));
        Assert.Equal(20, before.Data.Length);
        Assert.Contains(before.GetDiagnosticFields(), field => field.Path == "Target" && field.Offset == 4 && field.IsReference);
    }
}
