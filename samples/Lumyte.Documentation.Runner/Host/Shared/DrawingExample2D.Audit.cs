namespace Lumyte.Documentation.Examples;

/// <summary>Exposes bounded, non-text diagnostic metadata for gallery verification.</summary>
public sealed partial class DrawingExample2D
{
    private Func<IReadOnlyDictionary<string, string?>>? _audit;

    /// <summary>Gets actual surface metadata without exposing editor document contents.</summary>
    public IReadOnlyDictionary<string, string?> AuditSnapshot => _audit?.Invoke() ?? new Dictionary<string, string?>();

    /// <summary>Attaches an optional diagnostic reader owned by the preview.</summary>
    /// <param name="audit">Reads the actual accepted element.</param>
    /// <returns>This example.</returns>
    public DrawingExample2D WithAudit(Func<IReadOnlyDictionary<string, string?>> audit)
    {
        ArgumentNullException.ThrowIfNull(audit);
        _audit = audit;
        return this;
    }
}
