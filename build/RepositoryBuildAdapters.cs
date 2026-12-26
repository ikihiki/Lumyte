using System.Text.Json;
using Lumyte.Build.Native;
using Lumyte.Build.Planning;

namespace Lumyte.Build;

/// <summary>Composes repository-specific producer adapters outside the reusable build engine.</summary>
internal sealed class RepositoryBuildAdapters(string canonicalRoot, string dotnetExecutable, bool requirePreparedTools = false) : IProjectBuildAdapter
{
    private readonly IProjectBuildAdapter[] _adapters =
    [
        new ShaderBuildAdapter(canonicalRoot, dotnetExecutable),
    ];
    public IReadOnlyCollection<string> EvaluationPropertyNames => ShaderBuildAdapter.PropertyNames;
    public async Task<IReadOnlyList<NativeBuildDefinition>> ResolveDeclaredAsync(IReadOnlyList<NativeBuildDefinition> declarations, CancellationToken cancellationToken)
    {
        var resolver = new CargoToolchainAdapter(canonicalRoot, requirePreparedTools);
        var cmake = new CMakeToolchainAdapter();
        var python = new PythonToolchainAdapter(canonicalRoot, requirePreparedTools);
        var result = new List<NativeBuildDefinition>();
        foreach (NativeBuildDefinition declaration in declarations)
        {
            NativeBuildDefinition bound = await resolver.ResolveAsync(declaration, cancellationToken).ConfigureAwait(false);
            bound = await python.ResolveAsync(bound, cancellationToken).ConfigureAwait(false);
            result.Add(await cmake.ResolveAsync(bound, cancellationToken).ConfigureAwait(false));
        }
        return result;
    }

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
