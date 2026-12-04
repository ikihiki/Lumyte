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
    private readonly KeyValuePair<GraphicsTemplateStorage, Lumyte.Graphics.Abstractions.BarrierScope>[] _storageExports;
    private readonly KeyValuePair<GraphicsResourceField, object>[] _fields;

    internal GraphicsAdapterDeclaration(GraphicsPipelineTemplate snapshot, GraphicsTemplateParameter<GraphicsInvocationState> parameter, IReadOnlyDictionary<GraphicsResourceField, object> fields)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(parameter);
        ArgumentNullException.ThrowIfNull(fields);
        if (snapshot.Textures.Length + snapshot.Storage.Length > 65536 || snapshot.Passes.Length > 4096 || fields.Count > 65536)
        {
            throw new ArgumentException("Adapter declaration budget exceeded.");
        }

        _textures = snapshot.Textures.ToArray();
        _passes = snapshot.Passes.Select(pass => pass with
        {
            Uses = pass.Uses.ToArray(),
            Dependencies = pass.Dependencies.ToArray(),
            Samplers = pass.Samplers.ToArray(),
            StorageUses = pass.StorageUses.ToArray(),
        }).ToArray();
        _outputs = snapshot.Outputs.ToArray();
        _exports = snapshot.Exports.ToArray();
        _parameters = snapshot.Parameters.ToArray();
        _storage = snapshot.Storage.ToArray();
        _storageExports = snapshot.StorageExports.ToArray();
        _fields = fields.ToArray();
        Parameter = parameter;
    }

    internal GraphicsTemplateParameter<GraphicsInvocationState> Parameter { get; }

    internal GraphicsPipelineTemplate Materialize() => new(_textures.ToArray(), _passes.Select(pass => pass with { Uses = pass.Uses.ToArray(), Dependencies = pass.Dependencies.ToArray(), Samplers = pass.Samplers.ToArray(), StorageUses = pass.StorageUses.ToArray() }).ToArray(), _outputs.ToArray(), _exports.ToArray(), _parameters.ToArray(), _storage.ToArray(), _storageExports.ToArray());

    internal IReadOnlyDictionary<GraphicsResourceField, object> Fields() => _fields.ToDictionary(pair => pair.Key, pair => pair.Value);
}
