namespace Lumyte.Graphics.Validation;

/// <summary>Provides an immutable dependency snapshot including unwritten ranges for command-local validation.</summary>
internal interface IValidationShaderDependencySource
{
    /// <summary>Gets the current whole-allocation revision; individual reads validate only their selected range.</summary>
    ValidationShaderDependencies DependencySnapshot { get; }
}
