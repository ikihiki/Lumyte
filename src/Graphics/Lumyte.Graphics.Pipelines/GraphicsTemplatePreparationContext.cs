using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Pipelines;

/// <summary>Provides allocation-only resolution for one live template stage's preparation recipe.</summary>
internal sealed class GraphicsTemplatePreparationContext
{
    private readonly GraphicsPipelineTemplateInstance _instance;
    private readonly GraphicsPipelinePass _pass;
    private readonly GraphicsPipelinePreparationContext _context;
    private bool _active = true;
    private GraphicsTemplatePreparationContext? _parent;

    internal GraphicsTemplatePreparationContext(GraphicsPipelineTemplateInstance instance, GraphicsPipelinePass pass, GraphicsPipelinePreparationContext context)
    {
        _instance = instance;
        _pass = pass;
        _context = context;
    }

    /// <summary>Gets the borrowed device for instance-local preparation.</summary>
    public IGraphicDevice Device => CheckedInstance().Device ?? throw new InvalidOperationException("Preparation requires a device.");

    internal bool HasSession => CheckedInstance().SessionAssets is not null;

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

    /// <summary>Resolves the exact predeclared shader-data reference after registration materialization.</summary>
    /// <typeparam name="T">The shader-data element type.</typeparam>
    /// <param name="buffer">The immutable storage symbol.</param>
    /// <param name="offset">The exact registered offset.</param>
    /// <param name="count">The exact registered count.</param>
    /// <returns>The invocation-local reference.</returns>
    public IGpuRef<T> GetGpuRef<T>(GraphicsTemplateShaderDataBuffer<T> buffer, ulong offset = 0, ulong? count = null)
        where T : struct, IShaderArguments => CheckedContext().GetGpuRef(_pass, _instance.ShaderDataBuffer(buffer), offset, count);

    /// <summary>Resolves the exact predeclared raw shader reference during preparation.</summary>
    /// <typeparam name="T">The unmanaged element type.</typeparam>
    /// <param name="buffer">The immutable storage symbol.</param>
    /// <param name="offset">The exact registered offset.</param>
    /// <param name="count">The exact registered count.</param>
    /// <returns>The invocation-local reference.</returns>
    public IGpuRef<T> GetGpuRef<T>(GraphicsTemplateBuffer<T> buffer, ulong offset = 0, ulong? count = null)
        where T : unmanaged => CheckedContext().GetGpuRef(_pass, _instance.Buffer(buffer), offset, count);

    /// <summary>Resolves a predeclared sampled reference for instance-local shader payload transfer.</summary>
    /// <param name="texture">The sampled symbol.</param>
    /// <param name="view">The exact declared view.</param>
    /// <returns>The invocation-local reference.</returns>
    public IGpuRef<IGraphicsTextureView> GetGpuRef(GraphicsTemplateTexture texture, TextureViewDesc? view = null)
        => CheckedContext().GetGpuRef(_pass, _instance.Texture(texture), view);

    /// <summary>Resolves a template-local typed upload producer for asynchronous mapping and transfer packing.</summary>
    /// <typeparam name="T">The shader-data type.</typeparam>
    /// <param name="buffer">The host-write staging symbol.</param>
    /// <returns>The borrowed upload allocation.</returns>
    public IGraphicsShaderDataBuffer<T> GetUploadShaderDataBuffer<T>(GraphicsTemplateShaderDataBuffer<T> buffer)
        where T : struct, IShaderArguments => CheckedContext().GetUploadShaderDataBuffer(_pass, _instance.ShaderDataBuffer(buffer));

    /// <summary>Resolves a template-local raw Upload producer.</summary>
    /// <typeparam name="T">The unmanaged element type.</typeparam>
    /// <param name="buffer">The host-write staging symbol.</param>
    /// <returns>The borrowed staging allocation.</returns>
    public IGraphicsBuffer<T> GetUploadBuffer<T>(GraphicsTemplateBuffer<T> buffer)
        where T : unmanaged => CheckedContext().GetUploadBuffer(_pass, _instance.Buffer(buffer));

    /// <summary>Projects a live same-invocation consumer to resolve its fixed payload references before upload.</summary>
    /// <param name="pass">A pass symbol from this definition, retained by final culling.</param>
    /// <returns>An allocation-only child scope invalidated together with this preparation scope.</returns>
    public GraphicsTemplatePreparationContext ForPass(GraphicsTemplatePass pass)
    {
        GraphicsPipelinePass live = CheckedInstance().Pass(pass);
        CheckedContext().GetUses(live);
        return new(_instance, live, _context) { _parent = this };
    }

    /// <summary>Resolves an exact immutable sampler recipe from this live consumer.</summary>
    /// <param name="sampler">The predeclared sampler.</param>
    /// <returns>The invocation-local prepared reference.</returns>
    public IGpuRef<IGraphicsSampler> GetGpuRef(SamplerDesc sampler) => CheckedContext().GetGpuRef(_pass, sampler);

    /// <summary>Transfers partial preparation ownership immediately, including when a recipe later fails.</summary>
    /// <param name="resource">The owner released in reverse order after consumer retirement.</param>
    public void Own(IDisposable resource) => CheckedInstance().Own(resource);

    /// <summary>Gets a typed value snapshotted for this invocation.</summary>
    /// <typeparam name="T">The exact parameter type.</typeparam>
    /// <param name="parameter">The declared parameter identity.</param>
    /// <returns>This instance's value.</returns>
    public T Parameter<T>(GraphicsTemplateParameter<T> parameter) => CheckedInstance().Parameter(parameter);

    internal void OwnRecording(Func<IDisposable> create)
    {
        GraphicsPipelineTemplateInstance instance = CheckedInstance();
        if (instance.RendererStorage is { } data)
        {
            instance.Own(data.ReserveRecording());
        }

        instance.Own(create());
    }

    internal T AcquireNative<T>(SessionSignature descriptor, long bytes, Func<T> create, Action<T> own)
        where T : IDisposable
    {
        GraphicsPipelineTemplateInstance instance = CheckedInstance();
        if (instance.RendererStorage is { } data)
        {
            var owner = new GraphicsRecordedNativeAllocation(data.ReserveRecording(checked(bytes + 128)));
            instance.Own(owner);
            T ownedValue = create();
            owner.Value = ownedValue;
            return ownedValue;
        }

        if (instance.SessionAssets is { } assets)
        {
            return assets.Acquire(descriptor, bytes, create);
        }

        T value = create();
        own(value);
        return value;
    }

    internal void Close() => _active = false;

    private GraphicsPipelineTemplateInstance CheckedInstance()
    {
        _parent?.CheckedInstance();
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
