using System.Runtime.InteropServices;
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Tests;

internal partial struct GetterOnlyArguments(uint number) : IShaderArguments
{
    private Wire _wire = new() { Number = number };

    public partial uint Number { get; }

    private struct Wire
    {
        public uint Number;
    }
}

internal partial struct ReadonlyStorageArguments(uint number) : IShaderArguments
{
    private readonly Wire _wire = new(number);

    public readonly partial uint Number { get; }

    private readonly struct Wire(uint number)
    {
        public readonly uint Number = number;
    }
}

internal readonly partial struct ReadonlyOuterArguments(uint number) : IShaderArguments
{
    private readonly Wire _wire = new(number);

    public partial uint Number { get; }

    private readonly struct Wire(uint number)
    {
        public readonly uint Number = number;
    }
}

internal partial struct RestrictedSetterArguments : IShaderArguments
{
    private Wire _wire;

    public partial uint Number { get; private set; }

    public partial uint ReadonlyNumber { readonly get; private set; }

    internal partial uint NumberFromInternal { get; set; }

    internal uint HiddenNumber => PrivateNumber;

    private partial uint PrivateNumber { get; set; }

    internal void Change(uint number)
    {
        Number = number;
        ReadonlyNumber = number + 1;
        PrivateNumber = number + 2;
    }

    private struct Wire
    {
        public uint Number;

        public uint ReadonlyNumber;

        public uint NumberFromInternal;

        public uint PrivateNumber;
    }
}

internal partial struct ManagedOuterArguments : IShaderArguments
{
    private Wire _wire;

    public partial uint Number { get; set; }

    public IGpuRef<uint>? Reference { get; set; }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct Wire
    {
        public uint Number;

        public ShaderReferenceSlot Reference;
    }
}

/// <summary>Compiles defining partial properties and executes their private-wire transfers.</summary>
public sealed partial class PartialPropertyCompatibilityTests
{
    private static uint ReadNumber<T>(in T value)
        where T : struct, IShaderArguments
        => MemoryMarshal.Read<uint>(IShaderArguments.Capture(in value).Data.Span);
}
