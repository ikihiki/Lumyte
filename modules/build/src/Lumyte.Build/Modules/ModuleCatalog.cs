using System.Collections.Immutable;
using System.Xml.Linq;
using Microsoft.VisualStudio.SolutionPersistence.Serializer;

namespace Lumyte.Build.Modules;

/// <summary>Describes a project&apos;s explicit module owner, role, visibility, and reference exceptions.</summary>
/// <param name="Path">The path used by this operation.</param>
/// <param name="ModuleId">The module id used by this operation.</param>
/// <param name="Role">The role used by this operation.</param>
/// <param name="Visibility">The visibility used by this operation.</param>
/// <param name="InternalReferenceExceptions">The internal reference exceptions used by this operation.</param>
public sealed record ModuleProject(string Path, string ModuleId, string Role, string Visibility, ImmutableDictionary<string, string> InternalReferenceExceptions);

/// <summary>Loads module solutions and rejects ambiguous or missing project ownership.</summary>
public sealed class ModuleCatalog
{
    /// <summary>Gets or initializes the projects.</summary>
    public ImmutableDictionary<string, ModuleProject> Projects { get; }
    /// <summary>Gets or initializes the definitions.</summary>
    public ImmutableArray<string> Definitions { get; }
    private ModuleCatalog(Dictionary<string, ModuleProject> projects, List<string> definitions) { Projects = projects.ToImmutableDictionary(StringComparer.Ordinal); Definitions = definitions.ToImmutableArray(); }
    /// <summary>Performs excluded for the build operation.</summary>
    /// <param name="path">The path used by this operation.</param>
    public static bool Excluded(string path) => Excluded(path, excludeTestResults: true);

    internal static bool Excluded(string path, bool excludeTestResults)
    {
        string normalized = "/" + path.Replace('\\', '/').Trim('/') + "/";
        return path.EndsWith(".pyc", StringComparison.OrdinalIgnoreCase) || normalized.Contains("/.fallout/temp/", StringComparison.OrdinalIgnoreCase)
            || normalized.Split('/').Any(p => p.Equals("fixtures", StringComparison.OrdinalIgnoreCase) || excludeTestResults && p.Equals("TestResults", StringComparison.OrdinalIgnoreCase) || p is "bin" or "obj" or "artifacts" or ".git" or "node_modules" or "target" or "__pycache__" or ".pytest_cache" or ".mypy_cache" or ".ruff_cache");
    }
    /// <summary>Performs files for the build operation.</summary>
    /// <param name="root">The repository root used to resolve and validate paths.</param>
    /// <param name="pattern">The pattern used by this operation.</param>
    public static IEnumerable<string> Files(string root, string pattern)
    {
        foreach (string file in Directory.EnumerateFiles(root, pattern))
        {
            yield return file;
        }

        foreach (string? dir in Directory.EnumerateDirectories(root).Where(d => !Excluded(d) && !new DirectoryInfo(d).Attributes.HasFlag(FileAttributes.ReparsePoint)))
        {
            foreach (string file in Files(dir, pattern))
            {
                yield return file;
            }
        }
    }
    /// <summary>Performs load for the build operation.</summary>
    /// <param name="root">The repository root used to resolve and validate paths.</param>
    public static ModuleCatalog Load(string root)
    {
        root = System.IO.Path.GetFullPath(root);
        var projects = new Dictionary<string, ModuleProject>(StringComparer.Ordinal);
        var definitions = new List<string>(); var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (string? file in Files(root, "*.slnx").Order(StringComparer.Ordinal))
        {
            var xml = XDocument.Load(file); XElement? module = xml.Root?.Elements("Properties").SingleOrDefault(p => (string?)p.Attribute("Name") == "Lumyte.Module");
            if (module is null)
            {
                continue;
            }
            // The official serializer is authoritative for supported solution syntax. Read custom
            // property bags from its round-tripped representation, and reject property loss.
            Microsoft.VisualStudio.SolutionPersistence.Model.SolutionModel model;
            try { model = SolutionSerializers.SlnXml.OpenAsync(file, CancellationToken.None).GetAwaiter().GetResult(); }
            catch (Exception error) { throw new InvalidDataException($"Invalid module solution {file}: {error.Message}", error); }
            using var buffer = new MemoryStream();
            SolutionSerializers.SlnXml.SaveAsync(buffer, model, CancellationToken.None).GetAwaiter().GetResult();
            var persisted = XDocument.Parse(System.Text.Encoding.UTF8.GetString(buffer.ToArray()).TrimStart('\uFEFF'));
            static string Bags(XDocument document) => string.Join("\n", document.Descendants("Properties").Where(p => ((string?)p.Attribute("Name"))?.StartsWith("Lumyte.", StringComparison.Ordinal) == true).SelectMany(p => p.Elements("Property").Select(v => $"{(string?)p.Parent?.Attribute("Path")}|{(string?)p.Attribute("Name")}|{(string?)v.Attribute("Name")}|{(string?)v.Attribute("Value")}")).Order(StringComparer.Ordinal));
            if (Bags(xml) != Bags(persisted))
            {
                throw new InvalidDataException($"Solution serializer did not preserve Lumyte properties: {file}");
            }

            xml = persisted; module = xml.Root!.Elements("Properties").Single(p => (string?)p.Attribute("Name") == "Lumyte.Module");
            Dictionary<string, string> settings = Settings(module); if (settings.Keys.Any(k => k is not ("Id" or "SchemaVersion")) || settings.GetValueOrDefault("SchemaVersion") != "1")
            {
                throw new InvalidDataException($"Invalid module schema: {file}");
            }

            string? id = settings.GetValueOrDefault("Id"); if (string.IsNullOrWhiteSpace(id) || !ids.Add(id))
            {
                throw new InvalidDataException($"Missing/duplicate module ID: {file}");
            }

            definitions.Add(file);
            foreach (XElement settingsNode in xml.Descendants("Properties"))
            {
                if (((string?)settingsNode.Attribute("Name")) is string name && name.StartsWith("Lumyte.", StringComparison.Ordinal) && name is not ("Lumyte.Module" or "Lumyte.Project"))
                {
                    throw new InvalidDataException($"Unknown setting {name}: {file}");
                }
            }

            foreach (XElement node in xml.Descendants("Project"))
            {
                string path = System.IO.Path.GetFullPath((string?)node.Attribute("Path") ?? throw new InvalidDataException("Missing project path"), System.IO.Path.GetDirectoryName(file)!);
                if (!path.StartsWith(root + System.IO.Path.DirectorySeparatorChar, StringComparison.Ordinal) || Excluded(System.IO.Path.GetRelativePath(root, path)) || !File.Exists(path))
                {
                    throw new InvalidDataException($"Invalid module project: {path}");
                }

                XElement? props = node.Elements("Properties").SingleOrDefault(p => (string?)p.Attribute("Name") == "Lumyte.Project"); Dictionary<string, string> values = props is null ? new Dictionary<string, string>() : Settings(props);
                string role = values.GetValueOrDefault("Role", "Library"); string visibility = values.GetValueOrDefault("Visibility", "Internal");
                if (role is not ("Library" or "Contract" or "Facade" or "Test" or "Sample" or "Benchmark" or "Tool") || visibility is not ("Public" or "Internal"))
                {
                    throw new InvalidDataException($"Invalid role/visibility: {path}");
                }

                ImmutableDictionary<string, string>.Builder exceptions = ImmutableDictionary.CreateBuilder<string, string>(StringComparer.Ordinal);
                foreach ((string? key, string? value) in values)
                {
                    if (key is "Role" or "Visibility")
                    {
                        continue;
                    }

                    if (!key.StartsWith("AllowInternalReference:", StringComparison.Ordinal) || string.IsNullOrWhiteSpace(value))
                    {
                        throw new InvalidDataException($"Invalid project setting {key}: {path}");
                    }

                    exceptions.Add(System.IO.Path.GetFullPath(key[23..], System.IO.Path.GetDirectoryName(file)!), value);
                }
                if (!projects.TryAdd(path, new(path, id, role, visibility, exceptions.ToImmutable())))
                {
                    throw new InvalidDataException($"Duplicate ownership: {path}");
                }
            }
        }
        if (definitions.Count == 0)
        {
            throw new InvalidDataException("No module definitions found");
        }

        foreach (string? project in Files(root, "*.*proj").Where(p => p.EndsWith(".csproj", StringComparison.Ordinal) || p.EndsWith(".fsproj", StringComparison.Ordinal) || p.EndsWith(".vbproj", StringComparison.Ordinal)))
        {
            if (!projects.ContainsKey(project))
            {
                throw new InvalidDataException($"Unowned project: {project}");
            }
        }

        return new(projects, definitions);
    }
    private static Dictionary<string, string> Settings(XElement node) => node.Elements("Property").ToDictionary(p => (string?)p.Attribute("Name") ?? throw new InvalidDataException("Missing property name"), p => (string?)p.Attribute("Value") ?? throw new InvalidDataException("Missing property value"), StringComparer.Ordinal);
}

/// <summary>Checks evaluated project references against public module boundaries.</summary>
public static class BoundaryValidator
{
    /// <summary>Performs validate for the build operation.</summary>
    /// <param name="catalog">The catalog used by this operation.</param>
    /// <param name="references">The references used by this operation.</param>
    /// <param name="requireCompleteGraph">Whether absent projects must also have their exception declarations validated.</param>
    public static void Validate(ModuleCatalog catalog, IReadOnlyDictionary<string, IReadOnlyCollection<string>> references, bool requireCompleteGraph = true)
    {
        IReadOnlyList<string> violations = GetViolations(catalog, references, requireCompleteGraph);
        if (violations.Count > 0)
        {
            throw new InvalidDataException(string.Join("\n", violations));
        }
    }
    /// <summary>Performs get violations for the build operation.</summary>
    /// <param name="catalog">The catalog used by this operation.</param>
    /// <param name="references">The references used by this operation.</param>
    /// <param name="requireCompleteGraph">Whether absent projects must also have their exception declarations validated.</param>
    public static IReadOnlyList<string> GetViolations(ModuleCatalog catalog, IReadOnlyDictionary<string, IReadOnlyCollection<string>> references, bool requireCompleteGraph = true)
    {
        var violations = new List<string>();
        foreach (ModuleProject project in catalog.Projects.Values)
        {
            if (!references.TryGetValue(project.Path, out IReadOnlyCollection<string>? r) && !requireCompleteGraph) { continue; }
            IReadOnlyCollection<string> refs = r ?? [];
            foreach (string exception in project.InternalReferenceExceptions.Keys)
            {
                if (!refs.Contains(exception) || !catalog.Projects.TryGetValue(exception, out ModuleProject? target) || target.ModuleId == project.ModuleId || IsPublic(target) || project.Role is "Test" or "Sample")
                {
                    violations.Add($"Unnecessary/unknown reference exception: {project.Path} -> {exception}");
                }
            }
            foreach (string reference in refs)
            {
                if (!catalog.Projects.TryGetValue(reference, out ModuleProject? target)) { violations.Add($"Unowned dependency: {project.Path} -> {reference}"); continue; }
                if (project.ModuleId == "build" && target.ModuleId != "build")
                {
                    violations.Add($"Build engine cannot reference products: {reference}");
                }

                if (target.ModuleId != project.ModuleId && !IsPublic(target) && project.Role is not ("Test" or "Sample") && !project.InternalReferenceExceptions.ContainsKey(reference))
                {
                    violations.Add($"Internal reference forbidden ({project.Role}): {project.Path} -> {reference} ({target.Role})");
                }
            }
        }
        return violations.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
    }
    private static bool IsPublic(ModuleProject p) => p.Visibility == "Public" && p.Role is "Contract" or "Facade" or "Library";
}
