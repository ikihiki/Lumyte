using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks that shrinking active ranges never admits old or uninitialized tail references.</summary>
public sealed partial class ShaderDependencyRangeTests
{
    private sealed class Reference : IShaderReference
    {
        public object Table => this;

        public object Resource => this;

        public ShaderBufferAccess BufferAccess => ShaderBufferAccess.ReadOnly;

        public uint Slot => 0;

        public ulong OffsetInBytes => 0;

        public ulong SizeInBytes => 16;

        public ulong RegistrationOffsetInBytes => 0;

        public ulong RegistrationSizeInBytes => 16;

        public ulong Count => 1;
    }
}
