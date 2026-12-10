using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Pipelines;

/// <summary>Maps one admitted reusable definition to fresh resources, passes and preparation ownership.</summary>
public sealed partial class GraphicsPipelineTemplateInstance : IGraphicsPipelinePhasedPreparation
{
    private readonly GraphicsPipelineTemplate _template;
    private readonly GraphicsPipelineTexture[] _textures;
    private readonly Dictionary<GraphicsTemplateParameter, object?> _arguments;
    private readonly IReadOnlyDictionary<GraphicsTemplateTexture, GraphicsPipelineTexture> _inputs;
    private readonly GraphicsPipelinePass[] _passes;
    private readonly Dictionary<int, IDisposable> _payloads = [];
    private readonly List<IDisposable> _owned = [];
    private readonly GraphicsPipelineResource[] _storage;
    private IReadOnlySet<GraphicsPipelinePass>? _compiledLivePasses;
    private bool _closing;
    private bool _disposed;
    private bool _prepared;
    private bool _referencesPrepared;
    private bool _running;
    private IGraphicsCommandBuffer? _commands;
    private bool _preparing;

    internal GraphicsPipelineTemplateInstance(GraphicsPipelineTemplate template, GraphicsPipelineBuilder builder, IReadOnlyDictionary<GraphicsTemplateTexture, GraphicsPipelineTexture> inputs, GraphicsTemplateArguments? arguments)
    {
        _template = template;
        Device = builder.Device;
        SessionOwned = builder.SessionOwned;
        SessionAssets = builder.SessionAssets;
        RendererStorage = builder.RendererStorage;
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

        if (builder.Device is null && ((template.Textures.Any(texture => !texture.IsInput) || template.Storage.Any(storage => !storage.IsInput)) || template.Passes.Any(pass => pass.Samplers.Length != 0 || pass.Uses.Any(use => use.RegisterReference && use.State == TextureState.Sampled))))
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

    /// <inheritdoc/>
    public bool RequiresAsyncPreparation => _template.Passes.Any(pass => pass.PrepareAsync is not null && (_compiledLivePasses is null || _compiledLivePasses.Contains(_passes[pass.Symbol.Index])));

    internal GraphicsSessionAssets? SessionAssets { get; }

    internal GraphicsRendererStorage? RendererStorage { get; }

    internal bool SessionOwned { get; }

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
        if (RequiresAsyncPreparation)
        {
            throw new InvalidOperationException("Use RecordAsync for asynchronous template preparation.");
        }

        PrepareAsync(context, default).GetAwaiter().GetResult();
    }

    /// <inheritdoc/>
    public ValueTask PrepareAsync(GraphicsPipelinePreparationContext context, CancellationToken cancellationToken) => PrepareCoreAsync(context, cancellationToken, false);

    /// <inheritdoc/>
    ValueTask IGraphicsPipelinePhasedPreparation.PrepareReferencesAsync(GraphicsPipelinePreparationContext context, CancellationToken cancellationToken) => PrepareCoreAsync(context, cancellationToken, true);

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_preparing || _running || (!SessionOwned && _commands is not null && _commands.State is not (CommandBufferState.Completed or CommandBufferState.Faulted or CommandBufferState.Disposed)))
        {
            throw new InvalidOperationException("Drain preparation and complete or discard commands before retiring an instance.");
        }

        _closing = true;
        while (_owned.Count != 0)
        {
            _owned[^1].Dispose();
            _owned.RemoveAt(_owned.Count - 1);
        }

        _payloads.Clear();
        _arguments.Clear();
        _disposed = true;
        _commands = null;
    }

    internal void Expand(GraphicsPipelineBuilder builder)
    {
        GraphicsPipelineTemplate template = _template;
        int occurrence = builder.SessionAssets is null ? 0 : builder.NextSessionInvocation();
        SessionSignature identity = default;
        if (builder.SessionAssets is not null)
        {
            using var signature = new SessionSignatureBuilder("template/v1");
            signature.Add(builder.DeclarationScope);
            signature.Add(template.Passes.Length);
            foreach (GraphicsTemplatePass.Declaration pass in template.Passes)
            {
                signature.Add(pass.Symbol.Name);
            }

            signature.Add(template.Parameters.Length);
            foreach (GraphicsTemplateParameter parameter in template.Parameters)
            {
                signature.AddReference(parameter.GetType());
            }

            signature.Add(template.Storage.Length);
            foreach (GraphicsTemplateStorage storage in template.Storage)
            {
                signature.AddReference(storage.GetType());
                signature.Add(storage.Name);
                signature.Add(storage.Count);
                signature.Add(storage.IsInput);
            }

            signature.Add(template.Textures.Length);
            foreach (GraphicsTemplateTexture texture in template.Textures)
            {
                signature.Add(texture.Name);
                signature.Add(texture.Description);
                signature.Add(texture.IsInput);
            }

            identity = signature.Finish();
        }

        for (int index = 0; index < template.Textures.Length; index++)
        {
            GraphicsTemplateTexture texture = template.Textures[index];
            _textures[index] = texture.IsInput ? _inputs[texture] : builder.CreateTexture(texture.Description, texture.Name);
            if (!texture.IsInput)
            {
                if (builder.SessionAssets is not null)
                {
                    using var signature = new SessionSignatureBuilder("template-texture/v1");
                    signature.Add(identity);
                    signature.Add(occurrence);
                    signature.Add(index);
                    _textures[index].SessionDeclaration = signature.Finish();
                }
            }
        }

        foreach (GraphicsTemplateStorage storage in template.Storage)
        {
            _storage[storage.Index] = storage.Instantiate(builder, _arguments);
            if (!storage.IsInput)
            {
                if (builder.SessionAssets is not null)
                {
                    using var signature = new SessionSignatureBuilder("template-storage/v1");
                    signature.Add(identity);
                    signature.Add(occurrence);
                    signature.Add(storage.Index);
                    _storage[storage.Index].SessionDeclaration = signature.Finish();
                }
            }
        }

        foreach (GraphicsTemplatePass.Declaration declaration in template.Passes)
        {
            int index = declaration.Symbol.Index;
            GraphicsPipelinePass pass = builder.AddPass(declaration.Symbol.Name, context => declaration.Record(new(this, index, context)));
            pass.InvocationIdentity = this;
            pass.ProducesReferences = declaration.ProducesReferences;
            pass.CpuOnly = declaration.CpuOnly;
            _passes[index] = pass;
            foreach (IGrouping<GraphicsPipelineTexture, GraphicsTemplatePass.TextureUse> group in declaration.Uses.GroupBy(use => Texture(use.Texture)))
            {
                GraphicsTemplatePass.TextureUse first = group.First();
                if (group.Any(use => use.State != first.State))
                {
                    throw new ArgumentException("Aliased input symbols require one compatible state per pass.", "inputs");
                }

                var scope = new BarrierScope(group.Aggregate(PipelineStage.None, (stages, use) => stages | use.Scope.Stages), group.Aggregate(ResourceAccess.None, (access, use) => access | use.Scope.Access));
                if (group.Any(use => use.View is null || use.State != TextureState.Sampled))
                {
                    if (group.Any(use => use.View is null && use.RegisterReference))
                    {
                        pass.UseTexture(group.Key, first.State, scope, group.All(use => use.Discard));
                    }
                    else
                    {
                        pass.UseTextureAccess(group.Key, first.State, scope, group.All(use => use.Discard));
                    }
                }

                foreach (TextureViewDesc view in group.Where(use => use.View is not null && use.State == TextureState.Sampled).Select(use => use.View!).Distinct())
                {
                    pass.UseTexture(group.Key, view, first.State, scope);
                }
            }

            foreach (GraphicsTemplatePass.StorageUse use in declaration.StorageUses)
            {
                use.Storage.Declare(pass, _storage[use.Storage.Index], use.Offset, use.Count, use.Scope, use.Discard, use.RegisterReference);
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
            if (declaration.DataDependency is { } dataDependency)
            {
                _passes[declaration.Symbol.Index].DataDependency = _passes[dataDependency];
            }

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

        if (template.Passes.Any(pass => pass.Samplers.Length != 0 || pass.Uses.Any(use => use.RegisterReference && use.State == TextureState.Sampled) || pass.StorageUses.Any(use => use.RegisterReference && (use.Scope.Access & (ResourceAccess.ShaderRead | ResourceAccess.ShaderWrite)) != 0)))
        {
            PipelineShaderResourceOwner.Get(builder);
        }
    }

    internal void EnterRun(IGraphicsCommandBuffer commands)
    {
        Validate();
        if (_running)
        {
            throw new InvalidOperationException("An instance cannot enter two execution runs.");
        }

        _commands = commands;
        _running = true;
    }

    internal void ExitRun() => _running = false;

    internal GraphicsPipelinePass Pass(GraphicsTemplatePass symbol)
    {
        Validate();
        ArgumentNullException.ThrowIfNull(symbol);
        if ((uint)symbol.Index >= (uint)_template.Passes.Length || !ReferenceEquals(_template.Passes[symbol.Index].Symbol, symbol))
        {
            throw new ArgumentException("Pass belongs to another definition.", nameof(symbol));
        }

        return _passes[symbol.Index];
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

    internal GraphicsTemplatePass.Declaration Declaration(int index) => _template.Passes[index];

    internal IDisposable Payload(int index) => !_disposed && _payloads.TryGetValue(index, out IDisposable? payload) ? payload : throw new InvalidOperationException("Payload is not prepared.");

    internal GraphicsPipelineResource Storage(GraphicsTemplateStorage storage)
    {
        ArgumentNullException.ThrowIfNull(storage);
        if (storage.Index >= _template.Storage.Length || !ReferenceEquals(_template.Storage[storage.Index], storage))
        {
            throw new ArgumentException("Storage belongs to another definition.", nameof(storage));
        }

        return _storage[storage.Index];
    }

    private ValueTask PrepareCoreAsync(GraphicsPipelinePreparationContext context, CancellationToken cancellationToken, bool references)
    {
        Validate();
        if (references ? _referencesPrepared || !_prepared : _prepared)
        {
            throw new InvalidOperationException("Preparation phases execute once, in native/reference order.");
        }

        if (references)
        {
            _referencesPrepared = true;
        }
        else
        {
            _prepared = true;
        }

        _preparing = true;
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _ = CompleteAsync();
        return new(completion.Task);

        async Task CompleteAsync()
        {
            Task<IDisposable>? work = null;
            Exception? failure = null;
            bool canceled = false;
            try
            {
                foreach (GraphicsTemplatePass.Declaration declaration in _template.Passes)
                {
                    int index = declaration.Symbol.Index;
                    if (declaration.AfterShaderReferences == references && (declaration.Prepare is not null || declaration.PrepareAsync is not null) && context.LivePasses.Contains(_passes[index]))
                    {
                        if (cancellationToken.IsCancellationRequested)
                        {
                            canceled = true;
                            throw new OperationCanceledException(cancellationToken);
                        }

                        var preparation = new GraphicsTemplatePreparationContext(this, _passes[index], context);
                        try
                        {
                            IDisposable payload;
                            if (declaration.PrepareAsync is { } prepareAsync)
                            {
                                work = prepareAsync(preparation, cancellationToken).AsTask();
                                payload = await work.ConfigureAwait(false);
                                work = null;
                            }
                            else
                            {
                                payload = declaration.Prepare!(preparation);
                            }

                            Own(payload ?? throw new InvalidOperationException("Preparation returned no payload."));
                            _payloads.Add(index, payload);
                            if (cancellationToken.IsCancellationRequested)
                            {
                                canceled = true;
                                throw new OperationCanceledException(cancellationToken);
                            }
                        }
                        finally
                        {
                            preparation.Close();
                        }
                    }
                }
            }
            catch (Exception error)
            {
                failure = error;
                canceled |= work?.IsCanceled == true;
            }
            finally
            {
                _preparing = false;
            }

            if (failure is null)
            {
                completion.TrySetResult();
            }
            else if (canceled)
            {
                completion.TrySetCanceled(cancellationToken.IsCancellationRequested ? cancellationToken : new CancellationToken(true));
            }
            else
            {
                completion.TrySetException(failure);
            }
        }
    }
}
