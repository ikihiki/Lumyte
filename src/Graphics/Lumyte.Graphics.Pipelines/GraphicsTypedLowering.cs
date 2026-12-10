namespace Lumyte.Graphics.Pipelines;

internal static class GraphicsTypedLowering
{
    internal static void Access(GraphicsTemplatePass pass, object symbol, GraphicsResourceAccess access)
    {
        if (symbol is GraphicsTemplateTexture texture)
        {
            pass.UseCombinedTexture(texture, access.State, access.Scope, access.Discard);
        }
        else
        {
            var storage = (GraphicsTemplateStorage)symbol;
            pass.UseStorage(storage, access.Scope, access.Range.Offset, access.Range.Count ?? storage.Count, access.Discard, registerReference: false);
        }
    }
}
