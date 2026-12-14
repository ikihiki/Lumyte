using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Pipelines;

internal static class GraphicsContractValidation
{
    internal static void Access(GraphicsResourceAccess access, bool export = false)
    {
        GraphicsPipelineValidation.Scope(access.Scope, true);
        bool writes = GraphicsPipelineValidation.IsWrite(access.Scope);
        if (!export && ((access.Kind == GraphicsAccessKind.Read && writes) || ((access.Kind is GraphicsAccessKind.Write or GraphicsAccessKind.ReadWrite) && !writes) || (access.Discard && !writes)))
        {
            throw new ArgumentException("Access kind conflicts with its synchronization scope.");
        }

        var builder = new GraphicsPipelineTemplateBuilder();
        object symbol = access.Field.Descriptor.Declare(builder, access.Field.Name, export);
        GraphicsTemplatePass pass = builder.AddPass("validate-access", _ => { });
        if (symbol is GraphicsTemplateTexture texture)
        {
            if (export)
            {
                builder.ExportTexture(texture, access.State, access.Scope);
                return;
            }

            if (access.Range.Count is not null)
            {
                throw new ArgumentException("Texture access cannot use an element range.");
            }

            if (access.Range.View is { } view)
            {
                _ = GraphicsViewRecipe.Normalize(texture.Description, view);
                if (access.State == TextureState.Sampled)
                {
                    if (access.Discard)
                    {
                        throw new ArgumentException("Sampled view cannot discard contents.");
                    }

                    pass.UseTextureView(texture, view, access.Scope);
                }
                else
                {
                    pass.UseTexture(texture, access.State, access.Scope, access.Discard);
                }
            }
            else
            {
                pass.UseTexture(texture, access.State, access.Scope, access.Discard);
            }
        }
        else
        {
            var storage = (GraphicsTemplateStorage)symbol;
            if (access.State != TextureState.Undefined || access.Range.View is not null)
            {
                throw new ArgumentException("Buffer access cannot use a texture state or view.");
            }

            storage.ValidateUse(access.Range.Offset, access.Range.Count ?? storage.Count, access.Scope, access.Discard);
        }
    }

    internal static GraphicsResourceAccess ReferenceAccess(GraphicsReferenceRequirement.ResourceReference reference, IReadOnlyList<GraphicsResourceAccess> accesses)
    {
        foreach (GraphicsResourceAccess access in accesses)
        {
            if (!ReferenceEquals(access.Field, reference.Field) || (access.Scope.Access & (ResourceAccess.ShaderRead | ResourceAccess.ShaderWrite)) == 0)
            {
                continue;
            }

            if (reference.Field.Descriptor.Recipe is TextureDesc texture)
            {
                if (access.State == TextureState.Sampled && reference.Range.View is { } requested && (access.Range.View is null || GraphicsViewRecipe.Normalize(texture, access.Range.View) == GraphicsViewRecipe.Normalize(texture, requested)))
                {
                    return access;
                }
            }
            else if (reference.Range.View is null && access.Range.View is null && reference.Range.Offset >= access.Range.Offset)
            {
                var declarations = new GraphicsPipelineTemplateBuilder();
                var storage = (GraphicsTemplateStorage)reference.Field.Descriptor.Declare(declarations, "reference-range", false);
                ulong end = checked(reference.Range.Offset + (reference.Range.Count ?? storage.Count));
                ulong limit = checked(access.Range.Offset + (access.Range.Count ?? storage.Count));
                if (end <= limit)
                {
                    return access;
                }
            }
        }

        throw new ArgumentException("A reference requires a declared shader access covering its exact static range.");
    }

    internal static void Reference(GraphicsReferenceRequirement.ResourceReference reference, BarrierScope scope)
    {
        var builder = new GraphicsPipelineTemplateBuilder();
        object symbol = reference.Field.Descriptor.Declare(builder, reference.Field.Name, false);
        if (symbol is GraphicsTemplateTexture texture)
        {
            if (reference.Range.View is null)
            {
                throw new ArgumentException("Texture reference requires an exact view.");
            }

            builder.AddPass("validate-reference", _ => { }).UseTextureView(texture, reference.Range.View, new(PipelineStage.FragmentShader, ResourceAccess.ShaderRead));
        }
        else
        {
            var storage = (GraphicsTemplateStorage)symbol;
            storage.ValidateUse(reference.Range.Offset, reference.Range.Count ?? storage.Count, scope, false);
        }
    }
}
