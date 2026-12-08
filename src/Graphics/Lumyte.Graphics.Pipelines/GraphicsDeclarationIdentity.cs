namespace Lumyte.Graphics.Pipelines;

// A full typed topology key. Hashes only select a bucket; equality checks every component.
internal sealed class GraphicsDeclarationIdentity : IEquatable<GraphicsDeclarationIdentity>
{
    private readonly object _scope;
    private readonly object[] _declarations;
    private readonly int _hash;

    internal GraphicsDeclarationIdentity(object scope, object[] declarations)
    {
        _scope = scope;
        _declarations = declarations;
        HashCode hash = default;
        hash.Add(scope);
        foreach (object declaration in declarations)
        {
            hash.Add(declaration);
        }

        _hash = hash.ToHashCode();
    }

    public bool Equals(GraphicsDeclarationIdentity? other) => other is not null && Equals(_scope, other._scope) && _declarations.SequenceEqual(other._declarations);

    public override bool Equals(object? obj) => obj is GraphicsDeclarationIdentity other && Equals(other);

    public override int GetHashCode() => _hash;
}
