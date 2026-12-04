using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Pipelines;

/// <summary>Defines raw typed storage without an allocation or frame owner.</summary>
/// <typeparam name="T">The unmanaged element type.</typeparam>
public sealed class GraphicsTemplateBuffer<T> : GraphicsTemplateStorage
    where T : unmanaged
{
    internal GraphicsTemplateBuffer(GraphicsPipelineTemplateBuilder owner, int index, BufferDesc<T> description, string name, GraphicsTemplateParameter<GraphicsPipelineBuffer<T>>? binding)
        : base(owner, index, description.Count, name, binding is not null)
    {
        Description = description with { };
        Binding = binding;
    }

    /// <summary>Gets the static allocation contract.</summary>
    public BufferDesc<T> Description { get; }

    /// <summary>Gets the required typed input parameter, or null for temporary storage.</summary>
    internal GraphicsTemplateParameter<GraphicsPipelineBuffer<T>>? Binding { get; }

    internal override bool OwnsBinding(GraphicsTemplateParameter parameter) => ReferenceEquals(Binding, parameter);

    internal override GraphicsPipelineResource Instantiate(GraphicsPipelineBuilder builder, IReadOnlyDictionary<GraphicsTemplateParameter, object?> arguments)
        => Binding is null ? builder.CreateBuffer(Description, Name) : (GraphicsPipelineBuffer<T>)arguments[Binding]!;

    internal override void ValidateInput(GraphicsPipelineBuilder builder, IReadOnlyDictionary<GraphicsTemplateParameter, object?> arguments)
    {
        if (Binding is not null)
        {
            var resource = (GraphicsPipelineBuffer<T>)arguments[Binding]!;
            builder.CheckResource(resource);
            if (resource.Description != Description)
            {
                throw new ArgumentException("Buffer input descriptor differs from its definition.");
            }
        }
    }

    internal override void Declare(GraphicsPipelinePass pass, GraphicsPipelineResource resource, ulong offset, ulong count, BarrierScope scope, bool discard, bool registerReference = true)
    {
        if (discard && (offset != 0 || count != Count))
        {
            throw new ArgumentException("Discard requires the entire buffer.");
        }

        pass.UseBufferCore((GraphicsPipelineBuffer<T>)resource, offset, count, scope, discard, repeated: true, registerReference);
    }

    internal override void ValidateUse(ulong offset, ulong count, BarrierScope scope, bool discard)
    {
        using var owner = new GraphicsPipelineBuilder();
        Declare(owner.AddPass("validate", _ => { }), new GraphicsPipelineBuffer<T>(owner, Description, Name), offset, count, scope, discard);
    }

    internal override void Export(GraphicsPipelineBuilder builder, GraphicsPipelineResource resource, BarrierScope scope) => builder.ExportBuffer((GraphicsPipelineBuffer<T>)resource, scope);
}
