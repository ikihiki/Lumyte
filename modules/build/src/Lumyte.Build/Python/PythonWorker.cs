using Lumyte.Build.Native;

namespace Lumyte.Build.Python;

/// <summary>Executes a declared Python producer with isolated outputs and explicit artifact inventory.</summary>
public sealed class PythonWorker
{
    /// <summary>Runs only the selected project script; no product registry or nested aggregate build is used.</summary>
    /// <param name="definition">The evaluated Python producer.</param>
    /// <param name="workingDirectory">The isolated producer work directory.</param>
    /// <param name="cancellationToken">The cancellation request.</param>
    public Task<NativeBuildResult> ExecuteAsync(NativeBuildDefinition definition, string workingDirectory, CancellationToken cancellationToken = default)
    {
        if (definition.Kind != "Python") { throw new ArgumentException("PythonWorker requires a Python declaration.", nameof(definition)); }
        return new CommandNativeWorker().ExecuteAsync(definition, workingDirectory, cancellationToken);
    }
}
