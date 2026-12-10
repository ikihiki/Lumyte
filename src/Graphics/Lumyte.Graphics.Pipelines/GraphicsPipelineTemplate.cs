namespace Lumyte.Graphics.Pipelines;

/// <summary>Stores graphics declarations and recipes, never frame allocations or a native compiled plan.</summary>
/// <remarks>Callbacks are borrowed immutable author data. Closing prevents new admissions; admitted instances remain valid.</remarks>
internal sealed class GraphicsPipelineTemplate : IDisposable
{
    private readonly object _gate = new();
    private bool _closed;

    internal GraphicsPipelineTemplate(GraphicsTemplateTexture[] textures, GraphicsTemplatePass.Declaration[] passes, GraphicsTemplateTexture[] outputs, GraphicsPipelineTemplateBuilder.TextureExport[] exports, GraphicsTemplateParameter[] parameters, GraphicsTemplateStorage[] storage, KeyValuePair<GraphicsTemplateStorage, Lumyte.Graphics.Abstractions.BarrierScope>[] storageExports, GraphicsTemplateStorage[]? storageOutputs = null)
    {
        Textures = textures;
        Passes = passes;
        Outputs = outputs;
        Exports = exports;
        Parameters = parameters;
        Storage = storage;
        StorageExports = storageExports;
        StorageOutputs = storageOutputs ?? [];
    }

    /// <summary>Gets the number of analyzed recording stages.</summary>
    public int PassCount => Passes.Length;

    /// <summary>Gets the number of analyzed resource symbols.</summary>
    public int TextureCount => Textures.Length;

    internal GraphicsTemplateTexture[] Textures { get; }

    internal GraphicsTemplatePass.Declaration[] Passes { get; }

    internal GraphicsTemplateTexture[] Outputs { get; }

    internal GraphicsPipelineTemplateBuilder.TextureExport[] Exports { get; }

    internal GraphicsTemplateParameter[] Parameters { get; }

    internal GraphicsTemplateStorage[] Storage { get; }

    internal KeyValuePair<GraphicsTemplateStorage, Lumyte.Graphics.Abstractions.BarrierScope>[] StorageExports { get; }

    internal GraphicsTemplateStorage[] StorageOutputs { get; }

    /// <summary>Closes admission without invalidating consumers which already hold the definition.</summary>
    public void Dispose()
    {
        lock (_gate)
        {
            _closed = true;
        }
    }

    internal void CheckAdmission()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_closed, this);
        }
    }

    internal GraphicsPipelineTemplateInstance Admit(GraphicsPipelineBuilder builder, IReadOnlyDictionary<GraphicsTemplateTexture, GraphicsPipelineTexture> inputs, GraphicsTemplateArguments? arguments)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_closed, this);
            return new(this, builder, inputs, arguments);
        }
    }
}
