using Lumyte.Graphics.Abstractions;
using Silk.NET.Vulkan;

namespace Lumyte.Graphics.Vulkan;

internal sealed unsafe class VulkanShaderBinding : IDisposable
{
    private readonly IShaderReference[] _registrations;
    private readonly VulkanArgumentTable _table;
    private VulkanDescriptorAllocator.Lease? _lease;
    private int _references = 1;

    internal VulkanShaderBinding(VulkanDevice owner, VulkanArgumentTable table, IShaderReference[] descriptors, DescriptorSetLayout layout, DescriptorLayoutKey shape)
    {
        _registrations = descriptors;
        _table = table;
        ValidateResources();
        if (shape.Textures > owner.Caps.MaxSampledTexturesPerStage || shape.Samplers > owner.Caps.MaxSamplersPerStage)
        {
            throw new NotSupportedException("Native descriptor slots exceed the device's per-stage limits.");
        }

        _lease = owner.Descriptors.Allocate(layout, shape.Textures, shape.Samplers);
        Native = _lease.Native;
        try
        {
            if (descriptors.Length != 0)
            {
                WriteDescriptors(owner);
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    internal DescriptorSet Native { get; }

    public void Dispose()
    {
        if (Interlocked.Decrement(ref _references) == 0)
        {
            _lease?.Dispose();
            _lease = null;
        }

        GC.KeepAlive(_registrations);
        GC.KeepAlive(_table);
    }

    internal static DescriptorSetLayout CreateLayout(VulkanDevice owner, uint textures = 1, uint samplers = 1)
    {
        DescriptorSetLayoutBinding* bindings = stackalloc DescriptorSetLayoutBinding[2];
        bindings[0] = new() { Binding = 0, DescriptorCount = Math.Max(1, textures), DescriptorType = DescriptorType.SampledImage, StageFlags = owner.GraphicsShaderStages | VulkanPushConstants.ComputeStages };
        bindings[1] = new() { Binding = 1, DescriptorCount = Math.Max(1, samplers), DescriptorType = DescriptorType.Sampler, StageFlags = owner.GraphicsShaderStages | VulkanPushConstants.ComputeStages };
        DescriptorBindingFlags* flags = stackalloc DescriptorBindingFlags[2] { DescriptorBindingFlags.PartiallyBoundBit, DescriptorBindingFlags.PartiallyBoundBit };
        var extension = new DescriptorSetLayoutBindingFlagsCreateInfo { SType = StructureType.DescriptorSetLayoutBindingFlagsCreateInfo, BindingCount = 2, PBindingFlags = flags };
        var info = new DescriptorSetLayoutCreateInfo { SType = StructureType.DescriptorSetLayoutCreateInfo, PNext = &extension, BindingCount = 2, PBindings = bindings };
        owner.CheckResult(owner.Api.CreateDescriptorSetLayout(owner.NativeDevice, &info, null, out DescriptorSetLayout layout), "CreateDescriptorSetLayout");
        return layout;
    }

    internal void ValidateResources()
    {
        foreach (IShaderReference registration in _registrations)
        {
            if (registration.Resource is VulkanTextureView view)
            {
                _ = view.Native;
                _ = ((VulkanTexture)view.Texture).Native;
            }
            else if (registration.Resource is VulkanSampler sampler)
            {
                _ = sampler.Native;
            }
        }
    }

    internal void Retain() => Interlocked.Increment(ref _references);

    private void WriteDescriptors(VulkanDevice owner)
    {
        // Bound stack usage independently of the device limits. Preserve sparse slots.
        int capacity = Math.Min(32, _registrations.Length);
        DescriptorImageInfo* images = stackalloc DescriptorImageInfo[capacity];
        WriteDescriptorSet* writes = stackalloc WriteDescriptorSet[capacity];
        int offset = 0;
        while (offset < _registrations.Length)
        {
            int count = Math.Min(capacity, _registrations.Length - offset);
            for (int i = 0; i < count; i++)
            {
                IShaderReference entry = _registrations[offset + i];
                var write = new WriteDescriptorSet
                {
                    SType = StructureType.WriteDescriptorSet,
                    DstSet = Native,
                    DstArrayElement = entry.Slot,
                    DescriptorCount = 1,
                    PImageInfo = &images[i],
                };
                if (entry.Resource is VulkanTextureView view)
                {
                    images[i] = new() { ImageView = view.Native, ImageLayout = ImageLayout.ShaderReadOnlyOptimal };
                    write.DstBinding = 0;
                    write.DescriptorType = DescriptorType.SampledImage;
                }
                else
                {
                    images[i] = new() { Sampler = ((VulkanSampler)entry.Resource).Native };
                    write.DstBinding = 1;
                    write.DescriptorType = DescriptorType.Sampler;
                }

                writes[i] = write;
            }

            owner.Api.UpdateDescriptorSets(owner.NativeDevice, (uint)count, writes, 0, null);
            offset += count;
        }
    }
}
