using System.Diagnostics;
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Pipelines;

/// <summary>Owns temporary allocations and an immutable one-shot recording plan.</summary>
/// <remarks>ExecuteAsync owns commands through GPU completion; DisposeAsync retries uncertain retirement without blocking synchronous disposal.</remarks>
public sealed partial class CompiledGraphicsPipeline : IDisposable, IAsyncDisposable
{
    private readonly GraphicsPipelineBuilder _owner;
    private readonly PipelineShaderResourceOwner? _shaderResourceOwner;
    private readonly Guid _profileRunId;
    private readonly long _profileFrameId;
    private readonly Dictionary<GraphicsPipelineResource, (TextureState State, BarrierScope Scope)> _states = [];
    private readonly Dictionary<GraphicsPipelineResource, object> _allocations = [];
    private readonly HashSet<GraphicsPipelineResource> _outputs;
    private readonly List<IDisposable> _owned = [];
    private readonly List<IGraphicsTextureView> _views = [];
    private readonly Dictionary<(object? Invocation, GraphicsPipelineTexture Texture, TextureViewDesc Description), IGraphicsTextureView> _viewCache = [];
    private readonly List<CompiledPass> _passes = [];
    private readonly List<PlannedBarrier> _exports = [];
    private List<IGraphicsPipelineLifetime>? _lifetimes;
    private IGraphicsCommandBuffer? _commands;
    private GraphicsOwnedExecution? _execution;
    private bool _executing;
    private bool _gpuCompleted;
    private bool _recorded;
    private bool _recording;
    private bool _successful;
    private bool _disposed;

    internal CompiledGraphicsPipeline(GraphicsPipelineBuilder owner, GraphicsPipelinePass[] declared, IReadOnlyList<int> order, GraphicsPipelineResource[] resources, HashSet<GraphicsPipelineResource> outputs, GraphicsPipelineUse[] exports, HashSet<int>[] ordering, GraphicsPipelineRun run, GraphicsPipelineCaptureOptions? capture)
    {
        _owner = owner;
        _outputs = outputs;
        Run = run;
        _profileRunId = GraphicsPipelineProfiling.CurrentRunId;
        _profileFrameId = GraphicsPipelineProfiling.CurrentFrameId;
        GraphicsPipelinePass[] live = order.Select(index => declared[index]).ToArray();
        foreach (GraphicsPipelineResource resource in resources)
        {
            (TextureState State, BarrierScope Scope) initial = (resource.InitialState, resource.InitialScope);
            if (resource.IsTransient && resource.RendererStorage is { } data)
            {
                resource.OwnedAllocation = resource.RequestOwnedAllocation(data);
                if (resource.OwnedAllocation is { Reusing: true, State: { } retainedOwned } && !FirstUseIsHostWrite(live, resource))
                {
                    initial = retainedOwned;
                }
            }

            if (resource.IsTransient && resource is not GraphicsPipelineSampler && resource.SessionAssets is { } assets &&
                !FirstUseIsHostWrite(live, resource) && assets.TryGetState(owner.SessionResourceKey(resource), out (TextureState State, BarrierScope Scope) retained))
            {
                initial = retained;
            }

            _states.Add(resource, initial);
            if (resource.Allocation is object allocation)
            {
                _allocations.Add(resource, allocation);
            }
        }

        var initialized = resources.Where(resource => resource.InitiallyInitialized).ToHashSet();
        for (int index = 0; index < live.Length; index++)
        {
            GraphicsPipelinePass pass = live[index];
            var barriers = new List<PlannedBarrier>();
            GraphicsPipelineUse[] uses = pass.Uses.ToArray();
            foreach (GraphicsPipelineUse use in uses)
            {
                if (!pass.Executes(use))
                {
                    continue;
                }

                bool reads = (use.Scope.Access & ~GraphicsPipelineValidation.Writes) != 0;
                if (reads && !initialized.Contains(use.Resource))
                {
                    throw new InvalidOperationException($"Pass '{pass.Name}' reads uninitialized resource '{use.Resource.Name}'.");
                }

                if (GraphicsPipelineValidation.IsWrite(use.Scope))
                {
                    initialized.Add(use.Resource);
                }

                BarrierScope after = FollowingReaderScope(live, index, use, exports);
                PlanBarrier(use, after, barriers);
            }

            _passes.Add(new CompiledPass(pass, pass.Record, uses, barriers));
        }

        foreach (GraphicsPipelineUse export in exports)
        {
            if (!initialized.Contains(export.Resource))
            {
                throw new InvalidOperationException($"Export '{export.Resource.Name}' is uninitialized.");
            }

            PlanBarrier(export, export.Scope, _exports);
        }

        var execution = order.Select((declaredIndex, index) => (declaredIndex, index)).ToDictionary(item => item.declaredIndex, item => item.index);
        int dependencies = 0;
        foreach (int index in order)
        {
            foreach (int before in ordering[index])
            {
                if (execution.ContainsKey(before))
                {
                    dependencies++;
                }
            }
        }

        Statistics = new GraphicsPipelineStatistics(live.Length, declared.Length - live.Length, resources.Length, resources.Count(resource => resource.IsTransient), dependencies, _passes.Sum(pass => pass.Barriers.Count) + _exports.Count);
        if (capture is not null)
        {
            long estimatedBytes = EstimateSnapshotBytes(declared, resources, Statistics);
            if (estimatedBytes <= capture.MaxBytes)
            {
                Snapshot = CaptureSnapshot(declared, order, resources, ordering, execution, estimatedBytes);
            }
        }

        PassNames = Array.AsReadOnly(live.Select(pass => pass.Name).ToArray());
        CulledPassNames = Array.AsReadOnly(declared.Where((_, index) => !execution.ContainsKey(index)).Select(pass => pass.Name).ToArray());
        _shaderResourceOwner = owner.ShaderResourceOwner;
        if (_shaderResourceOwner is null && owner.Device is not null && _passes.Any(pass => pass.Uses.Any(use => (use.Bindings ?? []).Any(binding => binding.Register is not null))))
        {
            _shaderResourceOwner = new(owner);
            Retain(_shaderResourceOwner);
        }
    }

    /// <summary>Gets pass names in live execution order.</summary>
    public IReadOnlyList<string> PassNames { get; }

    /// <summary>Gets names of passes removed because their outputs were not needed.</summary>
    public IReadOnlyList<string> CulledPassNames { get; }

    /// <summary>Gets the identity shared by compilation, recording and failures.</summary>
    public GraphicsPipelineRun Run { get; }

    /// <summary>Gets counts computed without detailed diagnostic descriptions.</summary>
    public GraphicsPipelineStatistics Statistics { get; }

    /// <summary>Gets requested detached descriptions, or null when not requested or over the capture byte limit.</summary>
    public GraphicsPipelineSnapshot? Snapshot { get; }

    internal List<string> ExecutionStages { get; } = [];

    /// <summary>Gets the planned final texture state without querying the GPU.</summary>
    /// <param name="texture">A handle present at compilation.</param>
    /// <returns>The state after successful execution.</returns>
    public TextureState GetFinalTextureState(GraphicsPipelineTexture texture)
    {
        CheckResource(texture);
        return _states[texture].State;
    }

    /// <summary>Gets the planned final scope, including explicit exports.</summary>
    /// <param name="resource">A handle present at compilation.</param>
    /// <returns>The scope for synchronization after successful execution.</returns>
    public BarrierScope GetFinalScope(GraphicsPipelineResource resource)
    {
        CheckResource(resource);
        return _states[resource].Scope;
    }

    /// <summary>Gets a retained texture output after successful GPU completion through ExecuteAsync.</summary>
    /// <param name="texture">The explicitly marked or exported output.</param>
    /// <returns>The allocation, valid until its owner is disposed; ExecuteAsync has confirmed GPU completion.</returns>
    public IGraphicsTexture GetTexture(GraphicsPipelineTexture texture) => (IGraphicsTexture)GetOutput(texture);

    /// <summary>Gets a retained typed buffer output after successful GPU completion through ExecuteAsync.</summary>
    /// <typeparam name="T">The unmanaged element type.</typeparam>
    /// <param name="buffer">The explicitly marked or exported output.</param>
    /// <returns>The allocation, valid until its owner is disposed.</returns>
    public IGraphicsBuffer<T> GetBuffer<T>(GraphicsPipelineBuffer<T> buffer)
        where T : unmanaged => (IGraphicsBuffer<T>)GetOutput(buffer);

    /// <summary>Gets a retained imported shader data output after successful GPU completion through ExecuteAsync.</summary>
    /// <typeparam name="T">The application shader data structure.</typeparam>
    /// <param name="buffer">The explicitly marked or exported output.</param>
    /// <returns>The caller-owned allocation.</returns>
    public IGraphicsShaderDataBuffer<T> GetShaderDataBuffer<T>(GraphicsPipelineShaderDataBuffer<T> buffer)
        where T : struct, IShaderArguments => (IGraphicsShaderDataBuffer<T>)GetOutput(buffer);

    /// <summary>Transfers external ownership to this unused plan until safe disposal.</summary>
    /// <param name="lifetime">The ownership validated before recording and released after plan allocations.</param>
    public void Retain(IGraphicsPipelineLifetime lifetime)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_recorded)
        {
            throw new InvalidOperationException("Retain external ownership before recording.");
        }

        lifetime.Validate();
        (_lifetimes ??= []).Add(lifetime);
    }

    /// <summary>Executes this one-shot plan and awaits successful GPU completion with internally owned commands.</summary>
    /// <param name="cancellationToken">Cancels before submission, or is propagated after submitted work has drained.</param>
    /// <returns>Completion of GPU work and owned handle cleanup.</returns>
    public ValueTask ExecuteAsync(CancellationToken cancellationToken = default) => ExecuteCoreAsync(null, cancellationToken);

    /// <summary>Drains uncertain submitted work before retrying owned cleanup; never disposes the borrowed device.</summary>
    /// <returns>The asynchronous retirement.</returns>
    public async ValueTask DisposeAsync()
    {
        if (_executing)
        {
            throw new InvalidOperationException("Await execution before disposal.");
        }

        await DrainExecutionAsync().ConfigureAwait(false);
        Dispose();
    }

    /// <summary>Disposes owned views and temporary allocations without waiting or disposing imports.</summary>
    /// <exception cref="InvalidOperationException">The recording has not completed or been discarded.</exception>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        if (_recording || _executing)
        {
            throw new InvalidOperationException("Await recording completion before retiring its resources.");
        }

        if (!_owner.SessionOwned && _commands is not null && _commands.State is not (CommandBufferState.Completed or CommandBufferState.Faulted or CommandBufferState.Disposed))
        {
            throw new InvalidOperationException("Complete GPU work or discard the command buffer before disposing its graph resources.");
        }

        _execution?.Dispose();

        using GraphicsPipelineProfiling.ProfileScope? profile = GraphicsPipelineProfiling.Log.Begin(7, Run, _profileRunId, _profileFrameId, operation: 3);
        profile?.Add(10, 0);
        profile?.Add(11, 0);
        profile?.Add(12, 0);
        try
        {
            while (_views.Count > 0)
            {
                _views[^1].Dispose();
                _views.RemoveAt(_views.Count - 1);
                profile?.Add(10, 1);
            }

            while (_owned.Count > 0)
            {
                _owned[^1].Dispose();
                _owned.RemoveAt(_owned.Count - 1);
                profile?.Add(11, 1);
            }

            if (_lifetimes is { } lifetimes)
            {
                while (lifetimes.Count != 0)
                {
                    lifetimes[^1].Dispose();
                    lifetimes.RemoveAt(lifetimes.Count - 1);
                    profile?.Add(12, 1);
                }
            }

            _allocations.Clear();
            _viewCache.Clear();
            _disposed = true;
            profile?.Complete();
        }
        catch (Exception exception)
        {
            profile?.Fail(exception);
            throw;
        }
        finally
        {
            profile?.Dispose();
            if (profile is not null)
            {
                GraphicsPipelineProfiling.Log.GraphOperationResult(Run.RunId, profile.SpanId, 3, profile.Outcome);
            }
        }
    }

    /// <summary>Allocates live temporary resources and records barriers and callbacks once.</summary>
    /// <param name="commands">A same-device recording command buffer outside any active encoder.</param>
    /// <remarks>Does not finish, submit or wait. On failure discard commands before disposing this plan.</remarks>
    internal void Record(IGraphicsCommandBuffer commands)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_lifetimes?.OfType<IGraphicsPipelineAsyncPreparation>().Any(lifetime => lifetime.RequiresAsyncPreparation) == true)
        {
            throw new InvalidOperationException("Use RecordAsync for asynchronous preparation.");
        }

        RecordCoreAsync(commands, false, default).GetAwaiter().GetResult();
    }

    /// <summary>Awaits live preparation before recording any commands; topology is already fixed and culled.</summary>
    /// <param name="commands">A same-device recording command buffer outside any active encoder.</param>
    /// <param name="cancellationToken">Cancels preparation; discard commands before retirement on failure.</param>
    /// <returns>The one-shot preparation and recording operation.</returns>
    internal ValueTask RecordAsync(IGraphicsCommandBuffer commands, CancellationToken cancellationToken = default) => RecordCoreAsync(commands, true, cancellationToken);

    internal async ValueTask ExecuteCoreAsync(Action<IGraphicsCommandBuffer>? completed, CancellationToken token, string commandLabel = "graphics-session", GraphicsSubmissionAttempt? attempt = null)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        IGraphicDevice device = _owner.Device ?? throw new InvalidOperationException("Graphics execution requires a bound device.");
        if (_recorded || _executing || _execution is not null)
        {
            throw new InvalidOperationException("A graphics plan executes once without overlapping calls.");
        }

        token.ThrowIfCancellationRequested();
        _executing = true;
        _execution = new(device, commandLabel, attempt);
        try
        {
            void Publish(IGraphicsCommandBuffer commands)
            {
                _gpuCompleted = true;
                completed?.Invoke(commands);
            }

            await _execution.ExecuteAsync(() => RecordCoreAsync(null, true, token, _execution, Publish), token).ConfigureAwait(false);
        }
        finally
        {
            _executing = false;
        }
    }

    internal ValueTask DrainExecutionAsync() => _execution?.DrainAsync() ?? ValueTask.CompletedTask;

    internal bool ContainsAllocation(object allocation) => _allocations.Values.Any(value => ReferenceEquals(value, allocation));

    internal object Resolve(GraphicsPipelineResource resource)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return _allocations[resource];
    }

    internal bool SessionWrote(GraphicsPipelineTexture resource) => _passes.Any(pass => pass.Uses.Any(use => pass.Identity.Executes(use) && ReferenceEquals(use.Resource, resource) && (use.Scope.Access & (ResourceAccess.CopyWrite | ResourceAccess.ShaderWrite | ResourceAccess.ColorWrite | ResourceAccess.DepthStencilWrite)) != 0));

    internal PipelineShaderResourceOwner? ShaderResourceOwner(GraphicsPipelinePass pass)
    {
        object? key = pass.RendererStorage is { RetainedMode: true } data ? data : pass.SessionScope;
        return key is not null && _owner.ScopedShaderOwners.TryGetValue(key, out PipelineShaderResourceOwner? owner) ? owner : _shaderResourceOwner;
    }

    internal IGraphicsTextureView CreateView(GraphicsPipelineTexture resource, TextureViewDesc? desc, object? invocation = null, bool sampled = false)
    {
        var texture = (IGraphicsTexture)Resolve(resource);
        desc ??= new();
        if (desc.BaseMipLevel >= texture.MipLevels || desc.BaseArrayLayer >= texture.ArrayLayers)
        {
            throw new ArgumentOutOfRangeException(nameof(desc));
        }

        TextureViewDesc normalized = desc with
        {
            MipLevelCount = desc.MipLevelCount ?? (texture.MipLevels - desc.BaseMipLevel),
            ArrayLayerCount = desc.ArrayLayerCount ?? (desc.Dimension == TextureViewDimension.D2 ? 1u : desc.Dimension == TextureViewDimension.Cube ? 6u : texture.ArrayLayers - desc.BaseArrayLayer),
        };
        if (sampled && invocation is GraphicsPipelineTemplateInstance { RendererStorage: { RetainedMode: true, RetainedView: { } retainedView } })
        {
            return retainedView(texture, normalized);
        }

        (object? Invocation, GraphicsPipelineTexture Texture, TextureViewDesc Description) key = (invocation, resource, normalized);
        if (_viewCache.TryGetValue(key, out IGraphicsTextureView? existing))
        {
            return existing;
        }

        if (_viewCache.Count >= GraphicsViewRecipe.MaximumViews)
        {
            throw new InvalidOperationException("Compiled plan exceeds the 4096 declared view budget.");
        }

        // Managed-image views share the allocation's owner, so another renderer never retains a child
        // view that prevents the producing owner from releasing its texture. Imported images remain borrowed.
        GraphicsSessionAssets? viewAssets = resource.RendererStorage is not null || invocation is GraphicsPipelineTemplateInstance { RendererStorage: not null } ? null : resource.IsTransient ? resource.SessionAssets : invocation is GraphicsPipelineTemplateInstance instance ? instance.SessionAssets : resource.SessionAssets;
        GraphicsRendererStorage? viewOwner = resource.RendererStorage ?? (invocation as GraphicsPipelineTemplateInstance)?.RendererStorage;
        if (viewOwner is not null)
        {
            _owned.Add(viewOwner.ReserveRecording());
        }

        IGraphicsTextureView view;
        if (viewAssets is { } assets)
        {
            using var signature = new SessionSignatureBuilder("view/v1");
            signature.AddReference(texture);
            signature.Add(normalized);
            view = assets.Acquire(signature.Finish(), 0, () => texture.CreateView(normalized));
        }
        else
        {
            view = texture.CreateView(normalized);
        }

        if (viewAssets is null)
        {
            _views.Add(view);
        }

        _viewCache.Add(key, view);
        return view;
    }

    internal void PublishSessionStates()
    {
        foreach (GraphicsPipelineResource resource in _allocations.Keys)
        {
            if (resource.OwnedAllocation is { } owned)
            {
                owned.Publish(_states[resource]);
            }

            if (resource.IsTransient && resource is not GraphicsPipelineSampler && resource.SessionAssets is { } assets)
            {
                assets.PublishState(_owner.SessionResourceKey(resource), _states[resource]);
            }
        }
    }

    private static bool FirstUseIsHostWrite(GraphicsPipelinePass[] passes, GraphicsPipelineResource resource)
    {
        foreach (GraphicsPipelinePass pass in passes)
        {
            IReadOnlyList<GraphicsPipelineUse> uses = pass.Uses;
            for (int index = 0; index < uses.Count; index++)
            {
                GraphicsPipelineUse use = uses[index];
                if (ReferenceEquals(use.Resource, resource) && pass.Executes(use))
                {
                    // Preparation already performs this write before command submission.
                    // Its current host write supersedes the previous GPU read scope.
                    return (use.Scope.Access & ResourceAccess.HostWrite) != 0;
                }
            }
        }

        return false;
    }

    private static BarrierScope FollowingReaderScope(IReadOnlyList<GraphicsPipelinePass> passes, int passIndex, GraphicsPipelineUse current, GraphicsPipelineUse[] exports)
    {
        BarrierScope result = current.Scope;
        if (GraphicsPipelineValidation.IsWrite(current.Scope))
        {
            return result;
        }

        for (int index = passIndex + 1; index < passes.Count; index++)
        {
            foreach (GraphicsPipelineUse use in passes[index].Uses)
            {
                if (!passes[index].Executes(use) || use.Resource != current.Resource)
                {
                    continue;
                }

                if (use.State != current.State || GraphicsPipelineValidation.IsWrite(use.Scope))
                {
                    return result;
                }

                result = new BarrierScope(result.Stages | use.Scope.Stages, result.Access | use.Scope.Access);
            }
        }

        foreach (GraphicsPipelineUse export in exports)
        {
            if (export.Resource == current.Resource && export.State == current.State && !GraphicsPipelineValidation.IsWrite(export.Scope))
            {
                result = new BarrierScope(result.Stages | export.Scope.Stages, result.Access | export.Scope.Access);
            }
        }

        return result;
    }

    private static long EstimateSnapshotBytes(GraphicsPipelinePass[] declared, GraphicsPipelineResource[] resources, GraphicsPipelineStatistics statistics)
    {
        // Includes object/array headers, references, wrappers, UTF-16 strings and alignment margin.
        // This is a conservative metadata budget, not an estimate of native allocation size.
        long bytes = 1024 + (96L * declared.Length) + (128L * resources.Length)
            + (32L * statistics.Dependencies) + (112L * statistics.Barriers);
        foreach (GraphicsPipelinePass pass in declared)
        {
            bytes += 2L * pass.Name.Length;
        }

        foreach (GraphicsPipelineResource resource in resources)
        {
            bytes += 2L * (resource.Name.Length + resource.Kind.Length);
        }

        return bytes;
    }

    private ValueTask RecordCoreAsync(IGraphicsCommandBuffer? commands, bool asynchronous, CancellationToken cancellationToken, GraphicsOwnedExecution? owned = null, Action<IGraphicsCommandBuffer>? completed = null)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _ = CompleteAsync();
        return new(completion.Task);

        async Task CompleteAsync()
        {
            Task? work = null;
            try
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                if (owned is null)
                {
                    ArgumentNullException.ThrowIfNull(commands);
                }

                if (_recorded || (commands is not null && commands.State != CommandBufferState.Recording))
                {
                    throw new InvalidOperationException("Plan must be unused and command buffer must be recording.");
                }

                if (_lifetimes is { } lifetimes)
                {
                    foreach (IGraphicsPipelineLifetime lifetime in lifetimes)
                    {
                        lifetime.Validate();
                    }
                }

                cancellationToken.ThrowIfCancellationRequested();
                _recorded = true;
                _commands = commands;
                IGraphicsPipelineObserver? observer = _owner.Observer is { IsEnabled: true } ? _owner.Observer : null;
                IDisposable? diagnostic = observer?.Begin(Run, "record");
                long started = observer is null ? 0 : Stopwatch.GetTimestamp();
                GraphicsPipelineProfiling.ProfileScope? profile = GraphicsPipelineProfiling.Log.Begin(5, Run, _profileRunId, _profileFrameId, operation: 2);
                profile?.Add(7, 0);
                profile?.Add(8, 0);
                profile?.Add(9, 0);
                int operationOutcome = 2;
                _recording = true;
                try
                {
                    void Recorded()
                    {
                        _successful = true;
                        profile?.Complete();
                        profile?.Dispose();
                        observer?.Recorded(Run, Stopwatch.GetElapsedTime(started).TotalMilliseconds);
                        diagnostic?.Dispose();
                        diagnostic = null;
                        operationOutcome = 0;
                    }

                    using var execution = new RecordingEnvironment(this, commands, asynchronous, cancellationToken, owned, completed, Recorded);
                    work = execution.ExecuteAsync().AsTask();
                    await work.ConfigureAwait(false);
                }
                catch (Exception exception)
                {
                    if (!_successful)
                    {
                        operationOutcome = work?.IsCanceled == true ? 1 : 2;
                        profile?.Fail(exception);
                        observer?.Failed(Run, "record", exception);
                    }

                    throw;
                }
                finally
                {
                    _recording = false;
                    diagnostic?.Dispose();
                    profile?.Dispose();
                    if (profile is not null)
                    {
                        GraphicsPipelineProfiling.Log.GraphOperationResult(Run.RunId, profile.SpanId, 2, operationOutcome);
                    }
                }

                completion.TrySetResult();
            }
            catch (OperationCanceledException error) when (work?.IsCanceled == true || (!_recorded && cancellationToken.IsCancellationRequested))
            {
                completion.TrySetCanceled(error.CancellationToken);
            }
            catch (Exception error)
            {
                completion.TrySetException(error);
            }
        }
    }

    private GraphicsPipelineSnapshot CaptureSnapshot(GraphicsPipelinePass[] declared, IReadOnlyList<int> order, GraphicsPipelineResource[] resources, HashSet<int>[] ordering, Dictionary<int, int> execution, long estimatedBytes)
    {
        var indexes = resources.Select((resource, index) => (resource, index)).ToDictionary(item => item.resource, item => item.index);
        int[] first = Enumerable.Repeat(-1, resources.Length).ToArray();
        int[] last = Enumerable.Repeat(-1, resources.Length).ToArray();
        var barriers = new GraphicsPipelineBarrierInfo[Statistics.Barriers];
        int barrierIndex = 0;
        for (int passIndex = 0; passIndex < _passes.Count; passIndex++)
        {
            CompiledPass pass = _passes[passIndex];
            foreach (GraphicsPipelineUse use in pass.Uses)
            {
                int resourceIndex = indexes[use.Resource];
                if (first[resourceIndex] == -1)
                {
                    first[resourceIndex] = passIndex;
                }

                last[resourceIndex] = passIndex;
            }

            foreach (PlannedBarrier barrier in pass.Barriers)
            {
                barriers[barrierIndex++] = new GraphicsPipelineBarrierInfo(passIndex, indexes[barrier.Resource], barrier.BeforeState, barrier.AfterState, barrier.Before, barrier.After);
            }
        }

        foreach (PlannedBarrier barrier in _exports)
        {
            barriers[barrierIndex++] = new GraphicsPipelineBarrierInfo(_passes.Count, indexes[barrier.Resource], barrier.BeforeState, barrier.AfterState, barrier.Before, barrier.After);
        }

        GraphicsPipelinePassInfo[] passes = declared.Select((pass, index) => new GraphicsPipelinePassInfo(pass.Name, execution.GetValueOrDefault(index, -1), pass.IsRoot)).ToArray();
        GraphicsPipelineResourceInfo[] resourceInfo = resources.Select((resource, index) => new GraphicsPipelineResourceInfo(resource.Name, resource.Kind, resource.IsTransient, _outputs.Contains(resource), first[index], last[index])).ToArray();
        GraphicsPipelineDependencyInfo[] dependencies = order.SelectMany(index => ordering[index].Where(execution.ContainsKey).Order().Select(before => new GraphicsPipelineDependencyInfo(execution[before], execution[index]))).ToArray();
        return new GraphicsPipelineSnapshot(_owner.Name, estimatedBytes, passes, resourceInfo, dependencies, barriers);
    }

    private void PlanBarrier(GraphicsPipelineUse use, BarrierScope after, List<PlannedBarrier> barriers)
    {
        (TextureState state, BarrierScope before) = _states[use.Resource];
        bool transition = state != use.State;
        bool hazard = before.Access != ResourceAccess.None && (GraphicsPipelineValidation.IsWrite(before) || GraphicsPipelineValidation.IsWrite(after));
        bool expandsReaders = before.Access != ResourceAccess.None &&
            !GraphicsPipelineValidation.IsWrite(before) && !GraphicsPipelineValidation.IsWrite(after) &&
            ((after.Stages & ~before.Stages) != 0 || (after.Access & ~before.Access) != 0);
        if (transition || hazard || expandsReaders)
        {
            barriers.Add(new PlannedBarrier(use.Resource, state, use.State, before, after));
            _states[use.Resource] = (use.State, transition || hazard
                ? after
                : new BarrierScope(before.Stages | after.Stages, before.Access | after.Access));
        }
        else
        {
            _states[use.Resource] = (use.State, new BarrierScope(before.Stages | after.Stages, before.Access | after.Access));
        }
    }

    private void RecordBarriers(IGraphicsCommandBuffer commands, List<PlannedBarrier> barriers)
    {
        foreach (PlannedBarrier barrier in barriers)
        {
            EnsureAllocation(barrier.Resource);
            barrier.Resource.Barrier(commands, Resolve(barrier.Resource), barrier.BeforeState, barrier.AfterState, barrier.Before, barrier.After);
            GraphicsPipelineProfiling.Count(9);
        }
    }

    private void EnsureAllocation(GraphicsPipelineResource resource)
    {
        if (_allocations.ContainsKey(resource))
        {
            return;
        }

        using GraphicsPipelineProfiling.ProfileScope? profile = GraphicsPipelineProfiling.Log.BeginChild(6);
        try
        {
            IDisposable CreateUnowned()
            {
                bool trace = GraphicsAllocationProfiling.Log.IsEnabled();
                long started = trace ? Stopwatch.GetTimestamp() : 0;
                IDisposable value = resource.Create(_owner.Device!);
                if (trace)
                {
                    GraphicsAllocationProfiling.Log.UnownedCreated(resource.Name, resource.Kind, value.GetType().FullName ?? value.GetType().Name, resource.SessionAssets is null ? "transient" : "session", Stopwatch.GetElapsedTime(started).TotalMilliseconds);
                }

                return value;
            }

            bool retainedSampler = resource is GraphicsPipelineSampler { Key: SamplerDesc } && resource.RendererStorage is { RetainedMode: true };
            IDisposable allocation = retainedSampler ? resource.RendererStorage!.RetainedSampler(_owner.Device!, (SamplerDesc)((GraphicsPipelineSampler)resource).Key) : resource.OwnedAllocation is { } owned ? owned.Acquire(_owner.Device!) : resource.SessionAssets is { } assets
                ? assets.Acquire(_owner.SessionResourceKey(resource), resource.SessionBytes, CreateUnowned)
                : CreateUnowned();
            GraphicsPipelineProfiling.Count(7);
            if (!retainedSampler && resource.SessionAssets is null && resource.OwnedAllocation is null)
            {
                _owned.Add(allocation);
            }

            _allocations.Add(resource, allocation);
            profile?.Complete();
        }
        catch (Exception exception)
        {
            profile?.Fail(exception);
            throw;
        }
    }

    private object GetOutput(GraphicsPipelineResource resource)
    {
        CheckResource(resource);

        // Internal recording fixtures have no owned execution; public runs require actual GPU success.
        bool completed = _execution is null ? _successful : _gpuCompleted;
        if (_executing || !completed || !_outputs.Contains(resource))
        {
            throw new InvalidOperationException("Only explicit outputs of a successfully GPU-completed plan can be retrieved.");
        }

        return Resolve(resource);
    }

    private void CheckResource(GraphicsPipelineResource resource)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(resource);
        if (!_states.ContainsKey(resource))
        {
            throw new ArgumentException("Resource was not present in this compilation.", nameof(resource));
        }
    }

    private sealed record PlannedBarrier(GraphicsPipelineResource Resource, TextureState BeforeState, TextureState AfterState, BarrierScope Before, BarrierScope After);

    private sealed record CompiledPass(GraphicsPipelinePass Identity, Action<GraphicsPipelineContext> Callback, GraphicsPipelineUse[] Uses, List<PlannedBarrier> Barriers);
}
