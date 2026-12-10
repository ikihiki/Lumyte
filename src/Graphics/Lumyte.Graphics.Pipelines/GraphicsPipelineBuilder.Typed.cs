namespace Lumyte.Graphics.Pipelines;

/// <summary>Admits frozen contract-based templates with independent typed invocation state.</summary>
public partial class GraphicsPipelineBuilder
{
    private readonly HashSet<(GraphicsPipelineTemplateInstance Instance, GraphicsTemplateTexture Texture, Lumyte.Graphics.Abstractions.TextureViewDesc View)> _declaredViews = [];

    private readonly HashSet<object> _contractInvocations = [];

    private int _expandedStages;
    private int _expandedResources;
    private int _expandedAccesses;
    private int _expandedDependencies;
    private int _expandedCpuFields;

    /// <summary>Acquires a typed frame once and expands its frozen contract into this execution.</summary>
    /// <typeparam name="TFrame">The invocation frame type.</typeparam>
    /// <typeparam name="TOutput">The template output type.</typeparam>
    /// <param name="template">The immutable typed template.</param>
    /// <param name="frame">The borrowed frame, snapshotted only by declared input fields.</param>
    /// <param name="outputs">Whether the returned value is an observable root.</param>
    /// <returns>The independent admitted instance.</returns>
    public GraphicsPipelineTemplateInstance Invoke<TFrame, TOutput>(GraphicsPipelineTemplate<TFrame, TOutput> template, TFrame frame, GraphicsOutputSelection outputs = GraphicsOutputSelection.All)
    {
        EnsureBuilding();
        ArgumentNullException.ThrowIfNull(template);
        if (!Enum.IsDefined(outputs))
        {
            throw new ArgumentOutOfRangeException(nameof(outputs));
        }

        template.Definition.CheckAdmission();
        GraphicsInvocationAdmission admission = template.Acquire(frame);
        GraphicsTemplateArguments arguments = new GraphicsTemplateArguments().Set(template.Parameter, admission.State);
        admission.Validate(template.Definition);
        ValidateNativeAdmission(admission);
        var binding = new GraphicsNativeBinding(this, arguments);
        try
        {
            ReserveExpanded(template);
            foreach ((GraphicsLogicalResource resource, GraphicsNativeInput native) in admission.Native)
            {
                resource.Descriptor.Bind(binding, resource.Symbol, native);
            }

            GraphicsPipelineTemplateInstance instance = Invoke(template.Definition, binding.Textures, arguments);
            _contractInvocations.Add(instance);
            foreach (GraphicsDeclaredView view in template.Views)
            {
                if (_declaredViews.Add((instance, view.Texture, view.Description)) && _declaredViews.Count > GraphicsViewRecipe.MaximumViews)
                {
                    throw new InvalidOperationException("Expanded plan exceeds the 4096 declared view budget before native allocation.");
                }
            }

            if (outputs == GraphicsOutputSelection.All && template.Output is { } output)
            {
                instance.Pass(output).KeepAlive();
            }

            if (outputs == GraphicsOutputSelection.All)
            {
                template.SelectOutputs?.Invoke(this, instance);
            }

            return instance;
        }
        catch
        {
            _faulted = true;
            throw;
        }
    }

    internal GraphicsPipelineTexture? SessionImportedTexture(Lumyte.Graphics.Abstractions.IGraphicsTexture texture) => _resources.OfType<GraphicsPipelineTexture>().FirstOrDefault(resource => ReferenceEquals(resource.Allocation, texture));

    internal GraphicsPipelineTexture BindInputTexture(GraphicsNativeInput input)
    {
        if (input.Resource is GraphicsPipelineTexture linked)
        {
            CheckResource(linked);
            return linked;
        }

        return GetOrImportTexture((Lumyte.Graphics.Abstractions.IGraphicsTexture)input.Resource, input.Initial.State, input.Initial.Scope);
    }

    internal GraphicsPipelineTexture GetOrImportTexture(Lumyte.Graphics.Abstractions.IGraphicsTexture texture, Lumyte.Graphics.Abstractions.TextureState state, Lumyte.Graphics.Abstractions.BarrierScope scope)
    {
        GraphicsPipelineTexture? existing = _resources.OfType<GraphicsPipelineTexture>().FirstOrDefault(resource => ReferenceEquals(resource.Allocation, texture));
        if (existing is not null)
        {
            if (existing.InitialState != state || existing.InitialScope != scope)
            {
                throw new ArgumentException("Aliased texture inputs have incompatible initial state or scope.");
            }

            return existing;
        }

        return ImportTexture(texture, state, scope);
    }

    private static Lumyte.Graphics.Abstractions.TextureViewDesc LegacyView(GraphicsPipelineTexture texture, Lumyte.Graphics.Abstractions.TextureViewDesc? view)
    {
        try
        {
            return GraphicsViewRecipe.Normalize(texture.Description, view);
        }
        catch (ArgumentException)
        {
            // Legacy engine declarations validate live recipes during recording; reserve an invalid recipe without allocating it.
            return view ?? new();
        }
    }

    private void ValidateExpandedViews()
    {
        var legacy = new HashSet<(object? Invocation, GraphicsPipelineTexture Texture, Lumyte.Graphics.Abstractions.TextureViewDesc View)>();
        foreach (GraphicsPipelinePass pass in _passes)
        {
            if (pass.InvocationIdentity is not null && _contractInvocations.Contains(pass.InvocationIdentity))
            {
                continue;
            }

            foreach (GraphicsPipelineUse use in pass.Uses)
            {
                if (use.Resource is not GraphicsPipelineTexture texture)
                {
                    continue;
                }

                if (use.State is Lumyte.Graphics.Abstractions.TextureState.ColorAttachment or Lumyte.Graphics.Abstractions.TextureState.DepthStencilAttachment)
                {
                    legacy.Add((pass.InvocationIdentity, texture, LegacyView(texture, null)));
                }

                foreach (PipelineShaderBinding binding in use.Bindings ?? [])
                {
                    if (!binding.BorrowedView)
                    {
                        legacy.Add((pass.InvocationIdentity, texture, LegacyView(texture, binding.View)));
                    }
                }

                if (checked(legacy.Count + _declaredViews.Count) > GraphicsViewRecipe.MaximumViews)
                {
                    throw new InvalidOperationException("Expanded plan exceeds the 4096 static view budget before preparation or native allocation.");
                }
            }
        }
    }

    private void ValidateNativeAdmission(GraphicsInvocationAdmission admission)
    {
        foreach (GraphicsNativeInput input in admission.Native.Values)
        {
            if (input.Resource is GraphicsPipelineResource linked)
            {
                CheckResource(linked);
                continue;
            }

            GraphicsPipelineResource? existing = _resources.FirstOrDefault(resource => ReferenceEquals(resource.Allocation, input.Resource));
            if (existing is not null && (existing.InitialState != input.Initial.State || existing.InitialScope != input.Initial.Scope))
            {
                throw new ArgumentException("An existing native input has incompatible initial synchronization.");
            }
        }
    }

    private void ReserveExpanded<TFrame, TOutput>(GraphicsPipelineTemplate<TFrame, TOutput> template)
    {
        GraphicsPipelineTemplate definition = template.Definition;
        int stages = checked(_expandedStages + definition.Passes.Length + 1);
        int resources = checked(_expandedResources + definition.Textures.Length + definition.Storage.Length + template.Views.Count + definition.Passes.Sum(pass => pass.Samplers.Length));
        int accesses = checked(_expandedAccesses + definition.Passes.Sum(pass => checked(pass.Uses.Length + pass.StorageUses.Length + pass.Samplers.Length)));
        int dependencies = checked(_expandedDependencies + definition.Passes.Sum(pass => pass.Dependencies.Length));
        int cpuFields = checked(_expandedCpuFields + template.CpuFields);
        if (stages > 4096 || resources > 65536 || accesses > 262144 || dependencies > 262144 || cpuFields > 4096)
        {
            throw new InvalidOperationException("Expanded input-stage and template declarations exceed the finite plan budget.");
        }

        _expandedStages = stages;
        _expandedResources = resources;
        _expandedAccesses = accesses;
        _expandedDependencies = dependencies;
        _expandedCpuFields = cpuFields;
    }
}
