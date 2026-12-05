using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Pipelines;

/// <summary>Defines typed shader data and transfer metadata without reflection or a prepared argument table.</summary>
/// <typeparam name="T">The generated shader argument type.</typeparam>
public sealed class GraphicsTemplateShaderDataBuffer<T> : GraphicsTemplateStorage
    where T : struct, IShaderArguments
{
    internal GraphicsTemplateShaderDataBuffer(GraphicsPipelineTemplateBuilder owner, int index, ShaderArtifact artifact, ulong count, string name, GraphicsTemplateParameter<GraphicsPipelineShaderDataBuffer<T>>? binding, MemoryPreference memory)
        : base(owner, index, count, name, binding is not null)
    {
        Artifact = artifact;
        Binding = binding;
        Memory = memory;
    }

    /// <summary>Gets the immutable ABI artifact.</summary>
    public ShaderArtifact Artifact { get; }

    /// <summary>Gets the exact input memory purpose, or Automatic for temporary data.</summary>
    public MemoryPreference Memory { get; }

    /// <summary>Gets the explicit typed binding parameter, or null for temporary data.</summary>
    internal GraphicsTemplateParameter<GraphicsPipelineShaderDataBuffer<T>>? Binding { get; }

    internal override bool OwnsBinding(GraphicsTemplateParameter parameter) => ReferenceEquals(Binding, parameter);

    internal override GraphicsPipelineResource Instantiate(GraphicsPipelineBuilder builder, IReadOnlyDictionary<GraphicsTemplateParameter, object?> arguments)
        => Binding is null ? (Memory == MemoryPreference.Upload ? builder.CreateUploadShaderDataBuffer<T>(Artifact, Count, Name) : builder.CreateShaderDataBuffer<T>(Artifact, Count, Name)) : (GraphicsPipelineShaderDataBuffer<T>)arguments[Binding]!;

    internal override void ValidateInput(GraphicsPipelineBuilder builder, IReadOnlyDictionary<GraphicsTemplateParameter, object?> arguments)
    {
        if (Binding is not null)
        {
            var resource = (GraphicsPipelineShaderDataBuffer<T>)arguments[Binding]!;
            builder.CheckResource(resource);
            if (resource.Count != Count || resource.Memory != Memory)
            {
                throw new ArgumentException("Shader-data input count differs from its definition.");
            }
        }
    }

    internal override void Declare(GraphicsPipelinePass pass, GraphicsPipelineResource resource, ulong offset, ulong count, BarrierScope scope, bool discard, bool registerReference = true)
    {
        GraphicsPipelineValidation.WholeDiscard(offset, count, Count, discard);

        pass.UseShaderDataCore((GraphicsPipelineShaderDataBuffer<T>)resource, offset, count, scope, discard, repeated: true, registerReference);
    }

    internal override void ValidateUse(ulong offset, ulong count, BarrierScope scope, bool discard)
    {
        GraphicsPipelineValidation.WholeDiscard(offset, count, Count, discard);
        GraphicsPipelineValidation.BufferRange(offset, count, Count);
        GraphicsPipelineValidation.Scope(scope, required: true);
        GraphicsPipelineValidation.ShaderDataAccess(Memory, scope);
        GraphicsPipelineValidation.Discard(scope, discard);
    }

    internal override void Export(GraphicsPipelineBuilder builder, GraphicsPipelineResource resource, BarrierScope scope) => builder.ExportShaderDataBuffer((GraphicsPipelineShaderDataBuffer<T>)resource, scope);
}
