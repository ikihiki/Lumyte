namespace Lumyte.Graphics.Pipelines;

/// <summary>Copies complete static adapter topology before crossing the lowering boundary.</summary>
/// <typeparam name="TInput">The logical input payload type.</typeparam>
/// <typeparam name="TOutput">The adapter's returned output type.</typeparam>
internal sealed class GraphicsAdapterDeclaration<TInput, TOutput>
{
    private readonly GraphicsTemplateTexture[] _textures;
    private readonly GraphicsTemplatePass.Declaration[] _passes;
    private readonly GraphicsTemplateTexture[] _outputs;
    private readonly GraphicsPipelineTemplateBuilder.TextureExport[] _exports;
    private readonly GraphicsTemplateParameter[] _parameters;
    private readonly GraphicsTemplateStorage[] _storage;
    private readonly GraphicsTemplateStorage[] _storageOutputs;
    private readonly KeyValuePair<GraphicsTemplateStorage, Lumyte.Graphics.Abstractions.BarrierScope>[] _storageExports;
    private readonly IReadOnlyDictionary<GraphicsResourceField, object> _fields;

    internal GraphicsAdapterDeclaration(GraphicsPipelineTemplate snapshot, GraphicsTemplateParameter<GraphicsInvocationState> parameter, IReadOnlyDictionary<GraphicsResourceField, object> fields)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(parameter);
        ArgumentNullException.ThrowIfNull(fields);
        if (snapshot.Textures.Length + snapshot.Storage.Length > 65536 || snapshot.Passes.Length > 4096 || fields.Count > 65536)
        {
            throw new ArgumentException("Adapter declaration budget exceeded.");
        }

        // Compile already detached every metadata array from the now-closed author.
        // Share that frozen owner; only caller-owned field correspondence needs a copy.
        _textures = snapshot.Textures;
        _passes = snapshot.Passes;
        _outputs = snapshot.Outputs;
        _exports = snapshot.Exports;
        _parameters = snapshot.Parameters;
        _storage = snapshot.Storage;
        _storageOutputs = snapshot.StorageOutputs;
        _storageExports = snapshot.StorageExports;
        _fields = new System.Collections.ObjectModel.ReadOnlyDictionary<GraphicsResourceField, object>(new Dictionary<GraphicsResourceField, object>(fields));
        Parameter = parameter;
    }

    internal GraphicsTemplateParameter<GraphicsInvocationState> Parameter { get; }

    internal GraphicsPipelineTemplate Materialize() => new(_textures, _passes, _outputs, _exports, _parameters, _storage, _storageExports, _storageOutputs);

    internal IReadOnlyDictionary<GraphicsResourceField, object> Fields() => _fields;
}
