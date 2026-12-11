using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Validation;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks that shrinking active ranges never admits old or uninitialized tail references.</summary>
public sealed class ShaderDependencyRangeTests
{
    /// <summary>Range snapshots preserve untouched data while collecting only references actually read.</summary>
    [Fact]
    public void SmallerRangeIgnoresStaleTailAndCopiesOnlySelectedElements()
    {
        var first = new Reference();
        var tail = new Reference();
        var next = new Reference();
        var snapshot = new ValidationShaderDependencies(3, 16, false);
        snapshot = snapshot.Replace(0, [new ShaderDependencyMetadata([first]), new ShaderDependencyMetadata([tail])]);
        Assert.Same(first, Assert.Single(snapshot.Slice(0, 16).References));
        Assert.Throws<InvalidOperationException>(() => snapshot.Slice(0, 48));
        ValidationShaderDependencies updated = snapshot.Replace(0, [new ShaderDependencyMetadata([next])]);
        Assert.Same(next, Assert.Single(updated.Slice(0, 16).References));
        Assert.Same(tail, Assert.Single(updated.Slice(16, 16).References));
        Assert.Same(first, Assert.Single(snapshot.Slice(0, 16).References));

        var destination = new ValidationShaderDependencies(4, 16, false);
        destination = destination.Copy(updated, 1, 2, 1);
        Assert.Same(tail, Assert.Single(destination.Slice(32, 16).References));
        Assert.Throws<InvalidOperationException>(() => destination.Slice(0, 16));
        Assert.Throws<InvalidOperationException>(() => destination.Slice(48, 16));
        Assert.Throws<ArgumentOutOfRangeException>(() => updated.Slice(1, 16));
        Assert.Throws<ArgumentOutOfRangeException>(() => updated.Slice(16, 33));
    }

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
