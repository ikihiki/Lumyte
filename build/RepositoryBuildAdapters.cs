using System.Text.Json;
using Lumyte.Build.Native;
using Lumyte.Build.Planning;

namespace Lumyte.Build;

/// <summary>Composes repository-specific producer adapters outside the reusable build engine.</summary>
internal sealed class RepositoryBuildAdapters(string canonicalRoot, string dotnetExecutable, bool requirePreparedTools = false) : IProjectBuildAdapter
{
    private readonly IProjectBuildAdapter[] _adapters =
    [
        new LegacyNativeAdapter(canonicalRoot, dotnetExecutable, requirePreparedTools),
        new ShaderBuildAdapter(canonicalRoot, dotnetExecutable),
    ];
    public IReadOnlyCollection<string> InactiveHostImports => HostNativeImports.Inactive;
    public IReadOnlyCollection<string> GetInactiveImports(JsonElement evaluation) => InactiveHostImports
        .Concat(LegacyNativeInactiveImports.Get(evaluation)).Distinct(StringComparer.Ordinal).ToArray();
    public IReadOnlyCollection<string> EvaluationPropertyNames => LegacyNativeAdapter.PropertyNames.Concat(ShaderBuildAdapter.PropertyNames).Distinct(StringComparer.Ordinal).ToArray();
    public async Task<IReadOnlyList<NativeBuildDefinition>> ReadAsync(string evaluationRoot, string project,
        IReadOnlyDictionary<string, string> effectiveProperties, JsonElement evaluation, CancellationToken cancellationToken)
    {
        var result = new List<NativeBuildDefinition>();
        foreach (IProjectBuildAdapter adapter in _adapters)
        {
            cancellationToken.ThrowIfCancellationRequested();
            result.AddRange(await adapter.ReadAsync(evaluationRoot, project, effectiveProperties, evaluation, cancellationToken).ConfigureAwait(false));
        }
        return result;
    }
}
