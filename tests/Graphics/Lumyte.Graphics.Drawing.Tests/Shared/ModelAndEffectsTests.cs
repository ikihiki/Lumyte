using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Drawing.Tests;

/// <summary>Checks compiled shader ABI compatibility and model rendering state without a GPU.</summary>
public sealed partial class ModelAndEffectsTests
{
    private sealed class TestReference<T> : IGpuRef<T>
    {
        public ulong Count => 1;

        public IGpuRef<T> GetElement(ulong index) => index == 0 ? this : throw new ArgumentOutOfRangeException(nameof(index));
    }

    private sealed class MemoryStorage(int size) : ITestShaderRootStorage
    {
        private readonly byte[] _bytes = new byte[size];

        public int Size => _bytes.Length;

        public void Write(ReadOnlySpan<byte> bytes, int offset) => bytes.CopyTo(_bytes.AsSpan(offset));

        public void Seal()
        {
        }

        public void Dispose()
        {
        }
    }
}
