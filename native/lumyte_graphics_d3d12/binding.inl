// Tables directly update stable descriptor blocks. Pages recycle a block only
// after the table and every recorded command lease have released it.
struct DescriptorPage
{
    ComPtr<ID3D12DescriptorHeap> resources, samplers;
    UINT slots[128]{};
    UINT available = 128;
};
struct DescriptorArena
{
    ComPtr<ID3D12Device> device;
    std::mutex gate;
    std::vector<std::shared_ptr<DescriptorPage>> pages;
    UINT64 live = 0;

    HRESULT allocate(std::shared_ptr<DescriptorPage>& page, UINT& slot)
    {
        std::lock_guard<std::mutex> lock(gate);
        for (auto& candidate : pages)
        {
            if (candidate->available)
            {
                page = candidate;
                break;
            }
        }
        if (!page)
        {
            page = std::make_shared<DescriptorPage>();
            D3D12_DESCRIPTOR_HEAP_DESC heap{D3D12_DESCRIPTOR_HEAP_TYPE_CBV_SRV_UAV, 256 * 128,
                                            D3D12_DESCRIPTOR_HEAP_FLAG_SHADER_VISIBLE, 0};
            CHECK(device->CreateDescriptorHeap(&heap, IID_PPV_ARGS(&page->resources)));
            heap.Type = D3D12_DESCRIPTOR_HEAP_TYPE_SAMPLER;
            heap.NumDescriptors = 16 * 128;
            CHECK(device->CreateDescriptorHeap(&heap, IID_PPV_ARGS(&page->samplers)));
            for (UINT index = 0; index < 128; index++)
            {
                page->slots[index] = 127 - index;
            }
            pages.push_back(page);
        }
        slot = page->slots[--page->available];
        live++;
        return S_OK;
    }
    void release(const std::shared_ptr<DescriptorPage>& page, UINT slot) noexcept
    {
        std::lock_guard<std::mutex> lock(gate);
        page->slots[page->available++] = slot;
        live--;
    }
};
struct Binding
{
    std::shared_ptr<DescriptorArena> arena;
    std::shared_ptr<DescriptorPage> page;
    ComPtr<ID3D12DescriptorHeap> resources, samplers;
    UINT block = 0;
    UINT resource_stride = 0, sampler_stride = 0;
    UINT resource_base = 0, sampler_base = 0;
    ~Binding()
    {
        if (page)
        {
            arena->release(page, block);
        }
    }
};
API void device_argument_stats(Device* device, UINT64* pages, UINT64* live) noexcept
{
    std::shared_ptr<DescriptorArena> arena;
    {
        std::lock_guard<std::mutex> lock(device->descriptor_mutex);
        arena = device->descriptors;
    }
    *pages = *live = 0;
    if (arena)
    {
        std::lock_guard<std::mutex> lock(arena->gate);
        *pages = arena->pages.size();
        *live = arena->live;
    }
}
// Descriptor contents are caller synchronized; writes never allocate another block.
static void binding_clear_resource(Device* device, Binding* binding, UINT index) noexcept
{
    auto handle = binding->resources->GetCPUDescriptorHandleForHeapStart();
    handle.ptr += (binding->resource_base + index) * binding->resource_stride;
    if (index < 192)
    {
        D3D12_SHADER_RESOURCE_VIEW_DESC view{};
        view.Shader4ComponentMapping = D3D12_DEFAULT_SHADER_4_COMPONENT_MAPPING;
        if (index < 128)
        {
            view.Format = DXGI_FORMAT_R8G8B8A8_UNORM;
            view.ViewDimension = D3D12_SRV_DIMENSION_TEXTURE2D;
            view.Texture2D.MipLevels = 1;
        }
        else
        {
            view.Format = DXGI_FORMAT_R32_TYPELESS;
            view.ViewDimension = D3D12_SRV_DIMENSION_BUFFER;
            view.Buffer.NumElements = 1;
            view.Buffer.Flags = D3D12_BUFFER_SRV_FLAG_RAW;
        }
        device->device->CreateShaderResourceView(nullptr, &view, handle);
    }
    else
    {
        D3D12_UNORDERED_ACCESS_VIEW_DESC view{};
        view.Format = DXGI_FORMAT_R32_TYPELESS;
        view.ViewDimension = D3D12_UAV_DIMENSION_BUFFER;
        view.Buffer.NumElements = 1;
        view.Buffer.Flags = D3D12_BUFFER_UAV_FLAG_RAW;
        device->device->CreateUnorderedAccessView(nullptr, nullptr, &view, handle);
    }
}
static void binding_clear_sampler(Device* device, Binding* binding, UINT slot) noexcept
{
    auto handle = binding->samplers->GetCPUDescriptorHandleForHeapStart();
    handle.ptr += (binding->sampler_base + slot) * binding->sampler_stride;
    D3D12_SAMPLER_DESC sampler{};
    sampler.Filter = D3D12_FILTER_MIN_MAG_MIP_POINT;
    sampler.AddressU = sampler.AddressV = sampler.AddressW = D3D12_TEXTURE_ADDRESS_MODE_CLAMP;
    sampler.MaxAnisotropy = 1;
    sampler.ComparisonFunc = D3D12_COMPARISON_FUNC_ALWAYS;
    device->device->CreateSampler(&sampler, handle);
}
API void binding_clear(Device* device, Binding* binding, UINT kind, UINT slot) noexcept
{
    if (kind == 0)
    {
        binding_clear_resource(device, binding, slot);
    }
    else if (kind == 1)
    {
        binding_clear_sampler(device, binding, slot);
    }
    else
    {
        binding_clear_resource(device, binding, 128 + slot);
        binding_clear_resource(device, binding, 192 + slot);
    }
}
API HRESULT binding_create(Device* device, Binding** output) noexcept
{
    if (!output)
    {
        return E_INVALIDARG;
    }
    *output = nullptr;
    if (!device)
    {
        return E_INVALIDARG;
    }
    auto binding = std::unique_ptr<Binding>(new (std::nothrow) Binding());
    if (!binding)
    {
        return E_OUTOFMEMORY;
    }
    try
    {
        {
            std::lock_guard<std::mutex> lock(device->descriptor_mutex);
            if (!device->descriptors)
            {
                device->descriptors = std::make_shared<DescriptorArena>();
                device->descriptors->device = device->device;
            }
            binding->arena = device->descriptors;
        }
        std::shared_ptr<DescriptorPage> page;
        UINT block = 0;
        CHECK(binding->arena->allocate(page, block));
        binding->page = page;
        binding->block = block;
        binding->resources = page->resources;
        binding->samplers = page->samplers;
        binding->resource_base = block * 256;
        binding->sampler_base = block * 16;
    }
    catch (const std::bad_alloc&)
    {
        return E_OUTOFMEMORY;
    }
    binding->resource_stride = device->device->GetDescriptorHandleIncrementSize(D3D12_DESCRIPTOR_HEAP_TYPE_CBV_SRV_UAV);
    binding->sampler_stride = device->device->GetDescriptorHandleIncrementSize(D3D12_DESCRIPTOR_HEAP_TYPE_SAMPLER);
    for (UINT i = 0; i < 256; i++)
    {
        binding_clear_resource(device, binding.get(), i);
    }
    for (UINT i = 0; i < 16; i++)
    {
        binding_clear_sampler(device, binding.get(), i);
    }
    *output = binding.release();
    return S_OK;
}
API void binding_destroy(Binding* binding) noexcept
{
    delete binding;
}
API void binding_buffer(Device* device, Binding* binding, UINT slot, ID3D12Resource* buffer, UINT64 size,
                        int writable) noexcept
{
    auto handle = binding->resources->GetCPUDescriptorHandleForHeapStart();
    handle.ptr += (binding->resource_base + slot + (writable ? 192 : 128)) * binding->resource_stride;
    if (writable)
    {
        D3D12_UNORDERED_ACCESS_VIEW_DESC view{};
        view.Format = DXGI_FORMAT_R32_TYPELESS;
        view.ViewDimension = D3D12_UAV_DIMENSION_BUFFER;
        view.Buffer.NumElements = static_cast<UINT>(size / 4);
        view.Buffer.Flags = D3D12_BUFFER_UAV_FLAG_RAW;
        device->device->CreateUnorderedAccessView(buffer, nullptr, &view, handle);
    }
    else
    {
        D3D12_SHADER_RESOURCE_VIEW_DESC view{};
        view.Format = DXGI_FORMAT_R32_TYPELESS;
        view.ViewDimension = D3D12_SRV_DIMENSION_BUFFER;
        view.Shader4ComponentMapping = D3D12_DEFAULT_SHADER_4_COMPONENT_MAPPING;
        view.Buffer.NumElements = static_cast<UINT>(size / 4);
        view.Buffer.Flags = D3D12_BUFFER_SRV_FLAG_RAW;
        device->device->CreateShaderResourceView(buffer, &view, handle);
    }
}
API void binding_texture(Device* device, Binding* binding, UINT slot, ID3D12Resource* texture, UINT format,
                         UINT dimension, UINT mip, UINT mips, UINT layer, UINT layers) noexcept
{
    auto handle = binding->resources->GetCPUDescriptorHandleForHeapStart();
    handle.ptr += (binding->resource_base + slot) * binding->resource_stride;
    D3D12_SHADER_RESOURCE_VIEW_DESC view{};
    view.Format = static_cast<DXGI_FORMAT>(format);
    view.Shader4ComponentMapping = D3D12_DEFAULT_SHADER_4_COMPONENT_MAPPING;
    // The portable helper ABI samples Texture2D. Other view dimensions may be created but cannot bind to this helper.
    (void)dimension;
    (void)layers;
    view.ViewDimension = D3D12_SRV_DIMENSION_TEXTURE2D;
    view.Texture2D = {mip, mips, 0, 0};
    (void)layer;
    device->device->CreateShaderResourceView(texture, &view, handle);
}
API void binding_sampler(Device* device, Binding* binding, UINT slot, UINT filter, UINT u, UINT v, UINT w, FLOAT min,
                         FLOAT max, UINT anisotropy, UINT compare) noexcept
{
    auto handle = binding->samplers->GetCPUDescriptorHandleForHeapStart();
    handle.ptr += (binding->sampler_base + slot) * binding->sampler_stride;
    D3D12_SAMPLER_DESC desc{};
    desc.Filter = static_cast<D3D12_FILTER>(filter);
    desc.AddressU = static_cast<D3D12_TEXTURE_ADDRESS_MODE>(u);
    desc.AddressV = static_cast<D3D12_TEXTURE_ADDRESS_MODE>(v);
    desc.AddressW = static_cast<D3D12_TEXTURE_ADDRESS_MODE>(w);
    desc.MinLOD = min;
    desc.MaxLOD = max;
    desc.MaxAnisotropy = anisotropy;
    desc.ComparisonFunc = static_cast<D3D12_COMPARISON_FUNC>(compare);
    device->device->CreateSampler(&desc, handle);
}
API void commands_binding(Commands* commands, Binding* binding, int compute) noexcept
{
    if (commands->bound_resources != binding->resources.Get() || commands->bound_samplers != binding->samplers.Get())
    {
        ID3D12DescriptorHeap* heaps[]{binding->resources.Get(), binding->samplers.Get()};
        commands->list->SetDescriptorHeaps(2, heaps);
        commands->bound_resources = binding->resources.Get();
        commands->bound_samplers = binding->samplers.Get();
    }
    auto resources = binding->resources->GetGPUDescriptorHandleForHeapStart();
    auto samplers = binding->samplers->GetGPUDescriptorHandleForHeapStart();
    resources.ptr += static_cast<UINT64>(binding->resource_base) * binding->resource_stride;
    samplers.ptr += static_cast<UINT64>(binding->sampler_base) * binding->sampler_stride;
    if (compute)
    {
        commands->list->SetComputeRootDescriptorTable(1, resources);
        commands->list->SetComputeRootDescriptorTable(2, samplers);
    }
    else
    {
        commands->list->SetGraphicsRootDescriptorTable(1, resources);
        commands->list->SetGraphicsRootDescriptorTable(2, samplers);
    }
}
