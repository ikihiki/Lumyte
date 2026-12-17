using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.Graphics.Direct3D12.Tests;

/// <summary>Category-specific test cases.</summary>
public sealed partial class ResourceValidationCacheTests
{
    /// <summary>Stable registrations scan once; changed slots are validated immediately.</summary>
    [AgilityFact]
    [Trait("Execution", "Gpu")]
    public void StableTableSkipsScanningAndReplacementsInvalidate()
    {
        using var device = Direct3D12Device.Create(new() { UseWarp = true, EnableDebugLayer = true });
        using IGraphicsBuffer<uint> first = device.CreateBuffer<uint>(new() { Count = 4, Usage = BufferUsage.ShaderRead });
        using IGraphicsBuffer<uint> second = device.CreateBuffer<uint>(new() { Count = 4, Usage = BufferUsage.ShaderRead });
        using var table = new Direct3D12ArgumentTable(device, new() { BufferCapacity = 1 });
        table.WriteBuffer(0, first.SliceElements(0, 4));
        Direct3D12ShaderBinding binding = table.GetBinding(table.SnapshotRegistrations());
        for (int i = 0; i < 100; i++)
        {
            binding.ValidateResources();
        }

        Assert.Equal(1, binding.ResourceValidationPasses);
        table.WriteBuffer(0, first.SliceElements(0, 4));
        binding.ValidateResources();
        Assert.Equal(1, binding.ResourceValidationPasses);
        table.WriteBuffer(0, second.SliceElements(0, 4));
        binding.ValidateResources();
        Assert.Equal(2, binding.ResourceValidationPasses);
        second.Dispose();
        Assert.Throws<ObjectDisposedException>(binding.ValidateResources);
        table.WriteBuffer(0, first.SliceElements(0, 4));
        binding.ValidateResources();
        table.ReleaseBuffer(0);
        first.Dispose();
        binding.ValidateResources();
        Assert.Empty(table.SnapshotRegistrations());
    }

    /// <summary>A warm validation cannot allow a newly CPU-mapped shader buffer.</summary>
    /// <returns>The asynchronous verification.</returns>
    [AgilityFact]
    [Trait("Execution", "Gpu")]
    public async Task MappingInvalidatesAndUnmappingRestoresValidationAsync()
    {
        using var device = Direct3D12Device.Create(new() { UseWarp = true, EnableDebugLayer = true });
        using IGraphicsBuffer<uint> buffer = device.CreateBuffer<uint>(new() { Count = 4, Memory = MemoryPreference.Upload, Usage = BufferUsage.ShaderRead });
        using var table = new Direct3D12ArgumentTable(device, new() { BufferCapacity = 1 });
        table.WriteBuffer(0, buffer.SliceElements(0, 4));
        Direct3D12ShaderBinding binding = table.GetBinding(table.SnapshotRegistrations());
        binding.ValidateResources();
        binding.ValidateResources();
        Assert.Equal(1, binding.ResourceValidationPasses);
        await buffer.MapAsync();
        Assert.Throws<InvalidOperationException>(binding.ValidateResources);
        buffer.Unmap();
        binding.ValidateResources();
        binding.ValidateResources();
        Assert.Equal(3, binding.ResourceValidationPasses);
    }

    /// <summary>Views, underlying textures and samplers retain independent lifetime checks.</summary>
    /// <param name="kind">The resource to dispose after warming the cache.</param>
    [AgilityTheory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [Trait("Execution", "Gpu")]
    public void DisposalOfAnyReferencedResourceInvalidates(int kind)
    {
        using var device = Direct3D12Device.Create(new() { UseWarp = true, EnableDebugLayer = true });
        using IGraphicsTexture texture = device.CreateTexture(new() { Width = 4, Height = 4, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.Sampled });
        using IGraphicsTextureView view = texture.CreateView();
        using IGraphicsSampler sampler = device.CreateSampler(new());
        using var table = new Direct3D12ArgumentTable(device, new() { TextureCapacity = 1, SamplerCapacity = 1 });
        table.WriteTexture(0, view);
        table.WriteSampler(0, sampler);
        Direct3D12ShaderBinding binding = table.GetBinding(table.SnapshotRegistrations());
        binding.ValidateResources();
        binding.ValidateResources();
        Assert.Equal(1, binding.ResourceValidationPasses);
        IDisposable resource = kind switch { 0 => view, 1 => texture, _ => sampler };
        resource.Dispose();
        Assert.Throws<ObjectDisposedException>(binding.ValidateResources);
    }
}
