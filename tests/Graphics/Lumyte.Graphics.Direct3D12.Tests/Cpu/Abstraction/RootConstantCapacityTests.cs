using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Shared;
using Xunit;

namespace Lumyte.Graphics.Direct3D12.Tests;

/// <summary>Category-specific test cases.</summary>
public sealed partial class RootConstantCapacityTests
{
    /// <summary>Checks logical sizes use ceil(bytes / 4), not aligned CPU capacity.</summary>
    /// <param name="bytes">The wire byte count.</param>
    /// <param name="words">The exact native DWORD count.</param>
    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(3, 1)]
    [InlineData(4, 1)]
    [InlineData(20, 5)]
    [InlineData(229, 58)]
    [InlineData(232, 58)]
    public void LogicalCapacityUsesDwords(int bytes, int words)
    {
        Assert.Equal(58, Direct3D12Device.RootConstantDwordCapacity);
        Assert.Equal(232, Direct3D12Device.RootConstantByteCapacity);
        Assert.Equal(words, Direct3D12ShaderTransfer.ValidateRootSize(bytes));
    }

    /// <summary>Rejects oversize transfers before allocating or publishing another selection.</summary>
    [Fact]
    public void OversizeFailsBeforeAllocationOrPreparation()
    {
        Oversize value = default;
        Assert.Throws<NotSupportedException>(() => Direct3D12ShaderTransfer.CreateRoot(null!, value, Span<byte>.Empty));
        OversizeWire raw = default;
        Assert.Throws<NotSupportedException>(() => Direct3D12ShaderTransfer.CreateUnmanaged(null!, raw, "arguments", null, Span<byte>.Empty));
        Assert.Throws<NotSupportedException>(() => Direct3D12ShaderTransfer.ValidateRootSize(int.MaxValue));
    }

    /// <summary>Checks stack payloads, DWORD tail zeroing and metadata-only ownership.</summary>
    /// <param name="bytes">The logical wire byte count.</param>
    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(20)]
    [InlineData(232)]
    public void StackPayloadHasZeroTailAndNoRetainedStorage(int bytes)
    {
        using var device = new Direct3D12Device(null!);
        int words = Direct3D12ShaderTransfer.ValidateRootSize(bytes);
        Span<byte> payload = stackalloc byte[words * 4];
        payload.Clear();
        BytesRoot.TransferSize = bytes;
        BytesRoot value = default;
        ShaderRootArguments root = Direct3D12ShaderTransfer.CreateRoot(device, in value, payload).Root;
        Assert.All(payload[..bytes].ToArray(), item => Assert.Equal((byte)37, item));
        Assert.All(payload[bytes..].ToArray(), item => Assert.Equal((byte)0, item));
        Assert.Null(typeof(ShaderRootArguments).GetProperty("Storage"));
        Assert.Null(root.References);
        payload.Fill(99);
        Assert.False(typeof(IDisposable).IsAssignableFrom(typeof(ShaderRootArguments)));
        Assert.Null(typeof(Direct3D12Device).Assembly.GetType("Lumyte.Graphics.Direct3D12.Direct3D12RootStorage"));
        Assert.True(typeof(Direct3D12Device).Assembly.GetType("Lumyte.Graphics.Direct3D12.Direct3D12ShaderValueWriter", true)!.IsByRefLike);
    }

    /// <summary>Every application constant buffer is checked, but internal declarations are not roots.</summary>
    [Fact]
    public void CapacityChecksAllApplicationNamesAndSkipsInternals()
    {
        string Parameter(string name, int size) => $$$$"""
            {"name":"{{{{name}}}}","type":{"kind":"constantBuffer","elementType":{"kind":"struct","name":"Root","sizes":[{"kind":"uniform","value":{{{{size}}}}}],"fields":[]}}}
            """;
        ShaderTargetData Target(params string[] parameters) => new(ShaderTarget.Dxil, ShaderStage.Compute, "main", "test", "row-major", [], "{\"parameters\":[" + string.Join(',', parameters) + "]}");
        PipelineValidation.RootCapacity(Target(Parameter("lumyteDrawInfo", 4096), Parameter("__lumyte_schema_Root", 4096), Parameter("custom", 232)));
        Assert.Throws<NotSupportedException>(() => PipelineValidation.RootCapacity(Target(Parameter("first", 4), Parameter("second", 236))));
    }
}
