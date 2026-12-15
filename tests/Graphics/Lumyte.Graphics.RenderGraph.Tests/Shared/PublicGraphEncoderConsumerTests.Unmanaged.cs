using System.Numerics;
using System.Runtime.InteropServices;

namespace Lumyte.Graphics.RenderGraph.Tests;

/// <summary>Checks ordinary unmanaged public graph arguments and storage.</summary>
public sealed partial class PublicGraphEncoderConsumerTests
{
    [StructLayout(LayoutKind.Explicit, Size = 128)]
    private struct PlainInputs
    {
        [FieldOffset(0)]
        public float Float;

        [FieldOffset(4)]
        public int Int;

        [FieldOffset(8)]
        public uint UInt;

        [FieldOffset(16)]
        public Vector2 Vector2;

        [FieldOffset(32)]
        public Vector3 Vector3;

        [FieldOffset(48)]
        public Vector4 Vector4;

        [FieldOffset(64)]
        public Matrix4x4 Matrix;
    }
}
