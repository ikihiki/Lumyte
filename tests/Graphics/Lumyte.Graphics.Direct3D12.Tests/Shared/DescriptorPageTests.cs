using System.Runtime.InteropServices;

namespace Lumyte.Graphics.Direct3D12.Tests;

/// <summary>Checks independent GPU results after table allocations cross shared heap pages.</summary>
public sealed partial class DescriptorPageTests
{
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct PagingRoot
    {
        public uint Index;
    }
}
