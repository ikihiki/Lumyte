using System.Text.Json;
using Lumyte.Build.Native;

namespace Lumyte.Build.Planning;

/// <summary>Maps repository-owned, evaluated build declarations to explicit producer actions.</summary>
public interface IProjectBuildAdapter
{
    /// <summary>Gets the explicit, non-secret MSBuild properties needed by this adapter.</summary>
    IReadOnlyCollection<string> EvaluationPropertyNames => [];

    /// <summary>Gets repository-relative imports whose producers are inactive on this execution host. Active imports still require explicit producers.</summary>
    IReadOnlyCollection<string> InactiveHostImports => [];

    /// <summary>Gets imports whose producers are inactive for the evaluated host and variant.</summary>
    /// <param name="evaluation">The evaluated MSBuild properties and items.</param>
    IReadOnlyCollection<string> GetInactiveImports(JsonElement evaluation) => InactiveHostImports;

    /// <summary>Resolves tools for explicit native declarations without discovering named product projects.</summary>
    /// <param name="declarations">Evaluated tool-specific producer declarations.</param>
    /// <param name="cancellationToken">The cancellation request.</param>
    /// <returns>The same producers bound to prepared tool identities.</returns>
    Task<IReadOnlyList<NativeBuildDefinition>> ResolveDeclaredAsync(IReadOnlyList<NativeBuildDefinition> declarations, CancellationToken cancellationToken)
        => Task.FromResult(declarations);

    /// <summary>Reads evaluated project metadata without invoking the consuming project's build.</summary>
    /// <param name="evaluationRoot">The immutable source tree being evaluated.</param>
    /// <param name="project">The absolute project path within that tree.</param>
    /// <param name="effectiveProperties">The evaluated variant's global properties.</param>
    /// <param name="evaluation">The MSBuild property and item query result.</param>
    /// <param name="cancellationToken">The cancellation request.</param>
    /// <returns>Explicit native, shader, and generated-input producers.</returns>
    Task<IReadOnlyList<NativeBuildDefinition>> ReadAsync(string evaluationRoot, string project,
        IReadOnlyDictionary<string, string> effectiveProperties, JsonElement evaluation, CancellationToken cancellationToken);
}
