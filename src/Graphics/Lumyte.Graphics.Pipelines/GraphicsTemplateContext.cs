using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Pipelines;

/// <summary>Resolves definition symbols in exactly one recording invocation.</summary>
internal sealed class GraphicsTemplateContext
{
    private readonly GraphicsPipelineTemplateInstance _instance;
    private readonly int _pass;

    internal GraphicsTemplateContext(GraphicsPipelineTemplateInstance instance, int pass, GraphicsPipelineContext context)
    {
        _instance = instance;
        _pass = pass;
        Context = context;
    }

    /// <summary>Gets the scoped common recording context.</summary>
    public GraphicsPipelineContext Context { get; }

    /// <summary>Gets the instance-owned payload after successful preparation.</summary>
    public IDisposable Payload => _instance.Payload(_pass);

    internal GraphicsTemplatePass.Declaration Declaration => _instance.Declaration(_pass);

    /// <summary>Borrows an instance-owned result from a declared live preparation producer.</summary>
    /// <typeparam name="T">The exact payload type.</typeparam>
    /// <param name="pass">The producer symbol from this immutable definition.</param>
    /// <returns>The prepared payload, valid only during this recording callback.</returns>
    public T GetPayload<T>(GraphicsTemplatePass pass)
        where T : class, IDisposable
    {
        Context.EnsureActive();
        _instance.Pass(pass);
        return (T)_instance.Payload(pass.Index);
    }

    /// <summary>Resolves an immutable definition symbol to this insertion's live handle.</summary>
    /// <param name="texture">The definition symbol.</param>
    /// <returns>A graph-local handle accepted by the common recording context.</returns>
    public GraphicsPipelineTexture Texture(GraphicsTemplateTexture texture) => _instance.Texture(texture);

    /// <summary>Resolves a typed raw buffer symbol in this recording instance.</summary>
    /// <typeparam name="T">The unmanaged element.</typeparam>
    /// <param name="buffer">The definition symbol.</param>
    /// <returns>The graph-local handle.</returns>
    public GraphicsPipelineBuffer<T> Buffer<T>(GraphicsTemplateBuffer<T> buffer)
        where T : unmanaged => _instance.Buffer(buffer);

    /// <summary>Resolves shader data while preserving its generated transfer metadata.</summary>
    /// <typeparam name="T">The generated argument type.</typeparam>
    /// <param name="buffer">The definition symbol.</param>
    /// <returns>The graph-local handle.</returns>
    public GraphicsPipelineShaderDataBuffer<T> ShaderDataBuffer<T>(GraphicsTemplateShaderDataBuffer<T> buffer)
        where T : struct, IShaderArguments => _instance.ShaderDataBuffer(buffer);

    /// <summary>Gets a typed value snapshotted for this invocation.</summary>
    /// <typeparam name="T">The exact parameter type.</typeparam>
    /// <param name="parameter">The declared parameter identity.</param>
    /// <returns>This instance's value.</returns>
    public T Parameter<T>(GraphicsTemplateParameter<T> parameter) => _instance.Parameter(parameter);

    internal void Own(IDisposable owner) => _instance.Own(owner);
}
