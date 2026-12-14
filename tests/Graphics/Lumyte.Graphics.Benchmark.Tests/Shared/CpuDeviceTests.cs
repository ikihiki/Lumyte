using System.Runtime.InteropServices;
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Benchmark.Tests;

/// <summary>Functional contracts for managed recording, not hardware rendering or timing.</summary>
public sealed partial class CpuDeviceTests
{
    private readonly record struct NumericArguments(int Value) : IShaderArguments
    {
        public static string ShaderTypeName => "NumericArguments";

        public static int TransferSize => 4;

        public static int ReferenceCount => 0;

        public void Write<TWriter>(ref TWriter writer)
            where TWriter : IShaderValueWriter, allows ref struct
        {
            int value = Value;
            writer.WriteValue(MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(in value, 1)));
        }
    }
}
