namespace Lumyte.Graphics.Pipelines;

/// <summary>Authors checked typed CPU preparation and synchronous recording stages.</summary>
public sealed partial class GraphicsPipelineTemplateBuilder
{
    private readonly Dictionary<GraphicsResourceField, GraphicsLogicalResource> _typedNative = [];
    private readonly List<GraphicsTemplatePass> _typedPasses = [];
    private readonly HashSet<(GraphicsLogicalResource Resource, Lumyte.Graphics.Abstractions.TextureViewDesc View)> _typedViews = [];
    private readonly Stack<HashSet<GraphicsLogicalResource>> _typedResourceScopes = [];
    private readonly HashSet<GraphicsLogicalResource> _typedVisibleResources = [];
    private readonly Stack<object> _typedBoundaries = [];
    private readonly HashSet<Delegate> _typedDefinitions = [];
    private object? _typedInputStage;
    private IReadOnlyDictionary<GraphicsResourceField, GraphicsLogicalResource>? _typedInputResources;
    private GraphicsTemplateParameter<GraphicsInvocationState>? _typedState;
    private int _typedCount;
    private bool _typedFaulted;
    private bool _specializing;
    private object? _typedCaller;

    /// <summary>Declares the single typed input root without evaluating its getters.</summary>
    /// <typeparam name="TFrame">The frame type.</typeparam>
    /// <typeparam name="TInput">The logical input payload type.</typeparam>
    /// <param name="stage">The input stage with its own acquisition contract.</param>
    /// <returns>The logical input value.</returns>
    public GraphicsValue<TInput> Input<TFrame, TInput>(GraphicsInputStage<TFrame, TInput> stage)
    {
        EnsureTypedBuilding();
        ArgumentNullException.ThrowIfNull(stage);
        GraphicsStageContract<TFrame, TInput> contract = stage.Contract;
        if (_typedInputStage is not null || contract.InputProjection is null || _passes.Count != 0 || _textures.Count != 0 || _storage.Count != 0 || _parameters.Count != 0)
        {
            throw new InvalidOperationException("Input requires one root acquisition contract on an empty author.");
        }

        try
        {
            _typedInputStage = stage;
            _typedState = Parameter<GraphicsInvocationState>();
            foreach (GraphicsResourceField field in contract.Input.Fields.OfType<GraphicsResourceField>())
            {
                _typedNative.Add(field, new(this, field.Descriptor, field.Descriptor.Declare(this, field.Name, true)));
            }

            Dictionary<GraphicsResourceField, GraphicsLogicalResource> resources = Origins(contract, _typedNative);
            _typedInputResources = resources;
            return new(this, 0, contract.Output, resources, null, false);
        }
        catch
        {
            _typedFaulted = true;
            throw;
        }
    }

    /// <summary>Connects a synchronous CPU stage with a mandatory static contract.</summary>
    /// <typeparam name="T">The input type.</typeparam>
    /// <typeparam name="TResult">The result type.</typeparam>
    /// <param name="name">The diagnostic name.</param>
    /// <param name="input">The definition-local producer.</param>
    /// <param name="stage">The immutable CPU recipe.</param>
    /// <returns>The typed result edge.</returns>
    public GraphicsValue<TResult> Stage<T, TResult>(string name, GraphicsValue<T> input, GraphicsCpuStage<T, TResult> stage)
    {
        ArgumentNullException.ThrowIfNull(stage);
        return AddCpu(name, input, stage.Contract, (context, value, _) => ValueTask.FromResult(stage.Body(context, value)), false);
    }

    /// <summary>Connects an asynchronous CPU stage without exposing command recording.</summary>
    /// <typeparam name="T">The input type.</typeparam>
    /// <typeparam name="TResult">The result type.</typeparam>
    /// <param name="name">The diagnostic name.</param>
    /// <param name="input">The definition-local producer.</param>
    /// <param name="stage">The immutable asynchronous recipe.</param>
    /// <returns>The typed result edge.</returns>
    public GraphicsValue<TResult> StageAsync<T, TResult>(string name, GraphicsValue<T> input, GraphicsAsyncCpuStage<T, TResult> stage)
    {
        ArgumentNullException.ThrowIfNull(stage);
        return AddCpu(name, input, stage.Contract, stage.Body, true);
    }

    /// <summary>Connects a synchronous recording stage after all CPU preparation.</summary>
    /// <typeparam name="T">The input type.</typeparam>
    /// <typeparam name="TResult">The result type.</typeparam>
    /// <param name="name">The diagnostic name.</param>
    /// <param name="input">The definition-local producer.</param>
    /// <param name="stage">The immutable recording recipe.</param>
    /// <returns>The typed result edge.</returns>
    public GraphicsValue<TResult> Stage<T, TResult>(string name, GraphicsValue<T> input, GraphicsRecordingStage<T, TResult> stage)
    {
        ArgumentNullException.ThrowIfNull(stage);
        CheckTyped(input, stage.Contract.Input);
        int index = checked(++_typedCount);
        try
        {
            Dictionary<GraphicsResourceField, GraphicsLogicalResource> resources = Origins(stage.Contract, input.Resources);
            GraphicsTemplateParameter<GraphicsInvocationState> parameter = _typedState!;
            GraphicsTemplatePass pass = AddPass(name, context =>
            {
                GraphicsInvocationState state = context.Parameter(parameter);
                var recording = new GraphicsRecordingStageContext(context, resources, new(input.Resources, resources, stage.Contract.Accesses, stage.Contract.References));
                try
                {
                    var value = (T)state.Values[input.Index]!;
                    CheckPayload(stage.Contract.Input, value, input.Resources);
                    TResult result = stage.Body(recording, value);
                    if (result is IDisposable owner)
                    {
                        context.Own(owner);
                    }

                    stage.Contract.CheckResult(result, resources);
                    state.Set(index, result);
                }
                finally
                {
                    recording.Close();
                }
            });
            Connect(pass, input, stage.Contract, resources);
            _typedPasses.Add(pass);
            return new(this, index, stage.Contract.Output, resources, pass, true);
        }
        catch
        {
            _typedFaulted = true;
            throw;
        }
    }

    /// <summary>Aggregates connected stage contracts and freezes the returned typed value.</summary>
    /// <typeparam name="TFrame">The invocation frame type declared by the input stage.</typeparam>
    /// <typeparam name="TOutput">The returned payload type.</typeparam>
    /// <param name="output">The definition-local returned value.</param>
    /// <returns>An immutable template aggregated from stage contracts and connections.</returns>
    public GraphicsPipelineTemplate<TFrame, TOutput> Compile<TFrame, TOutput>(GraphicsValue<TOutput> output)
    {
        EnsureTypedBuilding();
        if (_typedInputStage is not IGraphicsInputStage<TFrame> inputStage || !ReferenceEquals(output.Owner, this) || _typedState is null || _typedInputResources is null)
        {
            throw new ArgumentException("Compile requires a connected input stage with the requested frame type and a definition-local output.");
        }

        var native = new Dictionary<GraphicsResourceField, GraphicsLogicalResource>(_typedNative);
        var resources = new Dictionary<GraphicsResourceField, GraphicsLogicalResource>(_typedInputResources);
        GraphicsPipelineTemplate definition = Compile();
        return new(definition, _typedState, frame => inputStage.Acquire(frame, native, resources), output.Producer, views: _typedViews.Select(view => new GraphicsDeclaredView((GraphicsTemplateTexture)view.Resource.Symbol, view.View)).ToArray(), cpuFields: inputStage.CpuFieldCount);
    }

    /// <summary>Specializes and connects an immutable stage once during authoring.</summary>
    /// <typeparam name="T">The input type.</typeparam>
    /// <typeparam name="TResult">The result type.</typeparam>
    /// <param name="name">The diagnostic name.</param>
    /// <param name="input">The definition-local input.</param>
    /// <param name="stage">The pure definition-time factory.</param>
    /// <returns>The specialized typed result edge.</returns>
    public GraphicsValue<TResult> Stage<T, TResult>(string name, GraphicsValue<T> input, GraphicsCpuStageFactory<T, TResult> stage)
    {
        EnsureTypedBuilding();
        ArgumentNullException.ThrowIfNull(stage);
        if (stage.Expand is { } expand)
        {
            _typedCaller = _typedBoundaries.Count == 0 ? null : _typedBoundaries.Peek();
            CheckTyped(input, input.Shape);
            _typedCaller = _typedBoundaries.Count == 0 ? null : _typedBoundaries.Peek();
            try
            {
                if (expand(this, name, input) is { } expanded)
                {
                    return expanded;
                }
            }
            catch
            {
                _typedFaulted = true;
                throw;
            }
        }

        GraphicsCpuStage<T, TResult> specialized;
        _specializing = true;
        try
        {
            specialized = stage.Specialize(input.Shape) ?? throw new InvalidOperationException("Factory returned no stage.");
        }
        catch
        {
            _typedFaulted = true;
            throw;
        }
        finally
        {
            _specializing = false;
        }

        _typedCaller = _typedBoundaries.Count == 0 ? null : _typedBoundaries.Peek();
        return Stage(name, input, specialized);
    }

    /// <summary>Specializes and connects an immutable stage once during authoring.</summary>
    /// <typeparam name="T">The input type.</typeparam>
    /// <typeparam name="TResult">The result type.</typeparam>
    /// <param name="name">The diagnostic name.</param>
    /// <param name="input">The definition-local input.</param>
    /// <param name="stage">The pure definition-time factory.</param>
    /// <returns>The specialized typed result edge.</returns>
    public GraphicsValue<TResult> Stage<T, TResult>(string name, GraphicsValue<T> input, GraphicsRecordingStageFactory<T, TResult> stage)
    {
        EnsureTypedBuilding();
        ArgumentNullException.ThrowIfNull(stage);
        if (stage.Expand is { } expand)
        {
            _typedCaller = _typedBoundaries.Count == 0 ? null : _typedBoundaries.Peek();
            CheckTyped(input, input.Shape);
            _typedCaller = _typedBoundaries.Count == 0 ? null : _typedBoundaries.Peek();
            try
            {
                if (expand(this, name, input) is { } expanded)
                {
                    return expanded;
                }
            }
            catch
            {
                _typedFaulted = true;
                throw;
            }
        }

        GraphicsRecordingStage<T, TResult> specialized;
        _specializing = true;
        try
        {
            specialized = stage.Specialize(input.Shape) ?? throw new InvalidOperationException("Factory returned no stage.");
        }
        catch
        {
            _typedFaulted = true;
            throw;
        }
        finally
        {
            _specializing = false;
        }

        _typedCaller = _typedBoundaries.Count == 0 ? null : _typedBoundaries.Peek();
        return Stage(name, input, specialized);
    }

    /// <summary>Specializes and connects an immutable stage once during authoring.</summary>
    /// <typeparam name="T">The input type.</typeparam>
    /// <typeparam name="TResult">The result type.</typeparam>
    /// <param name="name">The diagnostic name.</param>
    /// <param name="input">The definition-local input.</param>
    /// <param name="stage">The pure definition-time factory.</param>
    /// <returns>The specialized typed result edge.</returns>
    public GraphicsValue<TResult> StageAsync<T, TResult>(string name, GraphicsValue<T> input, GraphicsAsyncCpuStageFactory<T, TResult> stage)
    {
        EnsureTypedBuilding();
        ArgumentNullException.ThrowIfNull(stage);
        if (stage.Expand is { } expand)
        {
            _typedCaller = _typedBoundaries.Count == 0 ? null : _typedBoundaries.Peek();
            CheckTyped(input, input.Shape);
            _typedCaller = _typedBoundaries.Count == 0 ? null : _typedBoundaries.Peek();
            try
            {
                if (expand(this, name, input) is { } expanded)
                {
                    return expanded;
                }
            }
            catch
            {
                _typedFaulted = true;
                throw;
            }
        }

        GraphicsAsyncCpuStage<T, TResult> specialized;
        _specializing = true;
        try
        {
            specialized = stage.Specialize(input.Shape) ?? throw new InvalidOperationException("Factory returned no stage.");
        }
        catch
        {
            _typedFaulted = true;
            throw;
        }
        finally
        {
            _specializing = false;
        }

        _typedCaller = _typedBoundaries.Count == 0 ? null : _typedBoundaries.Peek();
        return StageAsync(name, input, specialized);
    }

    private static void CheckPayload<T>(GraphicsShape<T> shape, T value, IReadOnlyDictionary<GraphicsResourceField, GraphicsLogicalResource> resources)
    {
        foreach (GraphicsResourceField field in shape.Fields.OfType<GraphicsResourceField>())
        {
            if (!ReferenceEquals(field.Read(value), resources[field]))
            {
                throw new InvalidOperationException("Stage input violates its declared provenance.");
            }
        }
    }

    private GraphicsValue<TResult> AddCpu<T, TResult>(string name, GraphicsValue<T> input, GraphicsStageContract<T, TResult> contract, Func<GraphicsCpuStageContext, T, CancellationToken, ValueTask<TResult>> body, bool asynchronous)
    {
        CheckTyped(input, contract.Input);
        if (input.Recording)
        {
            throw new ArgumentException("CPU preparation cannot depend on a recording-time result.", nameof(input));
        }

        int index = checked(++_typedCount);
        try
        {
            Dictionary<GraphicsResourceField, GraphicsLogicalResource> resources = Origins(contract, input.Resources);
            GraphicsTemplateParameter<GraphicsInvocationState> parameter = _typedState!;
            ValueTask<TypedStagePayload> Prepare(GraphicsTemplatePreparationContext context, CancellationToken token)
            {
                GraphicsInvocationState state = context.Parameter(parameter);
                var cpu = new GraphicsCpuStageContext(context, resources, new(input.Resources, resources, contract.Accesses, contract.References));
                try
                {
                    var value = (T)state.Values[input.Index]!;
                    CheckPayload(contract.Input, value, input.Resources);
                    return GraphicsAsyncResult.Map(
                        cpu.ExecuteAsync(() => body(cpu, value, token)),
                        result =>
                        {
                            contract.CheckResult(result, resources);
                            state.Set(index, result);
                            return TypedStagePayload.Instance;
                        },
                        cpu.Close);
                }
                catch
                {
                    cpu.Close();
                    throw;
                }
            }

            GraphicsTemplatePass pass = asynchronous ? AddPassAsync(name, Prepare, (_, _) => { }) : AddPass(name, context => Prepare(context, default).GetAwaiter().GetResult(), (_, _) => { });
            pass.CpuOnly = true;
            pass.ProducesReferences = contract.References.Length != 0;
            Connect(pass, input, contract, resources);
            if (contract.References.Length != 0 || input.Producer?.AfterShaderReferences == true)
            {
                pass.PrepareAfterShaderReferences();
            }

            _typedPasses.Add(pass);
            return new(this, index, contract.Output, resources, pass, false);
        }
        catch
        {
            _typedFaulted = true;
            throw;
        }
    }

    private Dictionary<GraphicsResourceField, GraphicsLogicalResource> Origins<T, TResult>(GraphicsStageContract<T, TResult> contract, IReadOnlyDictionary<GraphicsResourceField, GraphicsLogicalResource> input)
    {
        var resources = new Dictionary<GraphicsResourceField, GraphicsLogicalResource>();
        foreach (GraphicsResourceOrigin origin in contract.Origins)
        {
            GraphicsLogicalResource resource = origin.Source switch
            {
                GraphicsResourceSource.FieldSource field => input[field.Input],
                GraphicsResourceSource.LogicalSource logical when ReferenceEquals(logical.Resource.Owner, this) && (_typedResourceScopes.Count == 0 ? _typedVisibleResources : _typedResourceScopes.Peek()).Contains(logical.Resource) => logical.Resource,
                GraphicsResourceSource.AllocationSource allocation => new(this, allocation.Descriptor, allocation.Descriptor.Declare(this, origin.Output.Name, false), true),
                _ => throw new ArgumentException("Origin belongs to another definition."),
            };
            resources.Add(origin.Output, resource);
            (_typedResourceScopes.Count == 0 ? _typedVisibleResources : _typedResourceScopes.Peek()).Add(resource);
        }

        return resources;
    }

    private void Connect<T, TResult>(GraphicsTemplatePass pass, GraphicsValue<T> input, GraphicsStageContract<T, TResult> contract, IReadOnlyDictionary<GraphicsResourceField, GraphicsLogicalResource> output)
    {
        pass.DataDependency = input.Producer;
        if (input.Producer is { } producer)
        {
            pass.DependsOn(producer);
        }

        if (contract.Effects == GraphicsStageEffects.Observable)
        {
            pass.KeepAlive();
        }

        foreach (GraphicsLogicalResource resource in output.Values)
        {
            if (resource.IsAllocation && resource.Producer is null)
            {
                resource.Producer = pass;
            }
        }

        // Preserve merged-dictionary insertion order without cloning either immutable correspondence.
        foreach ((GraphicsResourceField field, GraphicsLogicalResource resource) in input.Resources)
        {
            AddDependency(output.TryGetValue(field, out GraphicsLogicalResource? replacement) ? replacement : resource);
        }

        foreach ((GraphicsResourceField field, GraphicsLogicalResource resource) in output)
        {
            if (!input.Resources.ContainsKey(field))
            {
                AddDependency(resource);
            }
        }

        void AddDependency(GraphicsLogicalResource resource)
        {
            if (resource.Producer is { } dependency && !ReferenceEquals(dependency, pass) && !ReferenceEquals(dependency, input.Producer))
            {
                pass.DependsOn(dependency);
            }
        }

        GraphicsLogicalResource Resolve(GraphicsResourceField field) => output.TryGetValue(field, out GraphicsLogicalResource? resource) ? resource : input.Resources[field];

        foreach (GraphicsResourceAccess access in contract.Accesses)
        {
            if (access.Range.View is { } view)
            {
                GraphicsLogicalResource logical = Resolve(access.Field);
                if (_typedViews.Add((logical, GraphicsViewRecipe.Normalize((Lumyte.Graphics.Abstractions.TextureDesc)logical.Descriptor.Recipe, view))) && _typedViews.Count > GraphicsViewRecipe.MaximumViews)
                {
                    throw new InvalidOperationException("Expanded stage declarations exceed the 4096 view budget.");
                }
            }

            GraphicsTypedLowering.Access(pass, Resolve(access.Field).Symbol, access);
        }

        foreach (GraphicsReferenceRequirement reference in contract.References)
        {
            if (reference is GraphicsReferenceRequirement.SamplerReference sampler)
            {
                pass.UseSampler(sampler.Description);
            }
            else
            {
                var resource = (GraphicsReferenceRequirement.ResourceReference)reference;
                GraphicsLogicalResource logical = Resolve(resource.Field);
                GraphicsResourceAccess access = GraphicsContractValidation.ReferenceAccess(resource, contract.Accesses);
                if (logical.Symbol is GraphicsTemplateTexture texture)
                {
                    Lumyte.Graphics.Abstractions.TextureViewDesc declaredView = GraphicsViewRecipe.Normalize(texture.Description, resource.Range.View);
                    if (_typedViews.Add((logical, declaredView)) && _typedViews.Count > GraphicsViewRecipe.MaximumViews)
                    {
                        throw new InvalidOperationException("Expanded stage declarations exceed the 4096 view budget.");
                    }

                    pass.UseTextureView(texture, resource.Range.View!, access.Scope);
                }
                else
                {
                    var storage = (GraphicsTemplateStorage)logical.Symbol;
                    pass.UseStorage(storage, access.Scope, resource.Range.Offset, resource.Range.Count, false);
                }
            }
        }

        foreach (GraphicsResourceExport export in contract.Exports)
        {
            object symbol = Resolve(export.Field).Symbol;
            if (symbol is GraphicsTemplateTexture texture)
            {
                ExportTexture(texture, export.State, export.Scope);
            }
            else
            {
                ExportBuffer((GraphicsTemplateStorage)symbol, export.Scope);
            }
        }
    }

    private void CheckTyped<T>(GraphicsValue<T> value, GraphicsShape<T> shape)
    {
        EnsureTypedBuilding();
        if (checked(_typedPasses.Count + _typedBoundaries.Count) >= 4095)
        {
            _typedFaulted = true;
            throw new InvalidOperationException("Input stage, connected stages and pending child boundaries exceed the 4096 stage budget.");
        }

        if (_typedInputStage is null || !ReferenceEquals(value.Owner, this) || !value.Shape.Fields.SequenceEqual(shape.Fields))
        {
            throw new ArgumentException("Value or input schema does not belong to this definition.", nameof(value));
        }
    }

    private void EnsureTypedBuilding()
    {
        EnsureBuilding();
        bool wrongBoundary = _typedBoundaries.Count != 0 && !ReferenceEquals(_typedCaller, _typedBoundaries.Peek());
        _typedCaller = null;
        if (_typedFaulted || _specializing || wrongBoundary)
        {
            throw new InvalidOperationException("Typed author is faulted or specialization is reentrant.");
        }
    }

    private sealed class TypedStagePayload : IDisposable
    {
        internal static TypedStagePayload Instance { get; } = new();

        public void Dispose()
        {
        }
    }
}
