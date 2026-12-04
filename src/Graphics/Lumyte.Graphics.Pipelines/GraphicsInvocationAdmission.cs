namespace Lumyte.Graphics.Pipelines;

internal sealed class GraphicsInvocationAdmission
{
    internal GraphicsInvocationAdmission(GraphicsInvocationState state, IReadOnlyDictionary<GraphicsLogicalResource, GraphicsNativeInput> native)
    {
        State = state;
        Native = native;
        foreach (IGrouping<object, KeyValuePair<GraphicsLogicalResource, GraphicsNativeInput>> aliases in native.GroupBy(pair => pair.Value.Resource, ReferenceEqualityComparer.Instance))
        {
            KeyValuePair<GraphicsLogicalResource, GraphicsNativeInput> first = aliases.First();
            if (aliases.Any(pair => pair.Value.Initial != first.Value.Initial || !pair.Key.Descriptor.Compatible(first.Key.Descriptor)))
            {
                throw new ArgumentException("Aliased inputs require identical descriptors and initial synchronization.");
            }
        }
    }

    internal GraphicsInvocationState State { get; }

    internal IReadOnlyDictionary<GraphicsLogicalResource, GraphicsNativeInput> Native { get; }

    internal void Validate(GraphicsPipelineTemplate template)
    {
        var inputs = Native.Where(pair => pair.Key.Symbol is GraphicsTemplateTexture).ToDictionary(pair => (GraphicsTemplateTexture)pair.Key.Symbol, pair => pair.Value.Resource);
        foreach (GraphicsTemplatePass.Declaration pass in template.Passes)
        {
            foreach (IGrouping<object, GraphicsTemplatePass.TextureUse> aliases in pass.Uses.Where(use => inputs.ContainsKey(use.Texture)).GroupBy(use => inputs[use.Texture], ReferenceEqualityComparer.Instance))
            {
                if (aliases.Any(use => use.State != aliases.First().State))
                {
                    throw new ArgumentException("Aliased input fields require one texture state per stage.");
                }
            }
        }
    }
}
