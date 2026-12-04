using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Pipelines;

/// <summary>Provides allocation-only resolution for one live template stage's preparation recipe.</summary>
public sealed class GraphicsTemplatePreparationContext
{
    private readonly GraphicsPipelineTemplateInstance _instance;
    private readonly GraphicsPipelinePass _pass;
    private readonly GraphicsPipelinePreparationContext _context;
    private bool _active = true;

    internal GraphicsTemplatePreparationContext(GraphicsPipelineTemplateInstance instance, GraphicsPipelinePass pass, GraphicsPipelinePreparationContext context)
    {
        _instance = instance;
        _pass = pass;
        _context = context;
    }

    /// <summary>Gets the borrowed device for instance-local preparation.</summary>
    public IGraphicDevice Device => CheckedInstance().Device ?? throw new InvalidOperationException("Preparation requires a device.");

    /// <summary>Resolves a declared image without exposing commands or authoring a pass.</summary>
    /// <param name="texture">The image symbol declared by this stage.</param>
    /// <returns>The borrowed allocation, valid through instance retirement.</returns>
    public IGraphicsTexture GetTexture(GraphicsTemplateTexture texture) => CheckedContext().GetTexture(_pass, _instance.Texture(texture));

    /// <summary>Resolves a declared typed raw buffer without command access.</summary>
    /// <typeparam name="T">The unmanaged element type.</typeparam>
    /// <param name="buffer">The declaration symbol.</param>
    /// <param name="access">The required shader access.</param>
    /// <returns>The borrowed allocation.</returns>
    public IGraphicsBuffer<T> GetBuffer<T>(GraphicsTemplateBuffer<T> buffer, ArgumentBufferAccess access = ArgumentBufferAccess.Read)
        where T : unmanaged => CheckedContext().GetBuffer(_pass, _instance.Buffer(buffer), access);

    /// <summary>Resolves declared shader data without dropping its transfer metadata.</summary>
    /// <typeparam name="T">The generated argument type.</typeparam>
    /// <param name="buffer">The definition symbol.</param>
    /// <returns>The borrowed allocation.</returns>
    public IGraphicsShaderDataBuffer<T> GetShaderDataBuffer<T>(GraphicsTemplateShaderDataBuffer<T> buffer)
        where T : struct, IShaderArguments => CheckedContext().GetShaderDataBuffer(_pass, _instance.ShaderDataBuffer(buffer));

    /// <summary>Transfers partial preparation ownership immediately, including when a recipe later fails.</summary>
    /// <param name="resource">The owner released in reverse order after consumer retirement.</param>
    public void Own(IDisposable resource) => CheckedInstance().Own(resource);

    /// <summary>Gets a typed value snapshotted for this invocation.</summary>
    /// <typeparam name="T">The exact parameter type.</typeparam>
    /// <param name="parameter">The declared parameter identity.</param>
    /// <returns>This instance's value.</returns>
    public T Parameter<T>(GraphicsTemplateParameter<T> parameter) => CheckedInstance().Parameter(parameter);

    internal void Close() => _active = false;

    private GraphicsPipelineTemplateInstance CheckedInstance()
    {
        if (!_active)
        {
            throw new InvalidOperationException("Template preparation context is no longer active.");
        }

        return _instance;
    }

    private GraphicsPipelinePreparationContext CheckedContext()
    {
        CheckedInstance();
        return _context;
    }
}
