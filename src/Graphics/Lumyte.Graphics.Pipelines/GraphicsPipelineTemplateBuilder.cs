using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Pipelines;

/// <summary>Authors fixed graphics topology without a device, allocations or prepared bindings.</summary>
public sealed partial class GraphicsPipelineTemplateBuilder
{
    private readonly List<GraphicsTemplateTexture> _textures = [];
    private readonly List<GraphicsTemplatePass> _passes = [];
    private readonly HashSet<GraphicsTemplateTexture> _outputs = [];
    private readonly Dictionary<GraphicsTemplateTexture, TextureExport> _exports = [];
    private readonly List<GraphicsTemplateParameter> _parameters = [];
    private readonly List<GraphicsTemplateStorage> _storage = [];
    private readonly Dictionary<GraphicsTemplateStorage, BarrierScope> _storageExports = [];
    private HashSet<GraphicsTemplateStorage>? _storageOutputs;
    private int _uses;
    private int _dependencies;
    private bool _compiled;

    /// <summary>Declares a temporary texture descriptor.</summary>
    /// <param name="description">The static allocation contract.</param>
    /// <param name="name">The diagnostic name.</param>
    /// <returns>A definition-local symbol.</returns>
    internal GraphicsTemplateTexture CreateTexture(TextureDesc description, string name = "texture") => Texture(description, name, false);

    /// <summary>Declares a texture that must be bound explicitly on every insertion.</summary>
    /// <param name="description">The required format, dimensions and usages.</param>
    /// <param name="name">The diagnostic name.</param>
    /// <returns>A definition-local input symbol.</returns>
    internal GraphicsTemplateTexture InputTexture(TextureDesc description, string name = "input") => Texture(description, name, true);

    /// <summary>Declares a static raw buffer recipe.</summary>
    /// <typeparam name="T">The unmanaged element.</typeparam>
    /// <param name="description">The exact allocation contract.</param>
    /// <param name="name">The diagnostic name.</param>
    /// <returns>A symbolic temporary buffer.</returns>
    internal GraphicsTemplateBuffer<T> CreateBuffer<T>(BufferDesc<T> description, string name = "buffer")
        where T : unmanaged => Buffer(description, name, false);

    /// <summary>Declares an explicitly bound raw buffer input.</summary>
    /// <typeparam name="T">The unmanaged element.</typeparam>
    /// <param name="description">The checked descriptor contract.</param>
    /// <param name="name">The diagnostic name.</param>
    /// <returns>A symbol whose Binding parameter must be supplied to Invoke.</returns>
    internal GraphicsTemplateBuffer<T> InputBuffer<T>(BufferDesc<T> description, string name = "buffer-input")
        where T : unmanaged => Buffer(description, name, true);

    /// <summary>Declares automatic shader data with its generated ABI and transfer metadata.</summary>
    /// <typeparam name="T">The generated argument type.</typeparam>
    /// <param name="artifact">The immutable ABI artifact.</param>
    /// <param name="count">The positive logical count.</param>
    /// <param name="name">The diagnostic name.</param>
    /// <param name="input">Whether an existing graph handle must be explicitly bound.</param>
    /// <param name="memory">The exact storage memory purpose, including template-local Upload staging.</param>
    /// <returns>A typed shader data symbol.</returns>
    internal GraphicsTemplateShaderDataBuffer<T> ShaderDataBuffer<T>(ShaderArtifact artifact, ulong count, string name = "shader-data", bool input = false, MemoryPreference memory = MemoryPreference.Automatic)
        where T : struct, IShaderArguments
    {
        ArgumentNullException.ThrowIfNull(artifact);
        ValidateStorage(count, name);
        if (memory is not (MemoryPreference.Automatic or MemoryPreference.Upload))
        {
            throw new ArgumentException("Shader data supports Automatic or Upload storage.", nameof(memory));
        }

        GraphicsTemplateParameter<GraphicsPipelineShaderDataBuffer<T>>? binding = input ? Parameter<GraphicsPipelineShaderDataBuffer<T>>() : null;
        var symbol = new GraphicsTemplateShaderDataBuffer<T>(this, _storage.Count, artifact, count, name, binding, memory);
        _storage.Add(symbol);
        return symbol;
    }

    /// <summary>Declares an externally observable final buffer access.</summary>
    /// <param name="storage">The symbolic buffer.</param>
    /// <param name="scope">The subsequent external accesses.</param>
    internal void ExportBuffer(GraphicsTemplateStorage storage, BarrierScope scope)
    {
        Check(storage);
        GraphicsPipelineValidation.Scope(scope, required: true);
        storage.ValidateUse(0, storage.Count, scope, false);
        _storageExports[storage] = scope;
    }

    /// <summary>Adds a fixed recording stage; the callback is never used to author topology.</summary>
    /// <param name="name">The diagnostic name.</param>
    /// <param name="record">The borrowed immutable recording recipe.</param>
    /// <returns>The pass declaration.</returns>
    internal GraphicsTemplatePass AddPass(string name, Action<GraphicsTemplateContext> record) => Add(name, record, null);

    /// <summary>Adds a stage with a fresh typed payload prepared before any recording.</summary>
    /// <typeparam name="T">The instance-owned payload type.</typeparam>
    /// <param name="name">The diagnostic name.</param>
    /// <param name="prepare">Allocates the payload for a live instance only.</param>
    /// <param name="record">Records with that instance's prepared payload.</param>
    /// <returns>The pass declaration.</returns>
    internal GraphicsTemplatePass AddPass<T>(string name, Func<GraphicsTemplatePreparationContext, T> prepare, Action<GraphicsTemplateContext, T> record)
        where T : class, IDisposable
    {
        ArgumentNullException.ThrowIfNull(prepare);
        ArgumentNullException.ThrowIfNull(record);
        return Add(name, context => record(context, (T)context.Payload), context => prepare(context));
    }

    /// <summary>Adds a fixed stage with cancellable fresh asynchronous preparation after culling.</summary>
    /// <typeparam name="T">The instance-owned payload type.</typeparam>
    /// <param name="name">The diagnostic name.</param>
    /// <param name="prepare">Prepares only live instances; transfer partial owners with context.Own.</param>
    /// <param name="record">Records with the completed instance payload.</param>
    /// <returns>The fixed pass declaration.</returns>
    internal GraphicsTemplatePass AddPassAsync<T>(string name, Func<GraphicsTemplatePreparationContext, CancellationToken, ValueTask<T>> prepare, Action<GraphicsTemplateContext, T> record)
        where T : class, IDisposable
    {
        ArgumentNullException.ThrowIfNull(prepare);
        ArgumentNullException.ThrowIfNull(record);
        return Add(name, context => record(context, (T)context.Payload), null, (context, token) => GraphicsPreparationOperation.Map(prepare(context, token), payload => (IDisposable)payload));
    }

    /// <summary>Marks an observable result symbol.</summary>
    /// <param name="texture">The declared output.</param>
    internal void MarkOutput(GraphicsTemplateTexture texture)
    {
        Check(texture);
        _outputs.Add(texture);
    }

    /// <summary>Declares a storage result root without requesting an external access or state transition.</summary>
    /// <param name="storage">The definition-owned storage symbol.</param>
    internal void MarkOutput(GraphicsTemplateStorage storage)
    {
        Check(storage);
        (_storageOutputs ??= []).Add(storage);
    }

    /// <summary>Declares an externally observable texture state transition for each insertion.</summary>
    /// <param name="texture">The exported symbol.</param>
    /// <param name="state">The final external state.</param>
    /// <param name="scope">The final external accesses.</param>
    internal void ExportTexture(GraphicsTemplateTexture texture, TextureState state, BarrierScope scope)
    {
        Check(texture);
        if (state == TextureState.Undefined || (state == TextureState.Present && (!texture.IsInput || scope != default)))
        {
            throw new ArgumentException("Present requires an explicit borrowed input and empty scope; all exports require a defined state.", nameof(state));
        }

        if (state != TextureState.Present)
        {
            GraphicsPipelineValidation.Scope(scope, required: true);
            GraphicsPipelineValidation.ValidateTextureState(texture.Description.Format, texture.Description.Usage, true, state, scope);
        }

        _outputs.Add(texture);
        _exports[texture] = new(texture, state, scope);
    }

    /// <summary>Checks obvious admission failures before a raw author source is consumed.</summary>
    /// <param name="destination">The final common builder.</param>
    /// <param name="inputs">The explicit texture slot bindings.</param>
    /// <param name="arguments">The typed per-invocation values.</param>
    internal void ValidateInvocation(GraphicsPipelineBuilder destination, IReadOnlyDictionary<GraphicsTemplateTexture, GraphicsPipelineTexture>? inputs = null, GraphicsTemplateArguments? arguments = null)
    {
        EnsureBuilding();
        ArgumentNullException.ThrowIfNull(destination);
        destination.EnsureBuilding();
        if ((inputs?.Count ?? 0) != _textures.Count(texture => texture.IsInput))
        {
            throw new ArgumentException("Every input slot must be explicitly bound.", nameof(inputs));
        }

        foreach ((GraphicsTemplateTexture symbol, GraphicsPipelineTexture resource) in inputs ?? new Dictionary<GraphicsTemplateTexture, GraphicsPipelineTexture>())
        {
            Check(symbol);
            destination.CheckResource(resource);
            if (!symbol.IsInput || symbol.Description != resource.Description)
            {
                throw new ArgumentException("Input symbol or descriptor differs from the raw definition.", nameof(inputs));
            }
        }

        if (_exports.Values.Any(export => export.State == TextureState.Present && inputs![export.Texture].IsTransient))
        {
            throw new ArgumentException("Present requires a borrowed native texture input.", nameof(inputs));
        }

        Dictionary<GraphicsTemplateParameter, object?> values = (arguments ?? new GraphicsTemplateArguments()).Snapshot(_parameters);
        foreach (GraphicsTemplateStorage storage in _storage)
        {
            storage.ValidateInput(destination, values);
        }

        if (destination.Device is null && (_textures.Any(texture => !texture.IsInput) || _storage.Any(storage => !storage.IsInput)))
        {
            throw new InvalidOperationException("Template temporary storage requires a device.");
        }
    }

    /// <summary>Freezes analyzed graphics metadata, without compiling a native recording plan.</summary>
    /// <returns>A reusable definition with immutable symbols and recipes.</returns>
    internal GraphicsPipelineTemplate Compile()
    {
        EnsureBuilding();
        GraphicsTemplatePass.Declaration[] passes = _passes.Select(pass => pass.Snapshot()).ToArray();
        int[] degrees = passes.Select(pass => pass.Dependencies.Length).ToArray();
        List<int>[] followers = passes.Select(_ => new List<int>()).ToArray();
        var ready = new Queue<int>();
        for (int index = 0; index < passes.Length; index++)
        {
            foreach (int dependency in passes[index].Dependencies)
            {
                followers[dependency].Add(index);
            }

            if (degrees[index] == 0)
            {
                ready.Enqueue(index);
            }
        }

        int visited = 0;
        while (ready.TryDequeue(out int index))
        {
            visited++;
            foreach (int follower in followers[index])
            {
                if (--degrees[follower] == 0)
                {
                    ready.Enqueue(follower);
                }
            }
        }

        if (visited != passes.Length)
        {
            throw new InvalidOperationException("Template dependencies contain a cycle.");
        }

        _compiled = true;
        return new(_textures.ToArray(), passes, _outputs.ToArray(), _exports.Values.ToArray(), _parameters.ToArray(), _storage.ToArray(), _storageExports.ToArray(), _storageOutputs?.ToArray());
    }

    /// <summary>Declares a typed per-invocation value, never retained in the reusable definition.</summary>
    /// <typeparam name="T">The exact input type.</typeparam>
    /// <returns>An immutable parameter identity.</returns>
    internal GraphicsTemplateParameter<T> Parameter<T>()
    {
        EnsureBuilding();
        if (_parameters.Count >= 4096)
        {
            throw new InvalidOperationException("Template parameter budget exceeded.");
        }

        var parameter = new GraphicsTemplateParameter<T>();
        _parameters.Add(parameter);
        return parameter;
    }

    /// <summary>Adds a recording stage composed from reusable typed preparation components.</summary>
    /// <typeparam name="TInput">The fresh invocation input type.</typeparam>
    /// <typeparam name="TPayload">The instance-owned recording payload.</typeparam>
    /// <param name="name">The immutable pass identity.</param>
    /// <param name="pipeline">The immutable preparation component definition.</param>
    /// <param name="input">The explicitly supplied per-invocation input.</param>
    /// <param name="record">The synchronous draw component.</param>
    /// <returns>The pass on which all fixed resource uses must be declared.</returns>
    internal GraphicsTemplatePass AddPass<TInput, TPayload>(string name, GraphicsPreparationPipeline<TInput, TPayload> pipeline, GraphicsTemplateParameter<TInput> input, Action<GraphicsTemplateContext, TPayload> record)
        where TPayload : class, IDisposable
    {
        EnsureBuilding();
        ArgumentNullException.ThrowIfNull(pipeline);
        ArgumentNullException.ThrowIfNull(input);
        if (!_parameters.Contains(input))
        {
            throw new ArgumentException("Input parameter belongs to another definition.", nameof(input));
        }

        return pipeline.IsAsynchronous
            ? AddPassAsync(name, (context, token) => pipeline.ExecuteAsync(context, context.Parameter(input), token), record)
            : AddPass(name, context => pipeline.ExecuteAsync(context, context.Parameter(input), default).GetAwaiter().GetResult(), record);
    }

    internal void CheckParameter(GraphicsTemplateParameter parameter)
    {
        EnsureBuilding();
        ArgumentNullException.ThrowIfNull(parameter);
        if (!_parameters.Contains(parameter))
        {
            throw new ArgumentException("Parameter belongs to another definition.", nameof(parameter));
        }
    }

    internal void ReserveUse()
    {
        EnsureBuilding();
        if (_uses >= 262144)
        {
            throw new InvalidOperationException("Template use budget exceeded.");
        }

        _uses++;
    }

    internal void ReserveDependency()
    {
        EnsureBuilding();
        if (_dependencies >= 262144)
        {
            throw new InvalidOperationException("Template dependency budget exceeded.");
        }

        _dependencies++;
    }

    internal void EnsureBuilding()
    {
        ObjectDisposedException.ThrowIf(_compiled, this);
        if (_typedFaulted || _specializing)
        {
            throw new InvalidOperationException("Template author is faulted or specialization is reentrant.");
        }
    }

    internal void Check(GraphicsTemplateTexture texture)
    {
        EnsureBuilding();
        ArgumentNullException.ThrowIfNull(texture);
        if (texture.Owner != this)
        {
            throw new ArgumentException("Texture belongs to another definition.", nameof(texture));
        }
    }

    internal void Check(GraphicsTemplateStorage storage)
    {
        EnsureBuilding();
        ArgumentNullException.ThrowIfNull(storage);
        if (storage.Owner != this)
        {
            throw new ArgumentException("Storage belongs to another definition.", nameof(storage));
        }
    }

    private GraphicsTemplateBuffer<T> Buffer<T>(BufferDesc<T> description, string name, bool input)
        where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(description);
        ValidateStorage(description.Count, name);
        GraphicsTemplateParameter<GraphicsPipelineBuffer<T>>? binding = input ? Parameter<GraphicsPipelineBuffer<T>>() : null;
        var symbol = new GraphicsTemplateBuffer<T>(this, _storage.Count, description, name, binding);
        _storage.Add(symbol);
        return symbol;
    }

    private void ValidateStorage(ulong count, string name)
    {
        EnsureBuilding();
        ArgumentOutOfRangeException.ThrowIfZero(count);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (name.Length > 256 || _storage.Count + _textures.Count >= 65536)
        {
            throw new ArgumentException("Storage name or resource budget exceeded.", nameof(name));
        }
    }

    private GraphicsTemplateTexture Texture(TextureDesc description, string name, bool input)
    {
        EnsureBuilding();
        ArgumentNullException.ThrowIfNull(description);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (name.Length > 256)
        {
            throw new ArgumentException("Names must fit 256 characters.", nameof(name));
        }

        if (description.Width == 0 || description.Height == 0 || description.MipLevels == 0 || description.ArrayLayers == 0)
        {
            throw new ArgumentException("Texture dimensions must be positive.", nameof(description));
        }

        if (_textures.Count + _storage.Count >= 65536)
        {
            throw new InvalidOperationException("Template texture declarations exceed the 65536 symbol budget.");
        }

        var texture = new GraphicsTemplateTexture(this, _textures.Count, description, name, input);
        _textures.Add(texture);
        return texture;
    }

    private GraphicsTemplatePass Add(string name, Action<GraphicsTemplateContext> record, Func<GraphicsTemplatePreparationContext, IDisposable>? prepare, Func<GraphicsTemplatePreparationContext, CancellationToken, ValueTask<IDisposable>>? prepareAsync = null)
    {
        EnsureBuilding();
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (name.Length > 256)
        {
            throw new ArgumentException("Names must fit 256 characters.", nameof(name));
        }

        ArgumentNullException.ThrowIfNull(record);
        if (_passes.Count >= 4096)
        {
            throw new InvalidOperationException("Template pass declarations exceed the 4096 stage budget.");
        }

        var pass = new GraphicsTemplatePass(this, _passes.Count, name, record, prepare, prepareAsync);
        _passes.Add(pass);
        return pass;
    }

    internal sealed record TextureExport(GraphicsTemplateTexture Texture, TextureState State, BarrierScope Scope);
}
