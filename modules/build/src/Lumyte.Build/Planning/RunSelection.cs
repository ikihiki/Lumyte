using System.Collections.Immutable;
using System.IO.Enumeration;
using System.Text.Json;

namespace Lumyte.Build.Planning;

/// <summary>A discovered runnable project, independent of its test or benchmark runner.</summary>
/// <param name="ProjectPath">The canonical repository-relative project path.</param>
/// <param name="Category">The project's discovered execution category.</param>
public sealed record RunCandidate(string ProjectPath, string Category);

/// <summary>Combines category, project, and affected-project selection without invoking a runner.</summary>
public static class RunSelection
{
    /// <summary>Selects the intersection of category, project and optional affected scopes.</summary>
    /// <param name="candidates">Authoritatively discovered runnable projects.</param>
    /// <param name="categories">Case-insensitive category patterns; an empty collection means all.</param>
    /// <param name="projects">Project path, basename, directory or wildcard patterns; empty means all.</param>
    /// <param name="affected">Affected repository-relative projects; null means no affected restriction.</param>
    public static ImmutableArray<RunCandidate> Select(IEnumerable<RunCandidate> candidates,
        IReadOnlyCollection<string> categories, IReadOnlyCollection<string> projects,
        IReadOnlySet<string>? affected = null)
    {
        Validate(categories);
        Validate(projects);
        return candidates.Where(candidate =>
                (categories.Count == 0 || categories.Any(pattern => FileSystemName.MatchesSimpleExpression(pattern, candidate.Category, true)))
                && (projects.Count == 0 || projects.Any(pattern => MatchesProject(pattern, candidate.ProjectPath)))
                && (affected is null || affected.Contains(candidate.ProjectPath)))
            .Distinct().OrderBy(candidate => candidate.ProjectPath, StringComparer.Ordinal)
            .ThenBy(candidate => candidate.Category, StringComparer.Ordinal).ToImmutableArray();
    }

    /// <summary>Reads literal process arguments; never performs shell parsing or interpolation.</summary>
    /// <param name="json">A JSON string array, or null for no additional arguments.</param>
    public static ImmutableArray<string> Arguments(string? json)
    {
        if (json is null) { return []; }
        string[] arguments;
        try { arguments = JsonSerializer.Deserialize<string[]>(json) ?? throw new ArgumentException("Runner arguments must be a JSON array."); }
        catch (JsonException error) { throw new ArgumentException("Runner arguments must be a JSON string array.", nameof(json), error); }
        if (arguments.Any(argument => argument is null || argument.Contains('\0')))
        { throw new ArgumentException("Runner arguments cannot contain null values or NUL characters.", nameof(json)); }
        return arguments.ToImmutableArray();
    }

    /// <summary>Rejects runner arguments that could override the plan's compilation or variant controls.</summary>
    /// <param name="arguments">Literal dotnet test arguments, optionally followed by runsettings after --.</param>
    public static void ValidateTestArguments(IEnumerable<string> arguments)
    {
        foreach (string argument in arguments.TakeWhile(argument => argument != "--"))
        {
            if (argument is null || argument.Contains('\0')) { throw new ArgumentException("Invalid test runner argument."); }
            string option = argument.Split('=', 2)[0];
            if (new[] { "--no-build", "--no-restore", "--project", "--framework", "--runtime", "--configuration", "--output", "--artifacts-path", "-c", "-f", "-r", "-o", "-p", "/p" }.Contains(option, StringComparer.OrdinalIgnoreCase)
                || new[] { "-p:", "/p:", "-property:", "/property:", "-t:", "/t:", "-target:", "/target:" }.Any(prefix => argument.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
            { throw new ArgumentException("Use build selection options, not runner arguments, for " + option); }
        }
    }

    /// <summary>Expands exact selected actions to their prerequisites, rejecting missing or cyclic dependencies.</summary>
    /// <param name="plan">The complete immutable action plan.</param>
    /// <param name="roots">Selected action IDs, normally verification roots.</param>
    public static ImmutableArray<string> Prerequisites(BuildPlan plan, IEnumerable<string> roots)
    {
        var actions = plan.Actions.ToDictionary(action => action.Id, StringComparer.Ordinal);
        var states = new Dictionary<string, int>(StringComparer.Ordinal);
        ImmutableArray<string>.Builder ordered = ImmutableArray.CreateBuilder<string>();
        void Visit(string id)
        {
            if (!actions.TryGetValue(id, out PlannedAction? action)) { throw new InvalidDataException("Unknown selected prerequisite: " + id); }
            if (states.TryGetValue(id, out int state))
            {
                if (state == 1) { throw new InvalidDataException("Selected prerequisite cycle: " + id); }
                return;
            }
            states[id] = 1;
            foreach (string dependency in action.PrerequisiteIds) { Visit(dependency); }
            states[id] = 2;
            ordered.Add(id);
        }
        foreach (string root in roots) { Visit(root); }
        return ordered.ToImmutable();
    }

    private static void Validate(IEnumerable<string> patterns)
    {
        if (patterns.Any(pattern => string.IsNullOrWhiteSpace(pattern) || pattern.Contains('\0')))
        { throw new ArgumentException("Selection patterns cannot be empty or contain NUL characters."); }
    }

    private static bool MatchesProject(string pattern, string project)
    {
        pattern = pattern.Replace('\\', '/');
        if (pattern.StartsWith("./", StringComparison.Ordinal)) { pattern = pattern[2..]; }
        string name = Path.GetFileNameWithoutExtension(project);
        return FileSystemName.MatchesSimpleExpression(pattern, project, false)
            || FileSystemName.MatchesSimpleExpression(pattern, name, false)
            || project.StartsWith(pattern.TrimEnd('/') + "/", StringComparison.Ordinal)
            || string.Equals(project, pattern + ".csproj", StringComparison.Ordinal);
    }
}
