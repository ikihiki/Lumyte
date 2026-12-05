using Lumyte.Graphics.Abstractions;

using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.RenderGraph;

/// <summary>Provides standalone RenderGraph functionality.</summary>
public sealed partial class RenderGraph : IDisposable
{
    private readonly RenderGraphTemplateBuilder _adapter = new();

    private readonly IGraphicDevice? _device;

    private readonly string _name;

    private readonly List<GraphicsResourceField> _native = [];

    private readonly List<GraphicsResourceField> _logical = [];

    private readonly List<GraphicsResourceOrigin> _origins = [];

    private readonly List<Func<GraphicsInputProjection<Frame>, object>> _project = [];

    private readonly List<object> _inputs = [];

    private readonly List<GraphicsResourceInitialState> _states = [];

    private bool _closed;

    /// <summary>Initializes a new instance of the <see cref="RenderGraph"/> class for standalone recording.</summary>
    /// <param name="device">The device value.</param>
    /// <param name="name">The name value.</param>
    public RenderGraph(IGraphicDevice device, string name = "render-graph")
    {
        ArgumentNullException.ThrowIfNull(device);
        _device = device;
        _name = name;
    }

    /// <summary>Initializes a new instance of the <see cref="RenderGraph"/> class for device-free template composition.</summary>
    internal RenderGraph()
    {
        _name = "render-graph-template";
    }

    /// <summary>Provides standalone RenderGraph functionality.</summary>
    /// <returns>The graph result.</returns>
    /// <param name="description">The description value.</param>
    /// <param name="name">The name value.</param>
    public RenderGraphTexture CreateTexture(TextureDesc description, string name = "texture")
    {
        Check();
        return new(this, _adapter.CreateTexture(description, name));
    }

    /// <typeparam name="T">The T value.</typeparam>
    /// <summary>Provides standalone RenderGraph functionality.</summary>
    /// <returns>The graph result.</returns>
    /// <param name="description">The description value.</param>
    /// <param name="name">The name value.</param>
    public RenderGraphBuffer<T> CreateBuffer<T>(BufferDesc<T> description, string name = "buffer")
    where T : unmanaged
    {
        Check();
        return new(this, _adapter.CreateBuffer(description, name));
    }

    /// <typeparam name="T">The T value.</typeparam>
    /// <summary>Provides standalone RenderGraph functionality.</summary>
    /// <returns>The graph result.</returns>
    /// <param name="artifact">The artifact value.</param>
    /// <param name="count">The count value.</param>
    /// <param name="name">The name value.</param>
    public RenderGraphShaderData<T> CreateShaderDataBuffer<T>(ShaderArtifact artifact, ulong count, string name = "shader-data")
    where T : struct, IShaderArguments
    {
        Check();
        return new(this, _adapter.ShaderDataBuffer<T>(artifact, count, name));
    }

    /// <summary>Provides standalone RenderGraph functionality.</summary>
    /// <returns>The graph result.</returns>
    /// <param name="texture">The texture value.</param>
    /// <param name="state">The state value.</param>
    /// <param name="scope">The scope value.</param>
    /// <param name="name">The name value.</param>
    public RenderGraphTexture ImportTexture(IGraphicsTexture texture, TextureState state, BarrierScope scope, string name = "input")
    {
        CheckStandalone();
        ArgumentNullException.ThrowIfNull(texture);

        var desc = new TextureDesc
        {
            Width = texture.Width,
            Height = texture.Height,
            MipLevels = texture.MipLevels,
            ArrayLayers = texture.ArrayLayers,
            Format = texture.Format,
            Usage = texture.Usage,
        };

        name = $"{name}-{_inputs.Count}";
        GraphicsTemplateTexture symbol = _adapter.InputTexture(desc, name);

        int slot = _inputs.Count;

        var native = new GraphicsNativeResourceField<Frame, IGraphicsTexture>(name, GraphicsResourceDescriptor.Texture(desc), frame => (IGraphicsTexture)frame.Resources[slot], frame => frame.States[slot]);

        GraphicsResourceField<Input, IGraphicsTexture> field = _adapter.TextureField<Input>(symbol, value => (GraphicsResourceValue<IGraphicsTexture>)value.Resources[slot]);

        Add(texture, new(state, scope), native, field, projection => projection.Resource(native));

        return new(this, symbol);
    }

    /// <typeparam name="T">The T value.</typeparam>
    /// <summary>Provides standalone RenderGraph functionality.</summary>
    /// <returns>The graph result.</returns>
    /// <param name="buffer">The buffer value.</param>
    /// <param name="scope">The scope value.</param>
    /// <param name="name">The name value.</param>
    public RenderGraphBuffer<T> ImportBuffer<T>(IGraphicsBuffer<T> buffer, BarrierScope scope, string name = "buffer-input")
    where T : unmanaged
    {
        CheckStandalone();
        ArgumentNullException.ThrowIfNull(buffer);

        var desc = new BufferDesc<T>
        {
            Count = buffer.Count,
            Usage = buffer.Usage,
            Memory = buffer.Memory,
        };

        name = $"{name}-{_inputs.Count}";
        GraphicsTemplateBuffer<T> symbol = _adapter.InputBuffer(desc, name);

        int slot = _inputs.Count;

        var native = new GraphicsNativeResourceField<Frame, IGraphicsBuffer<T>>(name, GraphicsResourceDescriptor.Buffer(desc), frame => (IGraphicsBuffer<T>)frame.Resources[slot], frame => frame.States[slot]);

        GraphicsResourceField<Input, IGraphicsBuffer<T>> field = _adapter.BufferField<Input, T>(symbol, value => (GraphicsResourceValue<IGraphicsBuffer<T>>)value.Resources[slot]);

        Add(buffer, new(TextureState.Undefined, scope), native, field, projection => projection.Resource(native));

        return new(this, symbol);
    }

    /// <typeparam name="T">The T value.</typeparam>
    /// <summary>Provides standalone RenderGraph functionality.</summary>
    /// <returns>The graph result.</returns>
    /// <param name="buffer">The buffer value.</param>
    /// <param name="artifact">The artifact value.</param>
    /// <param name="scope">The scope value.</param>
    /// <param name="name">The name value.</param>
    public RenderGraphShaderData<T> ImportShaderDataBuffer<T>(IGraphicsShaderDataBuffer<T> buffer, ShaderArtifact artifact, BarrierScope scope, string name = "shader-data-input")
    where T : struct, IShaderArguments
    {
        CheckStandalone();
        ArgumentNullException.ThrowIfNull(buffer);

        name = $"{name}-{_inputs.Count}";
        GraphicsTemplateShaderDataBuffer<T> symbol = _adapter.ShaderDataBuffer<T>(artifact, buffer.Count, name, true, buffer.Memory);

        int slot = _inputs.Count;

        var native = new GraphicsNativeResourceField<Frame, IGraphicsShaderDataBuffer<T>>(name, GraphicsResourceDescriptor.ShaderData<T>(artifact, buffer.Count, buffer.Memory), frame => (IGraphicsShaderDataBuffer<T>)frame.Resources[slot], frame => frame.States[slot]);

        GraphicsResourceField<Input, IGraphicsShaderDataBuffer<T>> field = _adapter.ShaderDataField<Input, T>(symbol, value => (GraphicsResourceValue<IGraphicsShaderDataBuffer<T>>)value.Resources[slot]);

        Add(buffer, new(TextureState.Undefined, scope), native, field, projection => projection.Resource(native));

        return new(this, symbol);
    }

    /// <summary>Provides standalone RenderGraph functionality.</summary>
    /// <returns>The graph result.</returns>
    /// <param name="name">The name value.</param>
    /// <param name="record">The record value.</param>
    public StandaloneRenderGraphPass AddPass(string name, Action<StandaloneRenderGraphContext> record)
    {
        Check();
        ArgumentNullException.ThrowIfNull(record);

        return new(this, _adapter.AddPass(name, context => record(new(this, context))));
    }

    /// <summary>Provides standalone RenderGraph functionality.</summary>
    /// <param name="texture">The texture value.</param>
    public void MarkOutput(RenderGraphTexture texture)
    {
        Check(texture);
        _adapter.MarkOutput((GraphicsTemplateTexture)texture.Symbol);
    }

    /// <typeparam name="T">The T value.</typeparam>
    /// <summary>Provides standalone RenderGraph functionality.</summary>
    /// <param name="buffer">The buffer value.</param>
    public void MarkOutput<T>(RenderGraphBuffer<T> buffer)
    where T : unmanaged
    {
        Check(buffer);
        _adapter.MarkOutput((GraphicsTemplateStorage)buffer.Symbol);
    }

    /// <summary>Retains a shader-data result without requesting host access or an export transition.</summary>
    /// <typeparam name="T">The shader-data argument type.</typeparam>
    /// <param name="buffer">The result storage.</param>
    public void MarkOutput<T>(RenderGraphShaderData<T> buffer)
        where T : struct, IShaderArguments
    {
        Check(buffer);
        _adapter.MarkOutput((GraphicsTemplateStorage)buffer.Symbol);
    }

    /// <summary>Provides standalone RenderGraph functionality.</summary>
    /// <param name="texture">The texture value.</param>
    /// <param name="state">The state value.</param>
    /// <param name="scope">The scope value.</param>
    public void ExportTexture(RenderGraphTexture texture, TextureState state, BarrierScope scope)
    {
        Check(texture);
        _adapter.ExportTexture((GraphicsTemplateTexture)texture.Symbol, state, scope);
    }

    /// <typeparam name="T">The T value.</typeparam>
    /// <summary>Provides standalone RenderGraph functionality.</summary>
    /// <param name="buffer">The buffer value.</param>
    /// <param name="scope">The scope value.</param>
    public void ExportBuffer<T>(RenderGraphBuffer<T> buffer, BarrierScope scope)
    where T : unmanaged
    {
        Check(buffer);
        _adapter.ExportBuffer((GraphicsTemplateBuffer<T>)buffer.Symbol, scope);
    }

    /// <typeparam name="T">The T value.</typeparam>
    /// <summary>Provides standalone RenderGraph functionality.</summary>
    /// <param name="buffer">The buffer value.</param>
    /// <param name="scope">The scope value.</param>
    public void ExportShaderDataBuffer<T>(RenderGraphShaderData<T> buffer, BarrierScope scope)
    where T : struct, IShaderArguments
    {
        Check(buffer);
        _adapter.ExportBuffer((GraphicsTemplateStorage)buffer.Symbol, scope);
    }

    /// <summary>Provides standalone RenderGraph functionality.</summary>
    /// <returns>The graph result.</returns>
    public CompiledRenderGraph Compile()
    {
        CheckStandalone();
        _closed = true;

        using GraphicsBoundPipelineTemplate template = Bind();
        using var builder = new GraphicsPipelineBuilder(_device!, _name);
        GraphicsPipelineTemplateInstance instance = builder.Invoke(template);
        return new(this, builder.Compile(), instance);
    }

    /// <summary>Freezes concrete borrowed imports and states into a one-admission common template.</summary>
    /// <returns>A bound template consumed by ordinary Invoke without a caller frame.</returns>
    public GraphicsBoundPipelineTemplate CompileToTemplate()
    {
        CheckStandalone();
        _closed = true;
        return Bind();
    }

    /// <summary>Provides standalone RenderGraph functionality.</summary>
    public void Dispose()
    {
        _closed = true;
        _inputs.Clear();
    }

    internal void Check(RenderGraphResource resource)
    {
        Check();
        ArgumentNullException.ThrowIfNull(resource);
        if (!ReferenceEquals(resource.Owner, this))
        {
            throw new ArgumentException("Foreign graph resource.", nameof(resource));
        }
    }

    internal void CheckOwner(RenderGraphResource resource)
    {
        ArgumentNullException.ThrowIfNull(resource);
        if (!ReferenceEquals(resource.Owner, this))
        {
            throw new ArgumentException("Foreign graph resource.", nameof(resource));
        }
    }

    internal void Check() => ObjectDisposedException.ThrowIf(_closed, this);

    private GraphicsBoundPipelineTemplate Bind()
    {
        var contract = new GraphicsStageContract<Frame, Input>(new(_native), new(_logical), _origins, [], GraphicsStageEffects.None, inputProjection: projection => new(_project.Select(read => read(projection)).ToArray()));
        GraphicsPipelineTemplate<Frame, RenderGraphOutput> template = _adapter.Compile(new GraphicsInputStage<Frame, Input>(contract));
        var frame = new Frame(_inputs.ToArray(), _states.ToArray());
        _inputs.Clear();
        return new(_device!, (builder, outputs) => builder.Invoke(template, frame, outputs), template.Dispose);
    }

    private void CheckStandalone()
    {
        Check();
        if (_device is null)
        {
            throw new InvalidOperationException("Native imports and compilation require RenderGraph(device).");
        }
    }

    private void CheckDeviceFree()
    {
        Check();
        if (_device is not null || _inputs.Count != 0)
        {
            throw new InvalidOperationException("Reusable templates require device-free RenderGraph() without captured native imports.");
        }
    }

    private void Add(object resource, GraphicsResourceInitialState state, GraphicsResourceField native, GraphicsResourceField logical, Func<GraphicsInputProjection<Frame>, object> projection)
    {
        _inputs.Add(resource);
        _states.Add(state);
        _native.Add(native);
        _logical.Add(logical);
        _origins.Add(new(logical, GraphicsResourceSource.Field(native)));
        _project.Add(projection);
    }

    private sealed record Frame(object[] Resources, GraphicsResourceInitialState[] States);

    private sealed record Input(object[] Resources);
}
