using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Pipelines;

/// <summary>Identifies an imported shader data allocation including its transfer metadata.</summary>
/// <typeparam name="T">The application shader data structure.</typeparam>
public sealed class GraphicsPipelineShaderDataBuffer<T> : GraphicsPipelineResource
    where T : struct, IShaderArguments
{
    private readonly ShaderArtifact? _artifact;
    private readonly ulong _count;
    private readonly MemoryPreference _declaredMemory;

    internal GraphicsPipelineShaderDataBuffer(GraphicsPipelineBuilder owner, IGraphicsShaderDataBuffer<T> buffer, BarrierScope scope, string name)
        : base(owner, buffer, TextureState.Undefined, scope, name)
    {
    }

    internal GraphicsPipelineShaderDataBuffer(GraphicsPipelineBuilder owner, ShaderArtifact artifact, ulong count, string name, MemoryPreference memory = MemoryPreference.Automatic)
        : base(owner, null, TextureState.Undefined, default, name)
    {
        (_artifact, _count, _declaredMemory) = (artifact, count, memory);
    }

    internal ulong Count => Allocation is IGraphicsShaderDataBuffer<T> buffer ? buffer.Count : _count;

    internal MemoryPreference Memory => Allocation is IGraphicsShaderDataBuffer<T> buffer ? buffer.Memory : _declaredMemory;

    internal override string Kind => "ShaderDataBuffer";

    internal override long SessionBytes => checked((long)_count * T.TransferSize);

    internal override void AppendSessionDescriptor(SessionSignatureBuilder signature)
    {
        signature.Add("shader-data/v1");
        signature.AddReference(typeof(T));
        signature.AddReference(_artifact);
        signature.Add(_count);
        signature.Add((long)_declaredMemory);
        signature.Add((ulong)T.TransferSize);
    }

    internal override GraphicsOwnedAllocation? RequestOwnedAllocation(GraphicsRendererStorage storage) => storage.ShaderData<T>(_artifact!, _count, _declaredMemory);

    internal override IDisposable Create(IGraphicDevice device) => device.CreateShaderDataBuffer<T>(_artifact!, _count, _declaredMemory);

    internal override void Validate(TextureState state, BarrierScope scope) => GraphicsPipelineValidation.ShaderDataAccess(Memory, scope);

    internal override void Barrier(IGraphicsCommandBuffer commands, object allocation, TextureState beforeState, TextureState afterState, BarrierScope before, BarrierScope after)
    {
        var buffer = (IGraphicsShaderDataBuffer<T>)allocation;
        commands.Barrier(new ShaderDataBufferBarrierDesc<T>
        {
            Buffer = buffer.SliceElements(0, Count),
            Before = before,
            After = after,
        });
    }
}
