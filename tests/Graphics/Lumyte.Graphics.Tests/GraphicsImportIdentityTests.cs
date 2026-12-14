using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Benchmarks.Testing;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Pipelines;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks imported allocation identity and synchronization while resource lookup is indexed.</summary>
public sealed class GraphicsImportIdentityTests
{
    private static readonly BarrierScope _read = new(PipelineStage.FragmentShader, ResourceAccess.ShaderRead);

    /// <summary>Equal-valued native objects remain distinct, and later lookup preserves the original scope and name.</summary>
    [Fact]
    public void RawAndShaderImportsUseReferenceIdentityAndKeepFirstScope()
    {
        using var builder = new GraphicsPipelineBuilder();
        using var first = new Allocation();
        using var second = new DerivedAllocation();
        GraphicsPipelineBuffer<Vector4> one = builder.GetOrImportBuffer<Vector4>(first, _read, "first");
        GraphicsPipelineBuffer<Vector4> two = builder.GetOrImportBuffer<Vector4>(second, default, "second");
        Assert.NotSame(one, two);
        Assert.Same(one, builder.GetOrImportBuffer<Vector4>(first, new(PipelineStage.Copy, ResourceAccess.CopyWrite), new string('x', 300)));
        Assert.Equal(_read, one.InitialScope);
        Assert.Equal("first", one.Name);
        Assert.Throws<ArgumentException>(() => builder.ImportBuffer<Vector4>(first, _read));
        Assert.Throws<ArgumentException>(() => builder.GetOrImportShaderDataBuffer<DrawDirectoryEntry2D>(first, _read));

        using var data = new DerivedAllocation();
        GraphicsPipelineShaderDataBuffer<DrawDirectoryEntry2D> shader = builder.GetOrImportShaderDataBuffer<DrawDirectoryEntry2D>(data, _read, "typed");
        Assert.Same(shader, builder.GetOrImportShaderDataBuffer<DrawDirectoryEntry2D>(data, default));
        Assert.Equal(_read, shader.InitialScope);
        Assert.Throws<ArgumentException>(() => builder.GetOrImportBuffer<Vector4>(data, _read));
        builder.Dispose();
        Assert.Throws<ObjectDisposedException>(() => builder.GetOrImportShaderDataBuffer<DrawDirectoryEntry2D>(data, _read));
    }

    /// <summary>A rejected first registration cannot poison the successful retry.</summary>
    [Fact]
    public void InvalidScopeLeavesNoImportIdentityBehind()
    {
        using var builder = new GraphicsPipelineBuilder();
        using var native = new Allocation();
        Assert.Throws<ArgumentException>(() => builder.ImportBuffer<Vector4>(native, new(PipelineStage.Host, ResourceAccess.HostWrite)));
        GraphicsPipelineBuffer<Vector4> imported = builder.GetOrImportBuffer<Vector4>(native, _read);
        Assert.Same(imported, builder.GetOrImportBuffer<Vector4>(native, default));
    }

    /// <summary>Texture aliases retain strict initial-state matching and are local to one builder.</summary>
    [Fact]
    public void TextureImportsRejectConflictingInitialStatesAndDoNotCrossBuilders()
    {
        using var device = new CpuGraphicsDevice();
        using IGraphicsTexture texture = device.CreateTexture(new() { Width = 4, Height = 4, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.Sampled | TextureUsage.CopyDestination });
        using var first = new GraphicsPipelineBuilder(device);
        using var second = new GraphicsPipelineBuilder(device);
        Assert.Null(first.SessionImportedTexture(texture));
        GraphicsPipelineTexture image = first.GetOrImportTexture(texture, TextureState.Sampled, _read);
        Assert.Same(image, first.SessionImportedTexture(texture));
        Assert.Same(image, first.GetOrImportTexture(texture, TextureState.Sampled, _read));
        Assert.Throws<ArgumentException>(() => first.GetOrImportTexture(texture, TextureState.CopyDestination, new(PipelineStage.Copy, ResourceAccess.CopyWrite)));
        Assert.NotSame(image, second.GetOrImportTexture(texture, TextureState.Undefined, default));
    }

    /// <summary>Pass-local imports remain reusable only by their original pass.</summary>
    [Fact]
    public void PassLocalLookupKeepsOwnerRestrictions()
    {
        using var builder = new GraphicsPipelineBuilder();
        using var native = new Allocation();
        GraphicsPipelinePass first = builder.AddPass("first", _ => { });
        GraphicsPipelinePass second = builder.AddPass("second", _ => { });
        GraphicsPipelineBuffer<Vector4> local = builder.LocalBuffer<Vector4>(first, native, _read);
        Assert.Same(local, builder.LocalBuffer<Vector4>(first, native, _read));
        Assert.Same(local, builder.GetOrImportBuffer<Vector4>(native, default));
        Assert.Throws<ArgumentException>(() => builder.LocalBuffer<Vector4>(second, native, _read));
    }

    /// <summary>Sampler registration bypasses normal resource validation but still preserves the first matching kind.</summary>
    [Fact]
    public void MixedNativeKindsPreserveTypedAndUntypedFirstMatches()
    {
        using var builder = new GraphicsPipelineBuilder();
        using var native = new Allocation();
        GraphicsPipelineSampler sampler = builder.GetSamplerResource(native);
        GraphicsPipelineBuffer<Vector4> buffer = builder.ImportBuffer<Vector4>(native, _read);
        Assert.Same(sampler, builder.GetSamplerResource(native));
        Assert.Same(buffer, builder.GetOrImportBuffer<Vector4>(native, default));
        GraphicsPipelinePass pass = builder.AddPass("owner", _ => { });
        Assert.Throws<ArgumentException>(() => builder.LocalBuffer<Vector4>(pass, native, _read));
    }

    // Different interface views deliberately share one backend identity. Equality
    // must never participate in graph import lookup.
    private class Allocation : IGraphicsBuffer<Vector4>, IGraphicsShaderDataBuffer<DrawDirectoryEntry2D>, IGraphicsSampler
    {
        public ulong SizeInBytes => 64;

        public BufferLayout<Vector4> Layout => new(16, 16, 1, 1);

        public ulong Count => 4;

        public BufferUsage Usage => BufferUsage.ShaderRead | BufferUsage.CopySource | BufferUsage.CopyDestination;

        public MemoryPreference Memory => MemoryPreference.Automatic;

        public bool IsMapped => false;

        public ulong ShaderElementStrideInBytes => 16;

        public SamplerDesc Desc { get; } = new();

        public override bool Equals(object? obj) => obj is Allocation;

        public override int GetHashCode() => throw new InvalidOperationException("Native value hashing is forbidden.");

        public void Dispose()
        {
        }

        public void ValidateByteRange(ulong offset, ulong length) => throw new NotSupportedException();

        public void CopyBytesFrom(ReadOnlySpan<byte> source, ulong offset, ulong length) => throw new NotSupportedException();

        public void CopyBytesTo(Span<byte> destination, ulong offset, ulong length) => throw new NotSupportedException();

        public ValueTask MapAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public void Unmap() => throw new NotSupportedException();

        public BufferSlice<Vector4> SliceElements(ulong offset, ulong count) => new(this, offset, count);

        public void CopyFrom(ReadOnlySpan<Vector4> source) => throw new NotSupportedException();

        public void CopyTo(Span<Vector4> destination) => throw new NotSupportedException();

        public void CopyFrom(ReadOnlySpan<DrawDirectoryEntry2D> source, ulong elementOffset = 0) => throw new NotSupportedException();

        ShaderDataSlice<DrawDirectoryEntry2D> IGraphicsShaderDataBuffer<DrawDirectoryEntry2D>.SliceElements(ulong offset, ulong count) => new(this, offset, count);
    }

    private sealed class DerivedAllocation : Allocation
    {
    }
}
