using Lumyte.Graphics.Abstractions;
using Silk.NET.Core.Native;
using Silk.NET.Vulkan;
using Silk.NET.Vulkan.Extensions.EXT;
using Silk.NET.Vulkan.Extensions.KHR;

namespace Lumyte.Graphics.Vulkan;

/// <summary>Owns a Vulkan 1.3 instance and logical device with cached capabilities.</summary>
public sealed unsafe partial class VulkanDevice : IGraphicDevice, IDisposable
{
    private readonly Vk _api;
    private readonly Instance _instance;
    private readonly Device _device;
    private readonly PhysicalDevice _physicalDevice;
    private readonly Queue _nativeQueue;
    private readonly VulkanPresentation? _presentation;
    private readonly GraphicsDeviceLifetime _lifetime;

    private bool _disposed;

    private VulkanDevice(Vk api, Instance instance, Device device, PhysicalDevice physicalDevice, DeviceCaps caps, uint maxPushConstantsSize, bool supportsCubeArrays, uint queueFamily, bool cacheGraphicsPipelines, VulkanPresentation? presentation = null)
    {
        _lifetime = new(this);
        (_api, _instance, _device, Caps) = (api, instance, device, caps);
        _physicalDevice = physicalDevice;
        _presentation = presentation;
        SupportsCubeArrays = supportsCubeArrays;
        MaxPushConstantsSize = maxPushConstantsSize;
        CacheGraphicsPipelines = cacheGraphicsPipelines;
        QueueFamily = queueFamily;
        api.GetDeviceQueue(device, queueFamily, 0, out _nativeQueue);
        Queue = new VulkanQueue(this);
        Descriptors = new(this);
    }

    /// <inheritdoc />
    public event EventHandler<GraphicsDeviceLostEventArgs>? DeviceLost
    {
        add => _lifetime.DeviceLost += value;
        remove => _lifetime.DeviceLost -= value;
    }

    /// <inheritdoc />
    public bool ValidationEnabled => false;

    /// <inheritdoc />
    public GraphicsDeviceStatus Status => _lifetime.Status;

    /// <inheritdoc />
    public GraphicsDeviceLoss? Loss => _lifetime.Loss;

    /// <inheritdoc />
    public IGraphicsQueue Queue { get; }

    /// <summary>Gets the enabled capabilities and physical device limits captured during creation.</summary>
    public DeviceCaps Caps { get; }

    /// <summary>Gets the physical device push-constant byte limit.</summary>
    public uint MaxPushConstantsSize { get; }

    internal VulkanDescriptorAllocator Descriptors { get; }

    internal bool CacheGraphicsPipelines { get; }

    internal uint QueueFamily { get; }

    // vkQueueSubmit, vkQueuePresentKHR and vkDeviceWaitIdle require external
    // synchronization on the same queue, including submissions from tile workers.
    internal object QueueGate { get; } = new();

    internal VulkanCompletionDispatcher Completions { get; } = new();

    internal Queue NativeQueue => _nativeQueue;

    internal bool SupportsCubeArrays { get; }

    internal ExtMeshShader? MeshApi { get; private set; }

    internal PhysicalDeviceMeshShaderPropertiesEXT MeshProperties { get; private set; }

    internal Vk Api => _api;

    internal Device NativeDevice => _device;

    internal Instance NativeInstance => _instance;

    internal VulkanPresentation Presentation => _presentation ?? throw new NotSupportedException("Enable presentation support in VulkanDeviceDesc when creating the device.");

    internal PhysicalDevice PhysicalDevice => _physicalDevice;

    /// <summary>Creates a Vulkan 1.3 device with a general queue, maintenance4, dynamic rendering and synchronization2.</summary>
    /// <param name="physicalDeviceIndex">The zero-based device index in the Vulkan enumeration.</param>
    /// <param name="cacheGraphicsPipelines">Whether to reuse native graphics pipelines for equivalent draw state.</param>
    /// <returns>The owned instance and logical device.</returns>
    public static VulkanDevice Create(uint physicalDeviceIndex = 0, bool cacheGraphicsPipelines = true)
        => Create(new VulkanDeviceDesc { PhysicalDeviceIndex = physicalDeviceIndex, CacheGraphicsPipelines = cacheGraphicsPipelines });

    /// <summary>Creates an instance and device without creating or inspecting any presentation target.</summary>
    /// <param name="desc">Device selection, platform instance extensions and optional presentation support.</param>
    /// <returns>The owned device; surfaces are created separately.</returns>
    public static VulkanDevice Create(VulkanDeviceDesc desc)
    {
        ArgumentNullException.ThrowIfNull(desc);
        ArgumentNullException.ThrowIfNull(desc.InstanceExtensions);
        string[] extensions = desc.InstanceExtensions.ToArray();
        if (extensions.Any(string.IsNullOrWhiteSpace))
        {
            throw new ArgumentException("Supply valid Vulkan instance extension names.", nameof(desc));
        }

        return CreateCore(desc with { InstanceExtensions = Array.AsReadOnly(extensions) });
    }

    /// <summary>Creates independent surfaces on this existing instance and queue.</summary>
    /// <param name="factories">Nonempty callbacks returning newly owned surfaces in result order.</param>
    /// <returns>The owned surfaces; failure releases only surfaces created by this call.</returns>
    public IReadOnlyList<IGraphicsSurface> CreateSurfaces(IReadOnlyList<Func<Instance, SurfaceKHR>> factories)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(factories);
        Func<Instance, SurfaceKHR>[] snapshot = factories.ToArray();
        if (snapshot.Length == 0)
        {
            throw new ArgumentException("Supply at least one surface factory.", nameof(factories));
        }

        foreach (Func<Instance, SurfaceKHR> factory in snapshot)
        {
            ArgumentNullException.ThrowIfNull(factory);
        }

        _ = Presentation;
        var created = new List<IGraphicsSurface>();
        var handles = new HashSet<ulong>();
        try
        {
            foreach (Func<Instance, SurfaceKHR> factory in snapshot)
            {
                created.Add(CreateSurface(instance =>
                {
                    SurfaceKHR native = factory(instance);
                    if (!handles.Add(native.Handle))
                    {
                        throw new ArgumentException("Each factory must return a new, distinct native surface.", nameof(factories));
                    }

                    return native;
                }));
            }

            return created.AsReadOnly();
        }
        catch
        {
            foreach (IGraphicsSurface surface in created)
            {
                surface.Dispose();
            }

            throw;
        }
    }

    /// <summary>Creates another graphics surface for this presentation-enabled instance and queue.</summary>
    /// <param name="createSurface">Creates a new surface with this instance; ownership transfers to the device.</param>
    /// <returns>The owned surface if the device's general queue supports it.</returns>
    public IGraphicsSurface CreateSurface(Func<Instance, SurfaceKHR> createSurface)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(createSurface);
        _ = Presentation;
        SurfaceKHR native = createSurface(_instance);
        if (native.Handle == 0)
        {
            throw new ArgumentException("The surface factory returned a null native surface.", nameof(createSurface));
        }

        try
        {
            var surface = new VulkanSurface(this, native);
            return surface;
        }
        catch
        {
            Presentation.Surface.DestroySurface(_instance, native, null);
            throw;
        }
    }

    /// <inheritdoc />
    public IGraphicsPipeline CreateGraphicsPipeline(GraphicsPipelineDesc desc)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(desc);
        var program = new VulkanGraphicsPipeline(this, desc);
        return program;
    }

    /// <inheritdoc />
    public IMeshPipeline CreateMeshPipeline(MeshPipelineDesc desc)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(desc);
        return new VulkanMeshPipeline(this, desc);
    }

    /// <inheritdoc />
    public IGraphicsComputePipeline CreateComputePipeline(ComputePipelineDesc desc)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(desc);
        var program = new VulkanComputePipeline(this, desc);
        return program;
    }

    /// <inheritdoc />
    public IGraphicsSemaphore CreateSemaphore()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var semaphore = new VulkanSemaphore(this);
        return semaphore;
    }

    /// <inheritdoc />
    public IGraphicsCommandBuffer CreateCommandBuffer(CommandBufferDesc desc)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(desc);
        var commands = new VulkanCommandBuffer(this);
        return commands;
    }

    /// <inheritdoc />
    public TextureCopyLayout GetTextureCopyLayout(TextureFormat format)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!Enum.IsDefined(format) || format is TextureFormat.Depth32Float or TextureFormat.Depth24Stencil8)
        {
            throw new NotSupportedException("Unknown color texture format.");
        }

        uint bytesPerTexel = format switch
        {
            TextureFormat.R8Unorm => 1,
            TextureFormat.Rg8Unorm => 2,
            TextureFormat.R16Float => 2,
            TextureFormat.Rg16Float => 4,
            TextureFormat.Rgba16Float => 8,
            TextureFormat.Rgb10A2Unorm => 4,
            _ => 4,
        };
        return new() { BytesPerTexel = bytesPerTexel, BufferOffsetAlignmentInBytes = Math.Max(4U, bytesPerTexel), BytesPerRowAlignment = Math.Max(4U, bytesPerTexel) };
    }

    /// <inheritdoc />
    public BufferLayout<T> GetBufferLayout<T>()
        where T : unmanaged
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ulong size = (ulong)System.Runtime.CompilerServices.Unsafe.SizeOf<T>();
        return new(size, size, Caps.CopyBufferOffsetAlignment, Caps.CopyBufferSizeAlignment);
    }

    /// <inheritdoc />
    public IGraphicsBuffer<T> CreateBuffer<T>(BufferDesc<T> desc)
        where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(desc);
        ObjectDisposedException.ThrowIf(_disposed, this);
        BufferLayout<T> layout = GetBufferLayout<T>();
        ulong size = layout.GetSizeInBytes(desc.Count);
        const BufferUsage KnownUsage = BufferUsage.CopySource | BufferUsage.CopyDestination | BufferUsage.ShaderRead | BufferUsage.ShaderWrite | BufferUsage.Index | BufferUsage.Indirect;
        if (desc.Count == 0 || size > Caps.MaxBufferSize || desc.Usage == 0 || (desc.Usage & ~KnownUsage) != 0 || !Enum.IsDefined(desc.Memory))
        {
            throw new ArgumentException("Invalid buffer count, usage, memory preference or device limit.", nameof(desc));
        }

        if (desc.Memory != MemoryPreference.Automatic && size > int.MaxValue)
        {
            throw new NotSupportedException("CPU-mapped buffers must fit a managed byte span.");
        }

        var buffer = new VulkanBuffer<T>(this, desc, layout, size);
        return buffer;
    }

    /// <summary>Creates raw unmanaged shader storage.</summary>
    /// <typeparam name="T">The unmanaged element type.</typeparam>
    /// <param name="artifact">The compiled shader artifact.</param>
    /// <param name="count">The element count.</param>
    /// <param name="memory">The memory preference.</param>
    /// <param name="usage">The GPU usages; upload staging uses CopySource.</param>
    /// <returns>The typed raw buffer, without conversion or dependency metadata.</returns>
    public IGraphicsBuffer<T> CreateShaderDataBuffer<T>(ShaderArtifact artifact, ulong count, MemoryPreference memory = MemoryPreference.Automatic, BufferUsage usage = BufferUsage.ShaderRead | BufferUsage.CopyDestination)
        where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(artifact);

        return CreateBuffer<T>(new() { Count = count, Memory = memory, Usage = memory == MemoryPreference.Upload ? BufferUsage.CopySource : usage });
    }

    /// <inheritdoc />
    public IGraphicsShaderDataBuffer<T> CreateShaderDataBuffer<T>(ShaderArtifact artifact, ulong count, MemoryPreference memory = MemoryPreference.Automatic)
        where T : struct, IShaderArguments
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        ArgumentNullException.ThrowIfNull(artifact);
        var buffer = new VulkanShaderDataBuffer<T>(this, artifact, count, memory);
        return buffer;
    }

    /// <inheritdoc />
    public IGraphicsTexture CreateTexture(TextureDesc desc)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        TextureValidation.Validate(desc, Caps);
        var texture = new VulkanTexture(this, desc);
        return texture;
    }

    /// <inheritdoc />
    public IGraphicsSampler CreateSampler(SamplerDesc desc)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        SamplerValidation.Validate(desc, Caps);
        var sampler = new VulkanSampler(this, desc);
        return sampler;
    }

    /// <inheritdoc />
    public IArgumentTable CreateArgumentTable(ArgumentTableDesc desc)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(desc);
        if ((ulong)desc.TextureCapacity + desc.SamplerCapacity + desc.BufferCapacity == 0)
        {
            throw new ArgumentException("An argument table must have at least one logical slot.", nameof(desc));
        }

        var table = new VulkanArgumentTable(this, desc);
        return table;
    }

    /// <inheritdoc />
    public IGraphicsShader CreateShader(ShaderArtifact artifact)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(artifact);
        var shader = new VulkanShader(this, artifact);
        return shader;
    }

    /// <summary>Destroys the logical device and instance; subsequent calls do nothing.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        Completions.Dispose();
        _presentation?.Dispose();
        Descriptors.Dispose();
        MeshApi?.Dispose();
        _api.DestroyDevice(_device, null);
        _api.DestroyInstance(_instance, null);
        _api.Dispose();
        _disposed = true;
        _lifetime.Dispose();
    }

    /// <inheritdoc />
    public ValueTask WaitForRetirementAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Result result;
        lock (QueueGate)
        {
            result = _api.DeviceWaitIdle(_device);
        }

        // Vulkan permits child destruction after device loss; an explicit idle call
        // completes host synchronization and may itself report ERROR_DEVICE_LOST.
        if (result != Result.Success && result != Result.ErrorDeviceLost)
        {
            throw new InvalidOperationException($"Vulkan retirement confirmation failed: {result}.");
        }

        return ValueTask.CompletedTask;
    }

    internal void ReportCompletionLoss(string message) => _lifetime.ReportLossDeferred("VK_ERROR_DEVICE_LOST", message);

    internal void ReportLoss(string message) => _lifetime.ReportLoss("VK_ERROR_DEVICE_LOST", message);

    internal SurfaceStatus PresentationStatus(Result result)
    {
        if (result == Result.ErrorDeviceLost)
        {
            ReportLoss("Vulkan presentation failed: device lost.");
        }

        return VulkanPresentation.Status(result);
    }

    internal void CheckResult(Result result, string operation)
    {
        if (result == Result.ErrorDeviceLost)
        {
            ReportLoss($"Vulkan {operation} failed: device lost.");
            throw new GraphicsDeviceLostException(Loss!);
        }

        VulkanPresentation.Check(result, operation);
    }

    private static VulkanDevice CreateCore(VulkanDeviceDesc desc)
    {
        var api = Vk.GetApi();
        Instance instance = default;
        Device device = default;
        bool presenting = desc.EnablePresentation;
        KhrSurface? surfaceApi = null;
        KhrSwapchain? swapchainApi = null;
        ExtSwapchainMaintenance1? maintenanceApi = null;
        nint instanceNames = 0;
        nint deviceNames = 0;
        try
        {
            var application = new ApplicationInfo { SType = StructureType.ApplicationInfo, ApiVersion = Vk.Version13 };
            string[] instanceExtensions = desc.InstanceExtensions.Concat(presenting ? new[] { "VK_KHR_surface", "VK_KHR_get_surface_capabilities2", "VK_EXT_surface_maintenance1" } : Array.Empty<string>()).Distinct().ToArray();
            instanceNames = instanceExtensions.Length == 0 ? 0 : SilkMarshal.StringArrayToPtr(instanceExtensions);
            var instanceInfo = new InstanceCreateInfo { SType = StructureType.InstanceCreateInfo, PApplicationInfo = &application, EnabledExtensionCount = (uint)instanceExtensions.Length, PpEnabledExtensionNames = (byte**)instanceNames };
            Check(api.CreateInstance(&instanceInfo, null, &instance), "CreateInstance");
            if (presenting)
            {
                if (!api.TryGetInstanceExtension(instance, out surfaceApi))
                {
                    throw new NotSupportedException("Vulkan surface operations are unavailable.");
                }
            }

            PhysicalDevice physical = SelectPhysicalDevice(api, instance, desc.PhysicalDeviceIndex);
            uint extensionCount = 0;
            Check(api.EnumerateDeviceExtensionProperties(physical, (byte*)null, &extensionCount, null), "EnumerateDeviceExtensionProperties");
            var availableExtensions = new ExtensionProperties[extensionCount];
            fixed (ExtensionProperties* available = availableExtensions)
            {
                Check(api.EnumerateDeviceExtensionProperties(physical, (byte*)null, &extensionCount, available), "EnumerateDeviceExtensionProperties");
            }

            bool meshExtension = false;
            for (int i = 0; i < availableExtensions.Length; i++)
            {
                fixed (byte* name = availableExtensions[i].ExtensionName)
                {
                    meshExtension |= SilkMarshal.PtrToString((nint)name) == "VK_EXT_mesh_shader";
                }
            }

            var meshProperties = new PhysicalDeviceMeshShaderPropertiesEXT { SType = StructureType.PhysicalDeviceMeshShaderPropertiesExt };
            var properties13 = new PhysicalDeviceVulkan13Properties { SType = StructureType.PhysicalDeviceVulkan13Properties, PNext = meshExtension ? &meshProperties : null };
            var properties = new PhysicalDeviceProperties2 { SType = StructureType.PhysicalDeviceProperties2, PNext = &properties13 };
            api.GetPhysicalDeviceProperties2(physical, &properties);
            if (properties.Properties.ApiVersion < Vk.Version13)
            {
                throw new NotSupportedException("The selected adapter must support Vulkan 1.3.");
            }

            var supportedMesh = new PhysicalDeviceMeshShaderFeaturesEXT { SType = StructureType.PhysicalDeviceMeshShaderFeaturesExt };
            var supportedMaintenance = new PhysicalDeviceSwapchainMaintenance1FeaturesEXT { SType = StructureType.PhysicalDeviceSwapchainMaintenance1FeaturesExt, PNext = meshExtension ? &supportedMesh : null };
            var supported11 = new PhysicalDeviceVulkan11Features { SType = StructureType.PhysicalDeviceVulkan11Features, PNext = presenting ? &supportedMaintenance : meshExtension ? &supportedMesh : null };
            var supported13 = new PhysicalDeviceVulkan13Features { SType = StructureType.PhysicalDeviceVulkan13Features, PNext = &supported11 };
            var supported = new PhysicalDeviceFeatures2 { SType = StructureType.PhysicalDeviceFeatures2, PNext = &supported13 };
            api.GetPhysicalDeviceFeatures2(physical, &supported);
            if (!supported11.ShaderDrawParameters || !supported13.Maintenance4 || !supported13.DynamicRendering || !supported13.Synchronization2 || !supported.Features.IndependentBlend)
            {
                throw new NotSupportedException("Vulkan shader draw parameters, maintenance4, dynamic rendering, synchronization2 and independent blending are required.");
            }

            if (presenting && !supportedMaintenance.SwapchainMaintenance1)
            {
                throw new NotSupportedException("Vulkan swapchain maintenance1 is required for explicit image release and presentation fences.");
            }

            uint queueFamily = SelectQueueFamily(api, physical);
            float priority = 1;
            var queueInfo = new DeviceQueueCreateInfo { SType = StructureType.DeviceQueueCreateInfo, QueueFamilyIndex = queueFamily, QueueCount = 1, PQueuePriorities = &priority };
            var enabled = new PhysicalDeviceFeatures { SamplerAnisotropy = supported.Features.SamplerAnisotropy, DepthBiasClamp = supported.Features.DepthBiasClamp, ImageCubeArray = supported.Features.ImageCubeArray, IndependentBlend = true, ShaderInt64 = true };
            bool meshEnabled = meshExtension && supportedMesh.MeshShader;
            bool taskEnabled = meshEnabled && supportedMesh.TaskShader;
            var enabledMesh = new PhysicalDeviceMeshShaderFeaturesEXT { SType = StructureType.PhysicalDeviceMeshShaderFeaturesExt, MeshShader = meshEnabled, TaskShader = taskEnabled };
            var enabledMaintenance = new PhysicalDeviceSwapchainMaintenance1FeaturesEXT { SType = StructureType.PhysicalDeviceSwapchainMaintenance1FeaturesExt, SwapchainMaintenance1 = true, PNext = meshEnabled ? &enabledMesh : null };
            var enabled11 = new PhysicalDeviceVulkan11Features { SType = StructureType.PhysicalDeviceVulkan11Features, ShaderDrawParameters = true, PNext = presenting ? &enabledMaintenance : meshEnabled ? &enabledMesh : null };
            var enabled12 = new PhysicalDeviceVulkan12Features { SType = StructureType.PhysicalDeviceVulkan12Features, PNext = &enabled11, BufferDeviceAddress = true, RuntimeDescriptorArray = true, DescriptorBindingPartiallyBound = true, ShaderSampledImageArrayNonUniformIndexing = true };
            var enabled13 = new PhysicalDeviceVulkan13Features { SType = StructureType.PhysicalDeviceVulkan13Features, PNext = &enabled12, Maintenance4 = true, DynamicRendering = true, Synchronization2 = true };
            string[] deviceExtensions = (presenting ? new[] { "VK_KHR_swapchain", "VK_EXT_swapchain_maintenance1" } : Array.Empty<string>()).Concat(meshEnabled ? new[] { "VK_EXT_mesh_shader" } : Array.Empty<string>()).ToArray();
            deviceNames = deviceExtensions.Length == 0 ? 0 : SilkMarshal.StringArrayToPtr(deviceExtensions);
            var deviceInfo = new DeviceCreateInfo { EnabledExtensionCount = (uint)deviceExtensions.Length, PpEnabledExtensionNames = (byte**)deviceNames, SType = StructureType.DeviceCreateInfo, PNext = &enabled13, QueueCreateInfoCount = 1, PQueueCreateInfos = &queueInfo, PEnabledFeatures = &enabled };
            Check(api.CreateDevice(physical, &deviceInfo, null, &device), "CreateDevice");
            DeviceCaps caps = ReadCaps(properties.Properties.Limits, properties13.MaxBufferSize, enabled);
            caps = WithMeshCaps(caps, meshProperties, meshEnabled, taskEnabled);
            VulkanPresentation? presentation = null;
            if (presenting)
            {
                if (!api.TryGetDeviceExtension(instance, device, out swapchainApi) || !api.TryGetDeviceExtension(instance, device, out maintenanceApi))
                {
                    throw new NotSupportedException("Vulkan swapchain operations are unavailable.");
                }

                presentation = new(surfaceApi!, swapchainApi!, maintenanceApi!);

                // Presentation-enabled devices use one graphics queue and an
                // explicit swapchain-maintenance fence for each presented image.
                caps = caps with { SupportsFrameOverlap = true, SupportsOrderedPresentation = true };
            }

            var owner = new VulkanDevice(api, instance, device, physical, caps, properties.Properties.Limits.MaxPushConstantsSize, enabled.ImageCubeArray, queueFamily, desc.CacheGraphicsPipelines, presentation);
            owner.MeshProperties = meshProperties;
            if (meshEnabled)
            {
                if (!api.TryGetDeviceExtension(instance, device, out ExtMeshShader meshApi))
                {
                    throw new NotSupportedException("Enabled VK_EXT_mesh_shader entry points are unavailable.");
                }

                owner.MeshApi = meshApi;
            }

            return owner;
        }
        catch
        {
            maintenanceApi?.Dispose();
            swapchainApi?.Dispose();
            surfaceApi?.Dispose();
            if (device.Handle != 0)
            {
                api.DestroyDevice(device, null);
            }

            if (instance.Handle != 0)
            {
                api.DestroyInstance(instance, null);
            }

            api.Dispose();
            throw;
        }
        finally
        {
            if (instanceNames != 0)
            {
                SilkMarshal.Free(instanceNames);
            }

            if (deviceNames != 0)
            {
                SilkMarshal.Free(deviceNames);
            }
        }
    }

    private static PhysicalDevice SelectPhysicalDevice(Vk api, Instance instance, uint index)
    {
        uint count = 0;
        Check(api.EnumeratePhysicalDevices(instance, &count, null), "EnumeratePhysicalDevices");
        if (count == 0)
        {
            throw new NotSupportedException("No Vulkan adapter is available.");
        }

        var devices = new PhysicalDevice[count];
        fixed (PhysicalDevice* pointer = devices)
        {
            Check(api.EnumeratePhysicalDevices(instance, &count, pointer), "EnumeratePhysicalDevices");
        }

        if (index >= count)
        {
            throw new ArgumentOutOfRangeException(nameof(index));
        }

        return devices[index];
    }

    private static uint SelectQueueFamily(Vk api, PhysicalDevice physical)
    {
        uint count = 0;
        api.GetPhysicalDeviceQueueFamilyProperties(physical, &count, null);
        var families = new QueueFamilyProperties[count];
        fixed (QueueFamilyProperties* pointer = families)
        {
            api.GetPhysicalDeviceQueueFamilyProperties(physical, &count, pointer);
        }

        for (uint i = 0; i < count; i++)
        {
            if (families[i].QueueCount != 0 && (families[i].QueueFlags & (QueueFlags.GraphicsBit | QueueFlags.ComputeBit)) == (QueueFlags.GraphicsBit | QueueFlags.ComputeBit))
            {
                return i;
            }
        }

        throw new NotSupportedException("A Vulkan graphics/compute queue is required.");
    }

    private static DeviceCaps ReadCaps(PhysicalDeviceLimits limits, ulong maxBufferSize, PhysicalDeviceFeatures enabled)
    {
        GraphicsFeatures features = GraphicsFeatures.IndirectDraw;
        if (enabled.SamplerAnisotropy)
        {
            features |= GraphicsFeatures.AnisotropicFiltering;
        }

        if (enabled.DepthBiasClamp)
        {
            features |= GraphicsFeatures.DepthBiasClamp;
        }

        return new()
        {
            ShaderTarget = ShaderTarget.SpirV,
            SupportsOrderedInstanceBlending = true,
            SupportsNonUniformTextureIndexing = true,
            ArgumentTableBindingLimits = new()
            {
                TextureSlots = Math.Min(limits.MaxPerStageDescriptorSampledImages, limits.MaxDescriptorSetSampledImages),
                SamplerSlots = Math.Min(limits.MaxPerStageDescriptorSamplers, limits.MaxDescriptorSetSamplers),
                DirectSlotBindings = true,
                MinimumTextureBindings = 1,
                MinimumSamplerBindings = 1,
                TexturesPerDraw = Math.Min(limits.MaxPerStageDescriptorSampledImages, limits.MaxDescriptorSetSampledImages),
                SamplersPerDraw = Math.Min(limits.MaxPerStageDescriptorSamplers, limits.MaxDescriptorSetSamplers),
                CombinedBindings = limits.MaxPerStageResources,
                ReservedBindings = 0,
                SamplerBindingWeight = 0,
                UsesBufferDeviceAddresses = true,
                BufferBindingWeight = 0,
                ColorAttachmentBindingWeight = 1,
            },
            Features = features,
            MaxBufferSize = maxBufferSize,
            MaxStorageBufferBindingSize = Math.Min(limits.MaxStorageBufferRange, maxBufferSize),
            MaxTextureDimension2D = limits.MaxImageDimension2D,
            MaxTextureArrayLayers = limits.MaxImageArrayLayers,
            MaxColorAttachments = Math.Min(limits.MaxColorAttachments, RenderStateKey.MaxColorTargets),
            MaxSampledTexturesPerStage = limits.MaxPerStageDescriptorSampledImages,
            MaxSamplersPerStage = limits.MaxPerStageDescriptorSamplers,
            MaxSamplerAnisotropy = enabled.SamplerAnisotropy ? checked((ushort)Math.Min(16, Math.Floor(limits.MaxSamplerAnisotropy))) : (ushort)1,
            MaxUniformBuffersPerStage = limits.MaxPerStageDescriptorUniformBuffers,
            MaxStorageBuffersPerStage = limits.MaxPerStageDescriptorStorageBuffers,
            MaxComputeWorkgroupsPerDimension = Math.Min(limits.MaxComputeWorkGroupCount[0], Math.Min(limits.MaxComputeWorkGroupCount[1], limits.MaxComputeWorkGroupCount[2])),
            MaxComputeWorkgroupSizeX = limits.MaxComputeWorkGroupSize[0],
            MaxComputeWorkgroupSizeY = limits.MaxComputeWorkGroupSize[1],
            MaxComputeWorkgroupSizeZ = limits.MaxComputeWorkGroupSize[2],
            MaxComputeInvocationsPerWorkgroup = limits.MaxComputeWorkGroupInvocations,
            MaxComputeSharedMemoryBytes = limits.MaxComputeSharedMemorySize,
            CopyBufferOffsetAlignment = 1,
            CopyBufferSizeAlignment = 1,
            CopyBytesPerRowAlignment = 1,
            StorageBufferOffsetAlignment = checked((uint)limits.MinStorageBufferOffsetAlignment),
        };
    }

    private static void Check(Result result, string operation)
    {
        if (result != Result.Success)
        {
            throw new InvalidOperationException($"Vulkan {operation} failed: {result}.");
        }
    }
}
