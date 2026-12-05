namespace Lumyte.Graphics.Pipelines;

/// <summary>Validates complete static adapter declarations before typed template admission.</summary>
internal static class GraphicsAdapterLowering
{
    internal static GraphicsPipelineTemplate<TFrame, TOutput> Compile<TFrame, TInput, TOutput>(GraphicsAdapterDeclaration<TInput, TOutput> declaration, GraphicsInputStage<TFrame, TInput> inputStage)
    {
        ArgumentNullException.ThrowIfNull(declaration);
        ArgumentNullException.ThrowIfNull(inputStage);
        GraphicsPipelineTemplate definition = declaration.Materialize();
        IReadOnlyDictionary<GraphicsResourceField, object> fields = declaration.Fields();
        GraphicsStageContract<TFrame, TInput> contract = inputStage.Contract;
        if (contract.InputProjection is null)
        {
            throw new ArgumentException("Adapter compilation requires a root acquisition contract.", nameof(contract));
        }

        var native = new Dictionary<GraphicsResourceField, GraphicsLogicalResource>();
        var output = new Dictionary<GraphicsResourceField, GraphicsLogicalResource>();
        var symbols = new HashSet<object>(ReferenceEqualityComparer.Instance);
        foreach (GraphicsResourceOrigin origin in contract.Origins)
        {
            if (!fields.TryGetValue(origin.Output, out object? symbol) || origin.Source is not GraphicsResourceSource.FieldSource source || !source.Input.IsNative || !symbols.Add(symbol) || native.ContainsKey(source.Input))
            {
                throw new ArgumentException("Adapter inputs require an exact one-to-one root field correspondence.", nameof(contract));
            }

            var resource = new GraphicsLogicalResource(declaration, source.Input.Descriptor, symbol);
            native.Add(source.Input, resource);
            output.Add(origin.Output, resource);
        }

        GraphicsTemplateParameter<GraphicsInvocationState> parameter = declaration.Parameter;
        object[] inputs = definition.Textures.Where(texture => texture.IsInput).Cast<object>().Concat(definition.Storage.Where(storage => storage.IsInput)).ToArray();
        if (!symbols.SetEquals(inputs) || native.Count != contract.Input.Fields.OfType<GraphicsResourceField>().Count() || definition.Parameters.Any(value => !ReferenceEquals(value, parameter) && !definition.Storage.Any(storage => storage.IsInput && storage.OwnsBinding(value))))
        {
            throw new ArgumentException("Every adapter input must appear exactly once; extra invocation parameters are not supported.", nameof(contract));
        }

        return new(
            definition,
            parameter,
            frame => ((IGraphicsInputStage<TFrame>)inputStage).Acquire(frame, native, output),
            null,
            (builder, instance) =>
        {
            foreach (GraphicsTemplateTexture texture in definition.Outputs)
            {
                builder.MarkOutput(instance.Texture(texture));
            }

            foreach (GraphicsTemplateStorage storage in definition.StorageOutputs)
            {
                builder.MarkOutput(instance.Storage(storage));
            }
        },
            definition.Passes.SelectMany(pass => pass.Uses).Where(use => use.View is not null || use.State is Lumyte.Graphics.Abstractions.TextureState.ColorAttachment or Lumyte.Graphics.Abstractions.TextureState.DepthStencilAttachment or Lumyte.Graphics.Abstractions.TextureState.Sampled)
                .Select(use => new GraphicsDeclaredView(use.Texture, GraphicsViewRecipe.Normalize(use.Texture.Description, use.View))).Distinct().ToArray(),
            contract.Input.Fields.Count(field => field is not GraphicsResourceField));
    }
}
