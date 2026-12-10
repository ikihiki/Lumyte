using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Pipelines;

// Engine-only linkage for a resource already declared in the receiving compiled plan.
// It carries explicit GPU provenance and is never hidden in an ordinary CPU input field.
internal sealed class GraphicsLinkedTextureField<TFrame> : GraphicsResourceField
{
    private readonly Func<TFrame, GraphicsPipelineTexture> _read;

    internal GraphicsLinkedTextureField(string name, GraphicsResourceDescriptor<IGraphicsTexture> descriptor, Func<TFrame, GraphicsPipelineTexture> read)
        : base(name, descriptor)
    {
        ArgumentNullException.ThrowIfNull(read);
        _read = read;
    }

    internal override Type PayloadType => typeof(TFrame);

    internal override bool IsNative => true;

    internal static GraphicsNativeInput Acquire(GraphicsPipelineTexture resource, GraphicsResourceDescriptor descriptor)
    {
        if (!descriptor.Compatible(GraphicsResourceDescriptor.Texture(resource.Description)))
        {
            throw new ArgumentException("Linked resource descriptor differs from its stage contract.");
        }

        return new GraphicsNativeInput(resource, new(resource.InitialState, resource.InitialScope));
    }

    internal override object Read(object? frame)
    {
        GraphicsPipelineTexture resource = _read((TFrame)frame!) ?? throw new ArgumentException("Linked image is null.");
        return Acquire(resource, Descriptor);
    }
}
