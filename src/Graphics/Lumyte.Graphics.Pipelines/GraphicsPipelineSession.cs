using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Pipelines;

/// <summary>Owns serial graphics execution, command buffers, GPU completion and retained history.</summary>

/// <remarks>Calls must not overlap, including GPU waits and cleanup. Cancellation after submission drains GPU work before propagation.</remarks>
public sealed class GraphicsPipelineSession : IAsyncDisposable
{
    private readonly IGraphicDevice _device;
    private readonly GraphicsSessionLayout _layout;
    private readonly GraphicsPipelineSessionOptions _options;
    private readonly ArgumentTableSessionCache _tables;
    private readonly GraphicsSessionAssets _assets;
    private readonly List<IDisposable> _retired = [];
    private readonly List<GraphicsPipelineSessionScope> _scopes = [];

    private readonly GraphicsHistoryTexture[] _current;
    private readonly GraphicsHistoryTexture[] _spare;
    private CompiledGraphicsPipeline? _pendingExecution;
    private bool _closed;
    private bool _faulted;
    private bool _busy;
    private int _historyAllocation;

    /// <summary>Initializes a new instance of the <see cref="GraphicsPipelineSession"/> class.Creates an independent session without allocating native images.</summary>
    /// <param name="device">The borrowed recording device.</param>
    /// <param name="layout">The frozen history declarations.</param>
    /// <param name="options">The resident storage budget.</param>
    public GraphicsPipelineSession(IGraphicDevice device, GraphicsSessionLayout layout, GraphicsPipelineSessionOptions options)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(options);
        if (options.MaxResidentBytes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(options));
        }

        (_device, _layout, _options) = (device, layout, options);
        _assets = new(options.MaxResidentBytes);
        _tables = new(_assets.Reserve, _assets.Return);
        _current = new GraphicsHistoryTexture[layout.Descriptions.Length];
        _spare = new GraphicsHistoryTexture[_current.Length];
    }

    /// <summary>Gets the borrowed session device capabilities.</summary>
    internal DeviceCaps Capabilities => _device.Caps;

    /// <summary>Creates a session-associated builder for explicit composition. Finish all command use before disposing its renderer or session.</summary>
    /// <returns>A caller-owned declaration builder.</returns>
    public GraphicsPipelineBuilder CreateBuilder()
    {
        ValidateOpen();
        ValidateScopeDisposal();
        return new(_device) { Session = this };
    }

    /// <summary>Executes one template invocation and awaits GPU completion using internally owned commands.</summary>
    /// <typeparam name="TFrame">The input type.</typeparam>
    /// <typeparam name="TOutput">The output type.</typeparam>
    /// <param name="template">The immutable stateful template.</param>
    /// <param name="frame">The current borrowed input.</param>
    /// <param name="cancellationToken">Cancels before submission or after submitted work drains.</param>
    /// <returns>Completion of GPU work, publication and owned command cleanup.</returns>
    public ValueTask ExecuteAsync<TFrame, TOutput>(GraphicsPipelineTemplate<GraphicsStateInput<TFrame>, TOutput> template, TFrame frame, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(template);
        return ExecuteCoreAsync(template.Definition, (builder, state) => builder.Invoke(template, new(frame, state)), cancellationToken);
    }

    /// <summary>Declares and executes one definition, owning commands through successful GPU completion.</summary>
    /// <typeparam name="TInput">The borrowed input type.</typeparam>
    /// <param name="definition">The declaration recipe.</param>
    /// <param name="input">The borrowed input, kept alive through this operation.</param>
    /// <param name="cancellationToken">Cancels before submission or after submitted work drains.</param>
    /// <returns>Completion of GPU work, publication and owned command cleanup.</returns>
    public ValueTask ExecuteAsync<TInput>(IGraphicsPipelineDefinition<TInput> definition, TInput input, CancellationToken cancellationToken = default)
        => ExecuteLabeledAsync(definition, input, "graphics-session", cancellationToken);

    /// <summary>Executes a definition and labels its submission for diagnostics.</summary>
    /// <typeparam name="TInput">The borrowed input type.</typeparam>
    /// <param name="definition">The declaration recipe.</param>
    /// <param name="input">The borrowed input, kept alive through this operation.</param>
    /// <param name="commandLabel">The command buffer label.</param>
    /// <param name="cancellationToken">Cancels before submission or after submitted work drains.</param>
    /// <returns>Completion of GPU work and owned command cleanup.</returns>
    public ValueTask ExecuteLabeledAsync<TInput>(IGraphicsPipelineDefinition<TInput> definition, TInput input, string commandLabel, CancellationToken cancellationToken = default)
        => ExecuteDefinitionAsync(definition, input, commandLabel, null, cancellationToken);

    /// <summary>Returns after successful submission so a dependent pass can follow on the same device queue.</summary>
    /// <typeparam name="TInput">The borrowed input type.</typeparam>
    /// <param name="definition">The declaration recipe.</param>
    /// <param name="input">The input, kept alive through completion.</param>
    /// <param name="commandLabel">The command buffer label.</param>
    /// <param name="cancellationToken">Cancels before submission or after submitted work drains.</param>
    /// <returns>The completion of this submission, including state publication and cleanup.</returns>
    /// <remarks>Await <see cref="GraphicsPipelineSubmission.Completion"/> before reusing the session or releasing inputs.</remarks>
    public ValueTask<GraphicsPipelineSubmission> SubmitLabeledAsync<TInput>(IGraphicsPipelineDefinition<TInput> definition, TInput input, string commandLabel, CancellationToken cancellationToken = default)
        => SubmitAsync(definition, input, commandLabel, cancellationToken: cancellationToken);

    /// <summary>Submits the definition and returns once the device queue has accepted it.</summary>
    /// <typeparam name="TInput">The borrowed input type.</typeparam>
    /// <param name="definition">The declaration recipe.</param>
    /// <param name="input">The input, kept alive through completion.</param>
    /// <param name="commandLabel">Optional command buffer label for diagnostics.</param>
    /// <param name="attempt">Optional single-use tracker for callers that must distinguish failures before and inside the queue.</param>
    /// <param name="cancellationToken">Cancels before submission or after submitted work drains.</param>
    /// <returns>The accepted execution. Await its completion before reusing the session or releasing inputs.</returns>
    /// <remarks>When queue acceptance is unknown, retain referenced resources until completion or device retirement is confirmed.</remarks>
    public async ValueTask<GraphicsPipelineSubmission> SubmitAsync<TInput>(IGraphicsPipelineDefinition<TInput> definition, TInput input, string commandLabel = "graphics-session", GraphicsSubmissionAttempt? attempt = null, CancellationToken cancellationToken = default)
    {
        attempt ??= new();
        attempt.Begin();
        Task submitted = attempt.Submitted.Task;
        Task completion = ExecuteDefinitionAsync(definition, input, commandLabel, attempt, cancellationToken).AsTask();
        if (!submitted.IsCompleted)
        {
            // Preparation can fail asynchronously without ever reaching the queue.
            await Task.WhenAny(submitted, completion).ConfigureAwait(false);
            if (!submitted.IsCompleted)
            {
                await completion.ConfigureAwait(false);
                throw new InvalidOperationException("The pipeline completed without a submission.");
            }
        }

        return attempt.Accept(completion);
    }

    /// <summary>Clears history and destroys unknown-state images after the caller ends all command use.</summary>
    /// <returns>The completed operation or declared value.</returns>
    /// <param name="cancellationToken">Cancels recording before publication.</param>
    public async ValueTask ResetAsync(CancellationToken cancellationToken = default)
    {
        Enter();
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            _faulted = true;
            await DrainPendingAsync().ConfigureAwait(false);
            Release();
            _faulted = false;
        }
        finally
        {
            _busy = false;
        }
    }

    /// <summary>Closes admission and releases owned storage; a failed release can be retried.</summary>
    /// <returns>The completed operation or declared value.</returns>
    public async ValueTask DisposeAsync()
    {
        if (_busy)
        {
            throw new InvalidOperationException("Session calls must not overlap.");
        }

        _closed = true;
        _busy = true;
        try
        {
            foreach (GraphicsPipelineSessionScope scope in _scopes)
            {
                scope.Close();
            }

            await DrainPendingAsync().ConfigureAwait(false);
            Release();
        }
        finally
        {
            _busy = false;
        }
    }

    internal static long EstimateBytes(TextureDesc description)
    {
        int texel = description.Format switch
        {
            TextureFormat.R8Unorm => 1,
            TextureFormat.Rg8Unorm or TextureFormat.R16Float => 2,
            TextureFormat.Rgba16Float or TextureFormat.Depth24Stencil8 => 8,
            _ => 4,
        }
;
        long bytes = 0;
        uint width = description.Width, height = description.Height;
        for (uint mip = 0; mip < description.MipLevels; mip++)
        {
            bytes = checked(bytes + checked((long)width * height * description.ArrayLayers * texel));
            width = Math.Max(1, width / 2);
            height = Math.Max(1, height / 2);
        }

        return bytes;
    }

    /// <summary>Creates an isolated lifetime for one recording owner.</summary>
    /// <returns>The isolated recording lifetime.</returns>
    internal GraphicsPipelineSessionScope CreateScope()
    {
        Enter();
        try
        {
            var scope = new GraphicsPipelineSessionScope(this, _assets.Reserve, _assets.Return);
            _scopes.Add(scope);
            return scope;
        }
        finally
        {
            _busy = false;
        }
    }

    internal void ValidateScopeDisposal()
    {
        if (_busy)
        {
            throw new InvalidOperationException("Session calls must not overlap.");
        }
    }

    internal void BeginScopeDisposal()
    {
        ValidateScopeDisposal();
        _busy = true;
    }

    internal void EndScopeDisposal() => _busy = false;

    internal void RemoveScope(GraphicsPipelineSessionScope scope)
    {
        _scopes.Remove(scope);
        _scopes.TrimExcess();
    }

    internal void ValidateOpen() => ObjectDisposedException.ThrowIf(_closed, this);

    private ValueTask ExecuteDefinitionAsync<TInput>(IGraphicsPipelineDefinition<TInput> definition, TInput input, string commandLabel, GraphicsSubmissionAttempt? attempt, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentException.ThrowIfNullOrEmpty(commandLabel);
        if (definition is IGraphicsSessionBoundDefinition bound)
        {
            bound.SessionScope.ValidateSession(this);
        }

        return ExecuteCoreAsync(definition, (builder, _) => definition.AppendTo(builder, input, cancellationToken), cancellationToken, commandLabel, attempt);
    }

    private async ValueTask ExecuteCoreAsync(object definition, Action<GraphicsPipelineBuilder, GraphicsStateContext> declare, CancellationToken cancellationToken, string commandLabel = "graphics-session", GraphicsSubmissionAttempt? attempt = null)
    {
        Enter();
        GraphicsStateContext? state = null;
        GraphicsPipelineBuilder? builder = null;
        CompiledGraphicsPipeline? compiled = null;
        bool published = false;
        try
        {
            if (_faulted)
            {
                throw new InvalidOperationException("Discard failed commands and reset the session before recording again.");
            }

            cancellationToken.ThrowIfCancellationRequested();
            ReleaseRecordings();
            _tables.Begin();
            _assets.Begin();
            for (int i = 0; i < _spare.Length; i++)
            {
                if (!_spare[i].HasValue)
                {
                    _spare[i] = Allocate(_layout.Descriptions[i]);
                }
            }

            state = new(_layout, _current, _spare);
            builder = new(_device)
            {
                SessionOwned = true,
                Session = this,
                SessionTables = _tables,
                SessionAssets = _assets,
                SessionDefinition = definition,
            }
;
            declare(builder, state);
            compiled = builder.Compile();
            _pendingExecution = compiled;
            await compiled.ExecuteCoreAsync(Publish, cancellationToken, commandLabel, attempt).ConfigureAwait(false);
            _pendingExecution = null;

            void Publish(IGraphicsCommandBuffer completedCommands)
            {
                foreach (GraphicsPipelineSessionScope scope in builder.SessionScopes)
                {
                    scope.Complete();
                }

                _tables.Complete();
                _assets.Complete();
                compiled.PublishSessionStates();

                // Resolve every imported history image, including read-only inputs, to its final predicted state.
                var reads = new GraphicsHistoryTexture[_current.Length];
                var writes = new GraphicsHistoryTexture[_current.Length];
                for (int i = 0; i < reads.Length; i++)
                {
                    reads[i] = Final(_current[i]);
                    writes[i] = Final(_spare[i]);
                }

                for (int i = 0; i < reads.Length; i++)
                {
                    if (state.Written[i] && builder.SessionImportedTexture(_spare[i].Texture) is { } written && compiled.SessionWrote(written))
                    {
                        (_current[i], _spare[i]) = (writes[i], reads[i]);
                    }
                    else
                    {
                        _current[i] = reads[i];
                        _spare[i] = writes[i];
                    }
                }

                foreach (GraphicsPipelineSessionScope scope in builder.SessionScopes)
                {
                    scope.Data.VisitRetained(owner =>
                    {
                        if (owner is IGraphicsRendererRetainedState retained)
                        {
                            retained.Recorded(completedCommands);
                            retained.Complete(completedCommands);
                        }
                    });
                }

                published = true;
            }

            GraphicsHistoryTexture Final(GraphicsHistoryTexture value)
            {
                if (!value.HasValue)
                {
                    return value;
                }

                GraphicsPipelineTexture? handle = builder.SessionImportedTexture(value.Texture);
                return handle is null ? value : new(value.Texture, compiled.GetFinalTextureState(handle), compiled.GetFinalScope(handle));
            }
        }
        catch
        {
            _faulted = !published;
            throw;
        }
        finally
        {
            state?.Close();

            // Keep reusable generation owners until the next session boundary. Failed execution
            // also retains its owned handles; pending GPU work must drain before release.
            var retirement = new RecordingRetirement(compiled, builder);
            if (builder is { SessionScopes.Count: > 0 })
            {
                foreach (GraphicsPipelineSessionScope scope in builder.SessionScopes)
                {
                    scope.Retired.Add(retirement);
                }
            }
            else
            {
                _retired.Add(retirement);
            }

            _busy = false;
        }
    }

    private async ValueTask DrainPendingAsync()
    {
        if (_pendingExecution is { } pending)
        {
            await pending.DrainExecutionAsync().ConfigureAwait(false);
            _pendingExecution = null;
        }
    }

    private void Enter()
    {
        ObjectDisposedException.ThrowIf(_closed, this);
        if (_busy)
        {
            throw new InvalidOperationException("Session calls must not overlap.");
        }

        _busy = true;
    }

    private GraphicsHistoryTexture Allocate(TextureDesc description)
    {
        int identity = _historyAllocation++;
        using var signature = new SessionSignatureBuilder("history/v1");
        signature.Add(identity);
        signature.Add(description);
        IGraphicsTexture texture = _assets.Acquire(signature.Finish(), EstimateBytes(description), () => _device.CreateTexture(description), persistent: true);
        return new(texture, TextureState.Undefined, default);
    }

    private void Release()
    {
        foreach (GraphicsPipelineSessionScope scope in _scopes.ToArray())
        {
            scope.Release();
        }

        ReleaseRecordings();
        _tables.Dispose();
        _assets.Release();
        _historyAllocation = 0;
        for (int i = 0; i < _current.Length; i++)
        {
            ReleaseImage(ref _current[i], _layout.Descriptions[i]);
            ReleaseImage(ref _spare[i], _layout.Descriptions[i]);
        }
    }

    private void ReleaseRecordings()
    {
        while (_retired.Count > 0)
        {
            _retired[^1].Dispose();
            _retired.RemoveAt(_retired.Count - 1);
        }
    }

    private void ReleaseImage(ref GraphicsHistoryTexture image, TextureDesc description)
    {
        if (!image.HasValue)
        {
            return;
        }

        image = default;
    }

    private sealed class RecordingRetirement(CompiledGraphicsPipeline? compiled, GraphicsPipelineBuilder? builder) : IDisposable
    {
        public void Dispose()
        {
            compiled?.Dispose();
            compiled = null;
            builder?.Dispose();
            builder = null;
        }
    }
}
