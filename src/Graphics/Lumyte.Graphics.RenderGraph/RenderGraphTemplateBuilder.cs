using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.RenderGraph;

/// <summary>Authors reusable graphics declarations without holding a device or recording owner.</summary>
/// <remarks>Compile returns a graphics template. Insert it through the common builder's Invoke before final compilation.</remarks>
internal sealed partial class RenderGraphTemplateBuilder
{
    private readonly GraphicsPipelineTemplateBuilder _declarations = new();

    /// <summary>Declares a temporary texture without allocating it.</summary>
    /// <param name="description">The static allocation recipe.</param>
    /// <param name="name">The diagnostic name.</param>
    /// <returns>A definition-local resource symbol.</returns>
    public GraphicsTemplateTexture CreateTexture(TextureDesc description, string name = "texture") => _declarations.CreateTexture(description, name);

    /// <summary>Declares a texture supplied explicitly at each insertion.</summary>
    /// <param name="description">The checked descriptor contract.</param>
    /// <param name="name">The diagnostic name.</param>
    /// <returns>A definition-local input symbol.</returns>
    public GraphicsTemplateTexture InputTexture(TextureDesc description, string name = "input") => _declarations.InputTexture(description, name);

    /// <summary>Declares reusable raw buffer storage.</summary>
    /// <typeparam name="T">The unmanaged element.</typeparam>
    /// <param name="description">The descriptor contract.</param>
    /// <param name="name">The diagnostic name.</param>
    /// <returns>A buffer symbol.</returns>
    public GraphicsTemplateBuffer<T> CreateBuffer<T>(BufferDesc<T> description, string name = "buffer")
        where T : unmanaged => _declarations.CreateBuffer(description, name);

    /// <summary>Declares an explicitly bound typed buffer input.</summary>
    /// <typeparam name="T">The unmanaged element.</typeparam>
    /// <param name="description">The input descriptor contract.</param>
    /// <param name="name">The diagnostic name.</param>
    /// <returns>A buffer symbol with a typed Binding parameter.</returns>
    public GraphicsTemplateBuffer<T> InputBuffer<T>(BufferDesc<T> description, string name = "buffer-input")
        where T : unmanaged => _declarations.InputBuffer(description, name);

    /// <summary>Declares automatic typed shader data or an explicitly bound shader data input.</summary>
    /// <typeparam name="T">The generated argument type.</typeparam>
    /// <param name="artifact">The ABI artifact.</param>
    /// <param name="count">The logical count.</param>
    /// <param name="name">The diagnostic name.</param>
    /// <param name="input">Whether to declare an input binding.</param>
    /// <param name="memory">The exact input memory purpose; temporary data requires Automatic.</param>
    /// <returns>The shader data symbol.</returns>
    public GraphicsTemplateShaderDataBuffer<T> ShaderDataBuffer<T>(ShaderArtifact artifact, ulong count, string name = "shader-data", bool input = false, MemoryPreference memory = MemoryPreference.Automatic)
        where T : struct, IShaderArguments => _declarations.ShaderDataBuffer<T>(artifact, count, name, input, memory);

    /// <summary>Declares an observable external buffer access.</summary>
    /// <param name="storage">The declared symbol.</param>
    /// <param name="scope">The external accesses.</param>
    public void ExportBuffer(GraphicsTemplateStorage storage, BarrierScope scope) => _declarations.ExportBuffer(storage, scope);

    /// <summary>Declares a fixed recording stage.</summary>
    /// <param name="name">The diagnostic name.</param>
    /// <param name="record">The immutable borrowed recording recipe.</param>
    /// <returns>The pass declaration.</returns>
    public RenderGraphPass AddPass(string name, Action<RenderGraphRecordingContext> record) => new(_declarations.AddPass(name, context => record(new(context))));

    /// <summary>Declares a projected result without making each insertion a global output root.</summary>
    /// <param name="texture">The result symbol.</param>
    public void MarkOutput(GraphicsTemplateTexture texture) => _declarations.MarkOutput(texture);

    /// <summary>Declares a projected storage result, not an observable export.</summary>
    /// <param name="storage">The declared storage result.</param>
    public void MarkOutput(GraphicsTemplateStorage storage) => _declarations.MarkOutput(storage);

    /// <summary>Declares an observable final state and scope for an exported image.</summary>
    /// <param name="texture">The exported symbol.</param>
    /// <param name="state">The final state.</param>
    /// <param name="scope">The final accesses.</param>
    public void ExportTexture(GraphicsTemplateTexture texture, TextureState state, BarrierScope scope) => _declarations.ExportTexture(texture, state, scope);

    /// <summary>Declares a typed per-invocation value without capturing it in this definition.</summary>
    /// <typeparam name="T">The exact value type.</typeparam>
    /// <returns>The immutable parameter identity.</returns>
    internal GraphicsTemplateParameter<T> Parameter<T>() => _declarations.Parameter<T>();

    /// <summary>Declares a stage with fresh instance-owned preparation.</summary>
    /// <typeparam name="T">The prepared payload.</typeparam>
    /// <param name="name">The diagnostic name.</param>
    /// <param name="prepare">The allocation-only preparation recipe.</param>
    /// <param name="record">The recording recipe.</param>
    /// <returns>The pass declaration.</returns>
    internal GraphicsTemplatePass AddPass<T>(string name, Func<GraphicsTemplatePreparationContext, T> prepare, Action<GraphicsTemplateContext, T> record)
        where T : class, IDisposable => _declarations.AddPass(name, prepare, record);

    /// <summary>Analyzes reusable graphics declarations rather than producing a native recording plan.</summary>
    /// <returns>The immutable graphics-specific template.</returns>
    internal GraphicsPipelineTemplate Compile() => _declarations.Compile();

    internal void ValidateInvocation(GraphicsPipelineBuilder destination, IReadOnlyDictionary<GraphicsTemplateTexture, GraphicsPipelineTexture>? inputs, GraphicsTemplateArguments? arguments)
        => _declarations.ValidateInvocation(destination, inputs, arguments);
}
