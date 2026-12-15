using System.Runtime.InteropServices;
using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.Graphics.Direct3D12.Tests;

/// <summary>Checks native-root capacity and immutable CPU generations without a Windows device.</summary>
[Trait("Execution", "Integration")]
public sealed partial class RootConstantCapacityTests
{
    [StructLayout(LayoutKind.Sequential, Size = 233)]
    private struct OversizeWire
    {
    }

    private readonly struct Oversize : IShaderArguments
    {
        /// <inheritdoc />
        public static string ShaderTypeName => "Oversize";

        /// <inheritdoc />
        public static int TransferSize => 233;

        public static int ReferenceCount => 0;

        /// <inheritdoc />
        public void Write<TWriter>(ref TWriter writer)
            where TWriter : IShaderValueWriter, allows ref struct => throw new InvalidOperationException("Must reject before writing.");
    }

    private struct BytesRoot : IShaderArguments
    {
        public static string ShaderTypeName => "Bytes";

        public static int TransferSize { get; set; }

        public static int ReferenceCount => 0;

        public void Write<TWriter>(ref TWriter writer)
            where TWriter : IShaderValueWriter, allows ref struct
        {
            byte[] bytes = Enumerable.Repeat((byte)37, TransferSize).ToArray();
            writer.WriteValue(bytes);
        }
    }
}
