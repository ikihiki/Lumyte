using System.Collections.Immutable;

namespace Lumyte.Build.Planning;

/// <summary>Describes an evaluated project variant for repository architecture verification.</summary>
/// <param name="Id">The unique project and property-variant identity.</param>
/// <param name="Project">The repository-relative project path.</param>
/// <param name="IsTest">Whether MSBuild classifies the variant as a test project.</param>
/// <param name="Category">The evaluated test category, defaulting to Cpu.</param>
/// <param name="Dependencies">Resolved project-variant identities, including conditional references.</param>
public sealed record BoundaryProject(string Id, string Project, bool IsTest, string Category, ImmutableArray<string> Dependencies);
