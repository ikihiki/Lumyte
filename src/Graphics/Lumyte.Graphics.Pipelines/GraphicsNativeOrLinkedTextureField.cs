using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Pipelines;

// Lower-engine interop retains the same explicit resource-field provenance as native input.
// A link is never an ordinary CPU service field or an invocation argument map.
internal sealed class GraphicsNativeOrLinkedTextureField<TFrame> : GraphicsResourceField
{
    private readonly GraphicsNativeResourceField<TFrame, IGraphicsTexture> _native;
    private readonly Func<TFrame, GraphicsPipelineTexture?> _readLink;

    internal GraphicsNativeOrLinkedTextureField(string name, GraphicsResourceDescriptor<IGraphicsTexture> descriptor, Func<TFrame, IGraphicsTexture> readNative, Func<TFrame, GraphicsResourceInitialState> initial, Func<TFrame, GraphicsPipelineTexture?> readLink)
        : base(name, descriptor)
    {
        _native = new(name, descriptor, readNative, initial);
        _readLink = readLink;
    }

    internal override Type PayloadType => typeof(TFrame);

    internal override bool IsNative => true;

    internal override object Read(object? frame)
    {
        GraphicsPipelineTexture? linked = _readLink((TFrame)frame!);
        return linked is null ? _native.Read(frame) : GraphicsLinkedTextureField<TFrame>.Acquire(linked, Descriptor);
    }
}
