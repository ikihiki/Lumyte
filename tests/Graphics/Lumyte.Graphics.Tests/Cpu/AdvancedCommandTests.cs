using System.Runtime.InteropServices;
using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks portable indexed, indirect and depth/stencil commands.</summary>
public sealed partial class AdvancedCommandTests
{
    /// <summary>Checks the GPU command wire layouts including signed baseVertex.</summary>
    [Fact]
    public void IndirectRecordsMatchGpuCommandLayout()
    {
        Assert.Equal(16, Marshal.SizeOf<DrawIndirectArguments>());
        Assert.Equal(20, Marshal.SizeOf<DrawIndexedIndirectArguments>());
        Assert.Equal(12, Marshal.SizeOf<DispatchIndirectArguments>());
        Assert.Equal(12, Marshal.OffsetOf<DrawIndexedIndirectArguments>(nameof(DrawIndexedIndirectArguments.BaseVertex)).ToInt32());
        Assert.Equal(16, Marshal.OffsetOf<DrawIndexedIndirectArguments>(nameof(DrawIndexedIndirectArguments.FirstInstance)).ToInt32());
    }
}
