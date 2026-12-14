using System.Runtime.InteropServices;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Shared;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Preserves explicit direct-upload diagnostics for handwritten argument providers.</summary>
public sealed partial class ShaderUploadDiagnosticTests
{
    /// <summary>Managed struct uploads use static metadata when diagnostics are enabled.</summary>
    [Fact]
    public void ManagedStructStaticMetadataRemainsCompatible()
    {
        using var storage = new MappedBuffer();
        var value = new InstanceData { Number = 37 };
        var metadata = new IShaderReferenceMetadata?[1];
        ShaderDataLayout layout = CreateLayout();

        ShaderValueSnapshot snapshot = IShaderArguments.Capture(in value);
        ShaderValueSnapshot copy = snapshot.Copy();
        Assert.Equal(0, InstanceData.Probes);
        TestShaderDataUpload.CopyFrom<InstanceData>(new[] { value }, storage, 0, metadata, UnexpectedReference, null);
        Assert.Equal(0, InstanceData.Probes);
        Assert.Single(copy.GetDiagnosticFields());
        Assert.Equal(1, InstanceData.Probes);
        Assert.Same(copy.GetDiagnosticFields(), snapshot.GetDiagnosticFields());
        Assert.Equal(1, InstanceData.Probes);
        TestShaderDataUpload.CopyFrom<InstanceData>(new[] { value }, storage, 0, metadata, UnexpectedReference, layout);
        Assert.Equal(2, InstanceData.Probes);
        Assert.Equal(37U, MemoryMarshal.Read<uint>(storage.Bytes));
        Assert.Empty(Assert.IsAssignableFrom<IShaderReferenceMetadata>(metadata[0]).References);
    }

    /// <summary>Value-type uploads derive fields from their type without querying an instance provider.</summary>
    /// <param name="enabled">Whether a compiled diagnostic layout is supplied.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void StructTypeMetadataRemainsCompatible(bool enabled)
    {
        using var storage = new MappedBuffer();
        var value = new TypeData { Number = 73 };
        var metadata = new IShaderReferenceMetadata?[1];
        ShaderDataLayout layout = CreateLayout();

        Assert.Single(StaticFields<TypeData>());
        TestShaderDataUpload.CopyFrom<TypeData>(new[] { value }, storage, 0, metadata, UnexpectedReference, enabled ? layout : null);

        Assert.Equal(73U, MemoryMarshal.Read<uint>(storage.Bytes));
        Assert.Empty(Assert.IsAssignableFrom<IShaderReferenceMetadata>(metadata[0]).References);
    }
}
