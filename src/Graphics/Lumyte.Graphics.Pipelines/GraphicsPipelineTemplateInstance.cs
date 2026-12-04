using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Pipelines;

/// <summary>Maps one admitted reusable definition to fresh resources, passes and preparation ownership.</summary>
public sealed class GraphicsPipelineTemplateInstance : IGraphicsPipelinePreparation
{
    private readonly GraphicsPipelineTemplate _template;
    private readonly GraphicsPipelineTexture[] _textures;
    private readonly Dictionary<GraphicsTemplateParameter, object?> _arguments;
    private readonly IReadOnlyDictionary<GraphicsTemplateTexture, GraphicsPipelineTexture> _inputs;
    private readonly GraphicsPipelinePass[] _passes;
    private readonly Dictionary<int, IDisposable> _payloads = [];
    private readonly List<IDisposable> _owned = [];
    private readonly GraphicsPipelineResource[] _storage;
    private bool _closing;
    private bool _disposed;
    private bool _prepared;

    internal GraphicsPipelineTemplateInstance(GraphicsPipelineTemplate template, GraphicsPipelineBuilder builder, IReadOnlyDictionary<GraphicsTemplateTexture, GraphicsPipelineTexture> inputs, GraphicsTemplateArguments? arguments)
    {
        _template = template;
        Device = builder.Device;
        _arguments = (arguments ?? new GraphicsTemplateArguments()).Snapshot(template.Parameters);
        _storage = new GraphicsPipelineResource[template.Storage.Length];
        foreach (GraphicsTemplateStorage storage in template.Storage)
        {
            storage.ValidateInput(builder, _arguments);
        }

        builder.EnsureBuilding();
        ArgumentNullException.ThrowIfNull(inputs);
        if (inputs.Count != template.Textures.Count(texture => texture.IsInput))
        {
            throw new ArgumentException("Every input must be bound exactly once.", nameof(inputs));
        }

        foreach ((GraphicsTemplateTexture symbol, GraphicsPipelineTexture bound) in inputs)
        {
            if (!template.Textures.Contains(symbol) || !symbol.IsInput)
            {
                throw new ArgumentException("Unknown template input.", nameof(inputs));
            }

            builder.CheckResource(bound);
            if (bound.Description != symbol.Description)
            {
                throw new ArgumentException("Texture binding does not match its static descriptor contract.", nameof(inputs));
            }
        }

        if (builder.Device is null && ((template.Textures.Any(texture => !texture.IsInput) || template.Storage.Any(storage => !storage.IsInput)) || template.Passes.Any(pass => pass.Samplers.Length != 0 || pass.Uses.Any(use => use.State == TextureState.Sampled))))
        {
            throw new InvalidOperationException("Temporary template resources require a device.");
        }

        foreach (GraphicsTemplatePass.Declaration declaration in template.Passes)
        {
            foreach (IGrouping<GraphicsPipelineTexture, GraphicsTemplatePass.TextureUse> group in declaration.Uses.Where(use => use.Texture.IsInput).GroupBy(use => inputs[use.Texture]))
            {
                if (group.Any(use => use.State != group.First().State))
                {
                    throw new ArgumentException("Aliased input symbols require one compatible state per pass.", nameof(inputs));
                }
            }
        }

        if (template.Exports.Any(export => export.State == TextureState.Present && inputs[export.Texture].IsTransient))
        {
            throw new ArgumentException("Present requires a borrowed native texture input.", nameof(inputs));
        }

        _inputs = new Dictionary<GraphicsTemplateTexture, GraphicsPipelineTexture>(inputs);
        _textures = new GraphicsPipelineTexture[template.Textures.Length];
        _passes = new GraphicsPipelinePass[template.Passes.Length];
    }

    internal IGraphicDevice? Device { get; }

    /// <summary>Resolves a result symbol; repeated projections share the same inserted handle.</summary>
    /// <param name="texture">The definition-local symbol.</param>
    /// <returns>This insertion's graph-local handle.</returns>
    public GraphicsPipelineTexture Texture(GraphicsTemplateTexture texture)
    {
        ArgumentNullException.ThrowIfNull(texture);
        if (texture.Index >= _template.Textures.Length || !ReferenceEquals(_template.Textures[texture.Index], texture))
        {
            throw new ArgumentException("Texture belongs to another definition.", nameof(texture));
        }

        return _textures[texture.Index];
    }

    /// <summary>Resolves this insertion's typed buffer identity.</summary>
    /// <typeparam name="T">The unmanaged element type.</typeparam>
    /// <param name="buffer">The definition symbol.</param>
    /// <returns>The fresh or explicitly bound live handle.</returns>
    public GraphicsPipelineBuffer<T> Buffer<T>(GraphicsTemplateBuffer<T> buffer)
        where T : unmanaged => (GraphicsPipelineBuffer<T>)Storage(buffer);

    /// <summary>Resolves this insertion's typed shader data identity.</summary>
    /// <typeparam name="T">The generated argument type.</typeparam>
    /// <param name="buffer">The definition symbol.</param>
    /// <returns>The live shader data handle retaining transfer metadata.</returns>
    public GraphicsPipelineShaderDataBuffer<T> ShaderDataBuffer<T>(GraphicsTemplateShaderDataBuffer<T> buffer)
        where T : struct, IShaderArguments => (GraphicsPipelineShaderDataBuffer<T>)Storage(buffer);

    /// <inheritdoc/>
    public void Validate() => ObjectDisposedException.ThrowIf(_closing || _disposed, this);

    /// <inheritdoc/>
    public void Prepare(GraphicsPipelinePreparationContext context)
    {
        Validate();
        if (_prepared)
        {
            throw new InvalidOperationException("An instance prepares only once.");
        }

        _prepared = true;
        foreach (GraphicsTemplatePass.Declaration declaration in _template.Passes)
        {
            int index = declaration.Symbol.Index;
            if (declaration.Prepare is { } prepare && context.LivePasses.Contains(_passes[index]))
            {
                var preparation = new GraphicsTemplatePreparationContext(this, _passes[index], context);
                try
                {
                    IDisposable payload = prepare(preparation) ?? throw new InvalidOperationException("Preparation returned no payload.");
                    Own(payload);
                    _payloads.Add(index, payload);
                }
                finally
                {
                    preparation.Close();
                }
            }
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _closing = true;
        while (_owned.Count != 0)
        {
            _owned[^1].Dispose();
            _owned.RemoveAt(_owned.Count - 1);
        }

        _payloads.Clear();
        _disposed = true;
    }

    internal void Expand(GraphicsPipelineBuilder builder)
    {
        GraphicsPipelineTemplate template = _template;
        for (int index = 0; index < template.Textures.Length; index++)
        {
            GraphicsTemplateTexture texture = template.Textures[index];
            _textures[index] = texture.IsInput ? _inputs[texture] : builder.CreateTexture(texture.Description, texture.Name);
        }

        foreach (GraphicsTemplateStorage storage in template.Storage)
        {
            _storage[storage.Index] = storage.Instantiate(builder, _arguments);
        }

        foreach (GraphicsTemplatePass.Declaration declaration in template.Passes)
        {
            int index = declaration.Symbol.Index;
            GraphicsPipelinePass pass = builder.AddPass(declaration.Symbol.Name, context => declaration.Record(new(this, index, context)));
            _passes[index] = pass;
            foreach (IGrouping<GraphicsPipelineTexture, GraphicsTemplatePass.TextureUse> group in declaration.Uses.GroupBy(use => Texture(use.Texture)))
            {
                GraphicsTemplatePass.TextureUse first = group.First();
                if (group.Any(use => use.State != first.State))
                {
                    throw new ArgumentException("Aliased input symbols require one compatible state per pass.", "inputs");
                }

                var scope = new BarrierScope(group.Aggregate(PipelineStage.None, (stages, use) => stages | use.Scope.Stages), group.Aggregate(ResourceAccess.None, (access, use) => access | use.Scope.Access));
                if (group.Any(use => use.View is null))
                {
                    pass.UseTexture(group.Key, first.State, scope, group.All(use => use.Discard));
                }

                foreach (TextureViewDesc view in group.Where(use => use.View is not null).Select(use => use.View!).Distinct())
                {
                    pass.UseTexture(group.Key, view, first.State, scope);
                }
            }

            foreach (GraphicsTemplatePass.StorageUse use in declaration.StorageUses)
            {
                use.Storage.Declare(pass, _storage[use.Storage.Index], use.Offset, use.Count, use.Scope, use.Discard);
            }

            foreach (SamplerDesc sampler in declaration.Samplers)
            {
                pass.UseSampler(sampler);
            }

            if (declaration.KeepAlive)
            {
                pass.KeepAlive();
            }
        }

        foreach (GraphicsTemplatePass.Declaration declaration in template.Passes)
        {
            foreach (int dependency in declaration.Dependencies)
            {
                _passes[declaration.Symbol.Index].DependsOn(_passes[dependency]);
            }
        }

        foreach (GraphicsPipelineTemplateBuilder.TextureExport export in template.Exports)
        {
            builder.ExportTexture(Texture(export.Texture), export.State, export.Scope);
        }

        foreach ((GraphicsTemplateStorage storage, BarrierScope scope) in template.StorageExports)
        {
            storage.Export(builder, _storage[storage.Index], scope);
        }

        if (template.Passes.Any(pass => pass.Samplers.Length != 0 || pass.Uses.Any(use => use.State == TextureState.Sampled) || pass.StorageUses.Any(use => (use.Scope.Access & (ResourceAccess.ShaderRead | ResourceAccess.ShaderWrite)) != 0)))
        {
            PipelineShaderResourceOwner.Get(builder);
        }
    }

    internal void Own(IDisposable resource)
    {
        Validate();
        ArgumentNullException.ThrowIfNull(resource);
        if (!_owned.Any(existing => ReferenceEquals(existing, resource)))
        {
            _owned.Add(resource);
        }
    }

    internal T Parameter<T>(GraphicsTemplateParameter<T> parameter)
    {
        Validate();
        return _arguments.TryGetValue(parameter, out object? value) ? (T)value! : throw new ArgumentException("Parameter belongs to another definition.", nameof(parameter));
    }

    internal IDisposable Payload(int index) => !_disposed && _payloads.TryGetValue(index, out IDisposable? payload) ? payload : throw new InvalidOperationException("Payload is not prepared.");

    private GraphicsPipelineResource Storage(GraphicsTemplateStorage storage)
    {
        ArgumentNullException.ThrowIfNull(storage);
        if (storage.Index >= _template.Storage.Length || !ReferenceEquals(_template.Storage[storage.Index], storage))
        {
            throw new ArgumentException("Storage belongs to another definition.", nameof(storage));
        }

        return _storage[storage.Index];
    }
}
