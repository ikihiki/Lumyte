using System.Runtime.InteropServices;
using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Guards the schema-free path independently of Debug or Release compilation.</summary>
public sealed partial class OptionalLayoutCostTests
{
    private static void AssertStaticProvider(ShaderValueSnapshot snapshot)
    {
        Func<IReadOnlyList<ShaderTransferField>> provider = Assert.IsType<Func<IReadOnlyList<ShaderTransferField>>>(snapshot.DiagnosticFields);
        Assert.Null(provider.Target);
        Assert.True(provider.Method.IsStatic);
        Assert.True(provider.Method.IsGenericMethod);
        Assert.Equal("ArgumentFields", provider.Method.Name);
        Assert.Equal(typeof(ShaderTransfer), provider.Method.DeclaringType);
        Assert.Equal(snapshot.DiagnosticType, Assert.Single(provider.Method.GetGenericArguments()));
    }

    private readonly record struct TypeOnlyArguments(uint Value) : IShaderArguments
    {
        public static string ShaderTypeName => "TypeOnly";

        public static int TransferSize => sizeof(uint);

        public static int ReferenceCount => 0;

        public static IReadOnlyList<ShaderTransferField> TransferFields => [new("Value", 0, sizeof(uint), typeof(uint))];

        public void Write<TWriter>(ref TWriter writer)
            where TWriter : IShaderValueWriter, allows ref struct => writer.WriteValue(MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(in this, 1)));
    }

    private readonly record struct PlainValue(uint Value);

    private struct CountedArguments : IShaderArguments
    {
        public static int Probes;

        public static string ShaderTypeName => "Counted";

        public static int TransferSize => sizeof(uint);

        public static int ReferenceCount => 0;

        public static IReadOnlyList<ShaderTransferField> TransferFields
        {
            get
            {
                Interlocked.Increment(ref Probes);
                return [new("Value", 0, sizeof(uint), typeof(uint))];
            }
        }

        public void Write<TWriter>(ref TWriter writer)
            where TWriter : IShaderValueWriter, allows ref struct
        {
            uint value = 17;
            writer.WriteValue(MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(in value, 1)));
        }
    }
}
