using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Pipelines;

/// <summary>Identifies a whole imported or temporary typed buffer without owning its allocation.</summary>
/// <typeparam name="T">The unmanaged storage element type.</typeparam>
public sealed class GraphicsPipelineBuffer<T> : GraphicsPipelineResource
    where T : unmanaged
{
    private readonly BufferDesc<T>? _desc;

    internal GraphicsPipelineBuffer(GraphicsPipelineBuilder owner, IGraphicsBuffer<T> buffer, BarrierScope scope, string name)
        : base(owner, buffer, TextureState.Undefined, scope, name)
    {
    }

    internal GraphicsPipelineBuffer(GraphicsPipelineBuilder owner, BufferDesc<T> desc, string name)
        : base(owner, null, TextureState.Undefined, default, name)
    {
        _desc = desc with { };
    }

    internal BufferDesc<T> Description => _desc ?? new BufferDesc<T>
    {
        Count = ((IGraphicsBuffer<T>)Allocation!).Count,
        Usage = ((IGraphicsBuffer<T>)Allocation!).Usage,
        Memory = ((IGraphicsBuffer<T>)Allocation!).Memory,
    };

    internal ulong Count => Allocation is IGraphicsBuffer<T> buffer ? buffer.Count : _desc!.Count;

    internal override string Kind => "Buffer";

    internal override long SessionBytes => checked((long)Count * System.Runtime.CompilerServices.Unsafe.SizeOf<T>());

    private BufferUsage Usage => Allocation is IGraphicsBuffer<T> buffer ? buffer.Usage : _desc!.Usage;

    private MemoryPreference Memory => Allocation is IGraphicsBuffer<T> buffer ? buffer.Memory : _desc!.Memory;

    internal override void AppendSessionDescriptor(SessionSignatureBuilder signature) => signature.Add(Description);

    internal override GraphicsOwnedAllocation? RequestOwnedAllocation(GraphicsRendererStorage storage) => storage.Buffer(_desc!);

    internal override IDisposable Create(IGraphicDevice device) => device.CreateBuffer(_desc!);

    internal override void Validate(TextureState state, BarrierScope scope)
    {
        if (Allocation is null && _desc is not null)
        {
            GraphicsPipelineValidation.BufferAccess(_desc.Usage, _desc.Memory, scope);
            return;
        }

        // Native getters retain their original lazy evaluation and exception ordering.
        ResourceAccess access = scope.Access;
        if (Conflicts(access, ResourceAccess.CopyRead, BufferUsage.CopySource) ||
            Conflicts(access, ResourceAccess.CopyWrite, BufferUsage.CopyDestination) ||
            Conflicts(access, ResourceAccess.ShaderRead, BufferUsage.ShaderRead) ||
            Conflicts(access, ResourceAccess.ShaderWrite, BufferUsage.ShaderWrite) ||
            Conflicts(access, ResourceAccess.IndexRead, BufferUsage.Index) ||
            Conflicts(access, ResourceAccess.IndirectRead, BufferUsage.Indirect) ||
            ((access & ResourceAccess.HostWrite) != 0 && Memory != MemoryPreference.Upload) ||
            ((access & ResourceAccess.HostRead) != 0 && Memory != MemoryPreference.Readback) ||
            (access & (ResourceAccess.ColorRead | ResourceAccess.ColorWrite | ResourceAccess.DepthStencilRead | ResourceAccess.DepthStencilWrite)) != 0)
        {
            throw new ArgumentException("Buffer usage or memory conflicts with its access.");
        }
    }

    internal override void Barrier(IGraphicsCommandBuffer commands, object allocation, TextureState beforeState, TextureState afterState, BarrierScope before, BarrierScope after)
        => commands.Barrier(new BufferBarrierDesc<T>
        {
            Buffer = ((IGraphicsBuffer<T>)allocation).SliceElements(0, Count),
            Before = before,
            After = after,
        });

    private bool Conflicts(ResourceAccess access, ResourceAccess operation, BufferUsage usage)
        => (access & operation) != 0 && (Usage & usage) == 0;
}
