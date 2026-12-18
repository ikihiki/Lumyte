namespace Lumyte.Graphics.Abstractions;

/// <summary>Contains backend-resolved capability values without owning GPU resources.</summary>
public sealed record DeviceCaps
{
    /// <summary>Gets the supported compiled shader target.</summary>
    public ShaderTarget ShaderTarget { get; init; }

    /// <summary>Gets a value indicating whether another frame can prepare independent resources while presentation finishes.</summary>
    /// <remarks>Hosts must still wait for the previous surface image to be released before acquiring it again.</remarks>
    public bool SupportsFrameOverlap { get; init; }

    /// <summary>Gets a value indicating whether rendering can be submitted after acquisition immediately before same-queue composition.</summary>
    /// <remarks>The host must record the write-to-read barrier and retain resources for both submissions.</remarks>
    public bool SupportsOrderedPresentation { get; init; }

    /// <summary>Gets a value indicating whether overlapping instances blend in increasing instance order.</summary>
    /// <remarks>Applies to color attachment blending for both direct and indexed draws, not to shader memory accesses.</remarks>
    public bool SupportsOrderedInstanceBlending { get; init; }

    /// <summary>Gets a value indicating whether texture and sampler references can vary between invocations of a draw.</summary>
    /// <remarks>The argument table's per-draw binding limits still apply.</remarks>
    public bool SupportsNonUniformTextureIndexing { get; init; }

    /// <summary>Gets a value indicating whether the backend prefers avoiding cross-draw argument table sharing.</summary>
    public bool PreferDrawLocalArgumentTables { get; init; }

    /// <summary>Gets effective argument helper slot spans and physical binding budgets.</summary>
    public ArgumentTableBindingLimits ArgumentTableBindingLimits { get; init; } = new();

    /// <summary>Gets the supported portable feature flags.</summary>
    public GraphicsFeatures Features { get; init; } = GraphicsFeatures.None;

    /// <summary>Gets enabled mesh limits, or null when unsupported.</summary>
    public MeshShaderLimits? MeshShaderLimits { get; init; }

    /// <summary>Gets enabled task limits, or null when unsupported.</summary>
    public TaskShaderLimits? TaskShaderLimits { get; init; }

    /// <summary>Gets the maximum buffer allocation size in bytes.</summary>
    public ulong MaxBufferSize { get; init; }

    /// <summary>Gets the maximum storage binding size in bytes.</summary>
    public ulong MaxStorageBufferBindingSize { get; init; }

    /// <summary>Gets the maximum two-dimensional texture extent in texels.</summary>
    public uint MaxTextureDimension2D { get; init; }

    /// <summary>Gets the maximum two-dimensional texture array layer count.</summary>
    public uint MaxTextureArrayLayers { get; init; }

    /// <summary>Gets the maximum color attachment count.</summary>
    public uint MaxColorAttachments { get; init; }

    /// <summary>Gets the maximum sampled texture count per shader stage.</summary>
    public uint MaxSampledTexturesPerStage { get; init; }

    /// <summary>Gets the maximum sampler count per shader stage.</summary>
    public uint MaxSamplersPerStage { get; init; }

    /// <summary>Gets the maximum supported sampler anisotropy; one means anisotropic filtering is unavailable.</summary>
    public ushort MaxSamplerAnisotropy { get; init; } = 1;

    /// <summary>Gets the maximum uniform buffer count per shader stage.</summary>
    public uint MaxUniformBuffersPerStage { get; init; }

    /// <summary>Gets the maximum storage buffer count per shader stage.</summary>
    public uint MaxStorageBuffersPerStage { get; init; }

    /// <summary>Gets the maximum compute invocations per workgroup.</summary>
    public uint MaxComputeInvocationsPerWorkgroup { get; init; }

    /// <summary>Gets the available shared memory in bytes per compute workgroup, or zero if unknown.</summary>
    public uint MaxComputeSharedMemoryBytes { get; init; }

    /// <summary>Gets the required GPU buffer copy offset alignment in bytes.</summary>
    public uint CopyBufferOffsetAlignment { get; init; } = 1;

    /// <summary>Gets the required GPU buffer copy length alignment in bytes.</summary>
    public uint CopyBufferSizeAlignment { get; init; } = 1;

    /// <summary>Gets the required encoded image copy row alignment in bytes.</summary>
    public uint CopyBytesPerRowAlignment { get; init; } = 1;

    /// <summary>Gets the required native storage binding offset alignment in bytes.</summary>
    public uint StorageBufferOffsetAlignment { get; init; } = 1;

    /// <summary>Gets the maximum dispatch group count per axis.</summary>
    public uint MaxComputeWorkgroupsPerDimension { get; init; }

    /// <summary>Gets the maximum workgroup size on X.</summary>
    public uint MaxComputeWorkgroupSizeX { get; init; }

    /// <summary>Gets the maximum workgroup size on Y.</summary>
    public uint MaxComputeWorkgroupSizeY { get; init; }

    /// <summary>Gets the maximum workgroup size on Z.</summary>
    public uint MaxComputeWorkgroupSizeZ { get; init; }
}
