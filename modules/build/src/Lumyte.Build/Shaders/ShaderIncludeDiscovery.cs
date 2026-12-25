namespace Lumyte.Build.Shaders;

/// <summary>Constrains preprocessing to declared search trees so negative discovery is cacheable.</summary>
public static class ShaderIncludeDiscovery
{
    /// <summary>Rejects macro includes, module imports and include paths escaping the bounded search roots.</summary>
    public static void Validate(IEnumerable<string> searchRoots)
    {
        string[] roots = searchRoots.Select(Path.GetFullPath).Distinct(StringComparer.Ordinal).ToArray();
        foreach (string root in roots)
        {
            foreach (string file in Directory.EnumerateFiles(root, "*.slang", SearchOption.AllDirectories))
            {
                foreach (string raw in File.ReadLines(file))
                {
                    string line = raw.TrimStart();
                    if (line.StartsWith("import ", StringComparison.Ordinal) || line.StartsWith("export import ", StringComparison.Ordinal))
                    { throw new InvalidDataException("Cached shader module imports require explicit module discovery."); }
                    if (!line.StartsWith('#')) { continue; }
                    line = line[1..].TrimStart();
                    if (!line.StartsWith("include", StringComparison.Ordinal)) { continue; }
                    string token = line[7..].TrimStart();
                    if (token.Length == 0 || token[0] is not ('"' or '<'))
                    { throw new InvalidDataException("Cached shaders do not support macro include paths."); }
                    int end = token.IndexOf(token[0] == '"' ? '"' : '>', 1);
                    if (end < 0) { throw new InvalidDataException("Malformed shader include."); }
                    string name = token[1..end];
                    string[] candidates = new[] { Path.GetDirectoryName(file)! }.Concat(roots).Select(directory => Path.GetFullPath(name, directory)).ToArray();
                    if (Path.IsPathRooted(name) || candidates.Any(path => !roots.Any(r => path.StartsWith(Path.TrimEndingDirectorySeparator(r) + Path.DirectorySeparatorChar, StringComparison.Ordinal))))
                    { throw new InvalidDataException("Shader include escapes declared search roots: " + name); }
                    if (!candidates.Any(File.Exists)) { throw new InvalidDataException("Shader include is missing from declared search roots: " + name); }
                }
            }
        }
    }
}
