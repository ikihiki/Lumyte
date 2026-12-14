using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Pipelines;

/// <summary>Declares fixed texture accesses and dependencies for a reusable recording stage.</summary>
internal sealed class GraphicsTemplatePass
{
    private GraphicsDeclarationList<TextureUse> _uses;
    private GraphicsDeclarationList<int> _dependencies;
    private uint[]? _dependencyBits;
    private GraphicsDeclarationList<SamplerDesc> _samplers;
    private GraphicsDeclarationList<StorageUse> _storageUses;

    internal GraphicsTemplatePass(GraphicsPipelineTemplateBuilder owner, int index, string name, Action<GraphicsTemplateContext> record, Func<GraphicsTemplatePreparationContext, IDisposable>? prepare, Func<GraphicsTemplatePreparationContext, CancellationToken, ValueTask<IDisposable>>? prepareAsync = null)
    {
        Owner = owner;
        Index = index;
        Name = name;
        Record = record;
        Prepare = prepare;
        PrepareAsync = prepareAsync;
    }

    /// <summary>Gets the immutable diagnostic identity.</summary>
    public string Name { get; }

    internal GraphicsPipelineTemplateBuilder Owner { get; }

    internal int Index { get; }

    internal Action<GraphicsTemplateContext> Record { get; }

    internal Func<GraphicsTemplatePreparationContext, IDisposable>? Prepare { get; }

    internal Func<GraphicsTemplatePreparationContext, CancellationToken, ValueTask<IDisposable>>? PrepareAsync { get; }

    internal GraphicsTemplatePass? DataDependency { get; set; }

    internal bool ProducesReferences { get; set; }

    internal bool CpuOnly { get; set; }

    internal bool AfterShaderReferences { get; private set; }

    internal bool HasSideEffects { get; private set; }

    /// <summary>Declares the exact whole-image state and accesses.</summary>
    /// <param name="texture">A symbol from this definition.</param>
    /// <param name="state">The required state.</param>
    /// <param name="scope">The required accesses.</param>
    /// <param name="discard">Whether all contents are overwritten.</param>
    /// <returns>This declaration.</returns>
    public GraphicsTemplatePass UseTexture(GraphicsTemplateTexture texture, TextureState state, BarrierScope scope, bool discard = false)
    {
        Owner.Check(texture);
        if (_uses.Any(use => use.Texture == texture))
        {
            throw new ArgumentException("Combine accesses for one texture.", nameof(texture));
        }

        GraphicsPipelineValidation.TexturePass(texture.Description, state, scope, discard);
        Owner.ReserveUse();
        _uses.Add(new(texture, state, scope, discard));
        return this;
    }

    /// <summary>Declares an exact sampled view with allocation-wide hazards.</summary>
    /// <param name="texture">The immutable image symbol.</param>
    /// <param name="view">The immutable view recipe.</param>
    /// <param name="scope">The shader-read stages and accesses.</param>
    /// <returns>This declaration.</returns>
    public GraphicsTemplatePass UseTextureView(GraphicsTemplateTexture texture, TextureViewDesc view, BarrierScope scope)
    {
        Owner.Check(texture);
        ArgumentNullException.ThrowIfNull(view);
        if (_uses.Any(use => use.Texture == texture && use.State != TextureState.Sampled))
        {
            throw new ArgumentException("Exact sampled views require one Sampled state per pass.", nameof(texture));
        }

        GraphicsPipelineValidation.TextureViewPass(texture.Description, scope);
        Owner.ReserveUse();
        _uses.Add(new(texture, TextureState.Sampled, scope, false, view with { }));
        return this;
    }

    /// <summary>Declares a typed raw buffer range and its exact stage/access scope.</summary>
    /// <typeparam name="T">The unmanaged element.</typeparam>
    /// <param name="buffer">The definition symbol.</param>
    /// <param name="scope">The exact accesses.</param>
    /// <param name="offset">The element offset.</param>
    /// <param name="count">The element count, or the remainder.</param>
    /// <param name="discard">Whether all storage is overwritten.</param>
    /// <returns>This declaration.</returns>
    public GraphicsTemplatePass UseBuffer<T>(GraphicsTemplateBuffer<T> buffer, BarrierScope scope, ulong offset = 0, ulong? count = null, bool discard = false)
        where T : unmanaged => UseStorage(buffer, scope, offset, count, discard);

    /// <summary>Declares typed shader data with its generated transitive binding metadata.</summary>
    /// <typeparam name="T">The generated argument type.</typeparam>
    /// <param name="buffer">The definition symbol.</param>
    /// <param name="scope">The exact accesses.</param>
    /// <param name="offset">The logical element offset.</param>
    /// <param name="count">The logical count, or the remainder.</param>
    /// <param name="discard">Whether all logical contents are overwritten.</param>
    /// <returns>This declaration.</returns>
    public GraphicsTemplatePass UseShaderDataBuffer<T>(GraphicsTemplateShaderDataBuffer<T> buffer, BarrierScope scope, ulong offset = 0, ulong? count = null, bool discard = false)
        where T : struct, IShaderArguments => UseStorage(buffer, scope, offset, count, discard);

    /// <summary>Declares a sampler descriptor, allocated separately for each live invocation.</summary>
    /// <param name="description">The immutable sampler recipe.</param>
    /// <returns>This declaration.</returns>
    public GraphicsTemplatePass UseSampler(SamplerDesc description)
    {
        Owner.EnsureBuilding();
        ArgumentNullException.ThrowIfNull(description);
        Owner.ReserveUse();
        _samplers.Add(description with { });
        return this;
    }

    /// <summary>Adds a fixed dependency on another declaration in this definition.</summary>
    /// <param name="pass">The preceding declaration.</param>
    /// <returns>This declaration.</returns>
    public GraphicsTemplatePass DependsOn(GraphicsTemplatePass pass)
    {
        Owner.EnsureBuilding();
        ArgumentNullException.ThrowIfNull(pass);
        if (pass.Owner != Owner || pass == this)
        {
            throw new ArgumentException("Dependency must belong to this definition and differ from this pass.", nameof(pass));
        }

        int word = pass.Index >> 5;
        uint mask = 1u << (pass.Index & 31);
        if (_dependencyBits is null)
        {
            for (int index = 0; index < _dependencies.Count; index++)
            {
                if (_dependencies[index] == pass.Index)
                {
                    return CompleteDependency(pass);
                }
            }

            Owner.ReserveDependency();
            if (_dependencies.Count < 4)
            {
                _dependencies.Add(pass.Index);
                return CompleteDependency(pass);
            }

            int words = word + 1;
            for (int index = 0; index < _dependencies.Count; index++)
            {
                words = Math.Max(words, (_dependencies[index] >> 5) + 1);
            }

            _dependencyBits = new uint[words];
            for (int index = 0; index < _dependencies.Count; index++)
            {
                int dependency = _dependencies[index];
                _dependencyBits[dependency >> 5] |= 1u << (dependency & 31);
            }
        }
        else
        {
            if (word < _dependencyBits.Length && (_dependencyBits[word] & mask) != 0)
            {
                return CompleteDependency(pass);
            }

            Owner.ReserveDependency();
        }

        if (word >= _dependencyBits.Length)
        {
            Array.Resize(ref _dependencyBits, word + 1);
        }

        _dependencyBits[word] |= mask;
        _dependencies.Add(pass.Index);

        return CompleteDependency(pass);
    }

    /// <summary>Schedules this preparation after fixed shader-reference materialization, still before all command recording.</summary>
    /// <returns>This immutable-after-compilation declaration.</returns>
    public GraphicsTemplatePass PrepareAfterShaderReferences()
    {
        Owner.EnsureBuilding();
        AfterShaderReferences = true;
        return this;
    }

    /// <summary>Retains this stage independently of resource outputs.</summary>
    /// <returns>This declaration.</returns>
    public GraphicsTemplatePass KeepAlive()
    {
        Owner.EnsureBuilding();
        HasSideEffects = true;
        return this;
    }

    internal void UseAttachmentView(GraphicsTemplateTexture texture, TextureViewDesc view, TextureState state, BarrierScope scope, bool discard)
    {
        if (state == TextureState.Sampled)
        {
            UseTextureView(texture, view, scope);
            return;
        }

        Owner.Check(texture);
        TextureViewDesc normalized = GraphicsViewRecipe.Normalize(texture.Description, view);
        GraphicsPipelineValidation.TexturePass(texture.Description, state, scope, discard);
        if (_uses.Any(use => ReferenceEquals(use.Texture, texture) && use.State != state))
        {
            throw new ArgumentException("One adapter pass requires one compatible texture state.");
        }

        Owner.ReserveUse();
        _uses.Add(new(texture, state, scope, discard, normalized, false));
    }

    internal void UseCombinedTexture(GraphicsTemplateTexture texture, TextureState state, BarrierScope scope, bool discard)
    {
        int index = _uses.FindIndex(use => ReferenceEquals(use.Texture, texture) && use.View is null);
        if (index < 0)
        {
            UseTexture(texture, state, scope, discard);
            _uses[_uses.Count - 1] = _uses[_uses.Count - 1] with { RegisterReference = false };
            return;
        }

        TextureUse existing = _uses[index];
        if (existing.State != state)
        {
            throw new ArgumentException("One stage cannot use one texture in incompatible states.");
        }

        Owner.ReserveUse();
        _uses[index] = existing with { Scope = new(existing.Scope.Stages | scope.Stages, existing.Scope.Access | scope.Access), Discard = existing.Discard && discard };
    }

    internal Declaration Snapshot() => new(this, _uses.ToArray(), _dependencies.ToArray(), _samplers.ToArray(), _storageUses.ToArray(), HasSideEffects, Record, Prepare, PrepareAsync, AfterShaderReferences, DataDependency?.Index, ProducesReferences, CpuOnly);

    internal GraphicsTemplatePass UseStorage(GraphicsTemplateStorage storage, BarrierScope scope, ulong offset, ulong? count, bool discard, bool registerReference = true)
    {
        Owner.Check(storage);
        if (offset > storage.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(offset));
        }

        ulong actual = count ?? storage.Count - offset;
        storage.ValidateUse(offset, actual, scope, discard);
        Owner.ReserveUse();
        _storageUses.Add(new(storage, offset, actual, scope, discard, registerReference));
        return this;
    }

    private GraphicsTemplatePass CompleteDependency(GraphicsTemplatePass dependency)
    {
        // Preparation cannot run in an earlier phase than any completion dependency.
        AfterShaderReferences |= dependency.AfterShaderReferences;
        return this;
    }

    internal sealed record StorageUse(GraphicsTemplateStorage Storage, ulong Offset, ulong Count, BarrierScope Scope, bool Discard, bool RegisterReference = true);

    internal sealed record TextureUse(GraphicsTemplateTexture Texture, TextureState State, BarrierScope Scope, bool Discard, TextureViewDesc? View = null, bool RegisterReference = true);

    internal sealed record Declaration(GraphicsTemplatePass Symbol, TextureUse[] Uses, int[] Dependencies, SamplerDesc[] Samplers, StorageUse[] StorageUses, bool KeepAlive, Action<GraphicsTemplateContext> Record, Func<GraphicsTemplatePreparationContext, IDisposable>? Prepare, Func<GraphicsTemplatePreparationContext, CancellationToken, ValueTask<IDisposable>>? PrepareAsync, bool AfterShaderReferences, int? DataDependency = null, bool ProducesReferences = false, bool CpuOnly = false);
}
