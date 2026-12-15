using System.Runtime.InteropServices;
using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks that ordinary resource helpers select final-storage unmanaged encoder overloads.</summary>
public sealed partial class ShaderResourcesUnmanagedTests
{
    /// <summary>Each helper forwards raw values and execution arguments without a compatibility snapshot.</summary>
    /// <param name="operation">Draw, indexed draw, or compute dispatch.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void HelpersSelectUnmanagedOverloadAndCopyAtCall(int operation)
    {
        using var plan = new ArgumentTablePlan(new NumericDevice());
        ShaderResources resources = plan.CreateShaderResources();
        plan.ConfigureExecution(resources, operation == 2 ? 0u : 1u);
        plan.MaterializeResources([resources]);
        Assert.Empty(plan.Tables);
        using var encoder = new RawEncoder();
        var value = new Color(0x12345678u);
        Invoke(resources, encoder, in value, operation);
        value = new Color(0xabcdef01u);

        Assert.Equal(1, encoder.RawSetCount);
        Assert.Equal(0, encoder.TableSetCount);
        Assert.NotNull(encoder.Root);
        Assert.Equal("scene", encoder.Root.RootParameter);
        Assert.Equal("PixelColor", encoder.Root.ShaderTypeName);
        Assert.Equal(4, encoder.Root.WireSize);
        Assert.Empty(encoder.Root.References.References);
        Assert.Equal(0x12345678u, MemoryMarshal.Read<uint>(encoder.Storage!.Bytes));
        Assert.Equal(1, encoder.Storage.Writes);
        Assert.Equal(operation == 0 ? 1 : 0, encoder.DrawCount);
        Assert.Equal(operation == 1 ? 1 : 0, encoder.IndexedDrawCount);
        Assert.Equal(operation == 2 ? 1 : 0, encoder.DispatchCount);
        Assert.Equal(operation == 0 ? (7u, 3u, 2u, 5u) : default, encoder.DrawArguments);
        Assert.Equal(operation == 1 ? (11u, 4u, 6u, -2, 8u) : default, encoder.IndexedArguments);
        Assert.Equal(operation == 2 ? (9u, 2u, 3u) : default, encoder.DispatchArguments);
    }

    /// <summary>Collection, execution-kind, and expired-generation checks run before encoder selection.</summary>
    /// <param name="operation">Draw, indexed draw, or compute dispatch.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void InvalidScopesRejectBeforeCallingEncoder(int operation)
    {
        using var plan = new ArgumentTablePlan(new NumericDevice());
        ShaderResources resources = plan.CreateShaderResources();
        using var encoder = new RawEncoder();
        var value = new Color(17);
        Assert.Throws<InvalidOperationException>(() => Invoke(resources, encoder, in value, operation));
        plan.ConfigureExecution(resources, operation == 2 ? 1u : 0u);
        plan.MaterializeResources([resources]);
        Assert.Throws<InvalidOperationException>(() => Invoke(resources, encoder, in value, operation));
        plan.Dispose();
        Assert.Throws<InvalidOperationException>(() => Invoke(resources, encoder, in value, operation));
        Assert.Equal(0, encoder.RawSetCount);
        Assert.Equal(0, encoder.TableSetCount);
        Assert.Equal(0, encoder.DrawCount + encoder.IndexedDrawCount + encoder.DispatchCount);
        Assert.Null(encoder.Storage);
    }
}
