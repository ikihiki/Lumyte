using System.Runtime.InteropServices;
using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks one handwritten codec at both synchronous transfer boundaries.</summary>
public sealed partial class UnifiedManualTransferTests
{
    /// <summary>The same manual struct writes independently owned root and upload bytes.</summary>
    [Fact]
    public void ManualStructSupportsRootAndTypedUpload()
    {
        var value = new ManualValue { Value = 7 };
        int encodes = 0;
        byte[] Encode(ShaderValue reference)
        {
            encodes++;
            throw new InvalidOperationException("A numeric-only codec cannot encode references.");
        }

        using TestRootOwner root = TestShaderTransfer.Create(in value, size => new TestRootStorage(size), Encode, diagnostic: null);
        TestRootStorage nativeBacking = Assert.IsType<TestRootStorage>(root.Storage);
        Assert.Equal(4, root.WireSize);
        Assert.Equal(4, nativeBacking.Size);
        Assert.Equal(7u, MemoryMarshal.Read<uint>(nativeBacking.Bytes));
        Assert.All(nativeBacking.Bytes[4..], item => Assert.Equal((byte)0, item));
        Assert.Empty(root.References.References);

        value.Value = 13;
        using var upload = new MappedBuffer(ManualValue.TransferSize);
        var metadata = new IShaderReferenceMetadata?[1];
        TestShaderDataUpload.CopyFrom<ManualValue>(new[] { value }, upload, 0, metadata, Encode, diagnostic: null);
        Assert.Equal(13u, MemoryMarshal.Read<uint>(upload.Bytes));
        Assert.Empty(Assert.IsType<ShaderDependencyMetadata>(metadata[0]).References);

        value.Value = 19;
        Assert.Equal(7u, MemoryMarshal.Read<uint>(nativeBacking.Bytes));
        Assert.Equal(13u, MemoryMarshal.Read<uint>(upload.Bytes));
        Assert.All(nativeBacking.Bytes[4..], item => Assert.Equal((byte)0, item));
        Assert.Empty(root.References.References);
        Assert.Empty(Assert.IsType<ShaderDependencyMetadata>(metadata[0]).References);
        Assert.Equal(0, encodes);

        // Closing the public generic interface proves a managed struct implements the contract.
        Assert.Equal(typeof(ManualValue), Assert.Single(typeof(IGraphicsShaderDataBuffer<ManualValue>).GenericTypeArguments));
    }

    /// <summary>A default managed struct cannot silently serialize a missing GPU reference.</summary>
    [Fact]
    public void DefaultManagedStructRejectsMissingReferenceBeforeEncoding()
    {
        UnifiedTransferValue value = default;
        int encodes = 0;
        using var upload = new MappedBuffer(UnifiedTransferSize());
        byte[] Encode(ShaderValue reference)
        {
            encodes++;
            return new byte[16];
        }

        Assert.Throws<ArgumentException>(() => TestShaderDataUpload.CopyFrom<UnifiedTransferValue>([value], upload, 0, new IShaderReferenceMetadata?[1], Encode, diagnostic: null));
        Assert.Equal(0, encodes);
    }
}
