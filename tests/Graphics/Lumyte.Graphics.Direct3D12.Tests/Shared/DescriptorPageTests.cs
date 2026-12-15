using System.Runtime.InteropServices;
using Xunit;

namespace Lumyte.Graphics.Direct3D12.Tests;

/// <summary>Checks independent GPU results after table allocations cross shared heap pages.</summary>
[Trait("Execution", "Integration")]
public sealed partial class DescriptorPageTests
{
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct PagingRoot
    {
        public uint Index;
    }
}
