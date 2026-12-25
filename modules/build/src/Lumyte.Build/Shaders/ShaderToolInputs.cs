namespace Lumyte.Build.Shaders;

/// <summary>Discovers only bounded private tool roots, never the executable's arbitrary parent tree.</summary>
public static class ShaderToolInputs
{
    /// <summary>Returns explicit runtime/tool inputs; global Slang installs require an explicit closure.</summary>
    public static string[] Discover(string dotnet, string compiler, IEnumerable<string>? explicitInputs = null, string? canonicalRoot = null)
    {
        var result = new HashSet<string>(StringComparer.Ordinal) { dotnet, compiler, Path.GetDirectoryName(typeof(object).Assembly.Location)! };
        string[] declared = explicitInputs?.Where(p => !string.IsNullOrWhiteSpace(p)).ToArray() ?? [];
        foreach (string input in declared)
        {
            string full = Path.GetFullPath(input);
            if (!File.Exists(full) && !Directory.Exists(full)) { throw new FileNotFoundException("Declared shader tool input is missing.", full); }
            if (Directory.Exists(full) && IsGlobal(full)) { throw new InvalidDataException("Unbounded shader tool directory is forbidden: " + full); }
            result.Add(full);
        }
        string binaryDirectory = Path.GetDirectoryName(compiler)!;
        string prefix = Path.GetDirectoryName(binaryDirectory)!;
        if (Path.GetFileName(binaryDirectory) == "bin" && !IsGlobal(prefix) && Directory.Exists(Path.Combine(prefix, "lib")))
        {
            string lib = Path.Combine(prefix, "lib");
            if (Directory.EnumerateFiles(lib, "*", SearchOption.AllDirectories)
                .Concat(Directory.EnumerateFiles(binaryDirectory, "*", SearchOption.AllDirectories)).Take(4097).Count() > 4096)
            {
                throw new InvalidDataException("Shader SDK closure is too large; provide explicit tool files.");
            }
            result.Add(lib);
            // Windows Slang distributions place runtime and DXC DLLs beside slangc.exe.
            // Bind the private bin inventory as well, including newly introduced plugins.
            result.Add(binaryDirectory);

        }
        else if (declared.Length == 0)
        {
            throw new InvalidDataException("A global/custom Slang installation requires explicit LumyteShaderToolInputs; no parent-directory scan is allowed.");
        }
        var search = new List<string>();
        if (canonicalRoot is not null) { search.Add(Path.Combine(canonicalRoot, "artifacts", "dev-env", "dxc", "lib")); }
        foreach (string variable in new[] { "LD_LIBRARY_PATH", "DYLD_LIBRARY_PATH" })
        {
            search.AddRange((Environment.GetEnvironmentVariable(variable) ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries));
        }
        foreach (string directory in search.Distinct(StringComparer.Ordinal).Where(Directory.Exists))
        {
            // Bind exact plugin files, never a recursive system-library directory.
            foreach (string pattern in new[] { "*dxcompiler*", "*dxil*" })
            {
                foreach (string file in Directory.EnumerateFiles(directory, pattern, SearchOption.TopDirectoryOnly))
                { result.Add(Path.GetFullPath(file)); }
            }
        }
        if (OperatingSystem.IsLinux())
        {
            var pending = new Queue<string>(result.Where(File.Exists).Concat(result.Where(d => Directory.Exists(d) && d != Path.GetDirectoryName(typeof(object).Assembly.Location)!).SelectMany(d => Directory.EnumerateFiles(d, "*.so*", SearchOption.AllDirectories))));
            var inspected = new HashSet<string>(StringComparer.Ordinal);
            while (pending.TryDequeue(out string? file))
            {
                string actual = new FileInfo(file).ResolveLinkTarget(true)?.FullName ?? file;
                if (!inspected.Add(actual)) { continue; }
                if (inspected.Count > 2048) { throw new InvalidDataException("Shader dynamic dependency closure is too large."); }
                using (FileStream stream = File.OpenRead(actual))
                {
                    byte[] header = new byte[4];
                    if (stream.Read(header) != 4 || !header.SequenceEqual(new byte[] { 127, 69, 76, 70 })) { continue; }
                }
                string dependencies = Native.NativeProcess.RunAsync("/usr/bin/ldd", [actual], Path.GetDirectoryName(actual)!).GetAwaiter().GetResult();
                foreach (string line in dependencies.Split('\n'))
                {
                    if (line.Contains("=> not found", StringComparison.Ordinal)) { throw new InvalidDataException("Shader dynamic dependency is unresolved: " + line.Trim()); }
                    string entry = line.Contains("=>", StringComparison.Ordinal) ? line.Split("=>", 2)[1].TrimStart() : line.TrimStart();
                    string dependency = entry.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
                    if (!Path.IsPathRooted(dependency) || !File.Exists(dependency)) { continue; }
                    string resolved = new FileInfo(dependency).ResolveLinkTarget(true)?.FullName ?? dependency;
                    if (result.Add(resolved)) { pending.Enqueue(resolved); }
                }
            }
        }
        return result.Order(StringComparer.Ordinal).ToArray();
    }

    /// <summary>Requires DXIL's dynamically loaded compiler plugin to be explicitly bound.</summary>
    public static void ValidateDxil(IEnumerable<string> inputs)
    {
        bool found = inputs.Any(input => File.Exists(input)
            ? Path.GetFileName(input).Contains("dxcompiler", StringComparison.OrdinalIgnoreCase)
            : Directory.Exists(input) && Directory.EnumerateFiles(input, "*dxcompiler*", SearchOption.AllDirectories).Any());
        if (!found) { throw new InvalidDataException("DXC plugin is missing. Run the repository SDK/DXC environment setup, or declare an existing plugin in LumyteShaderToolInputs."); }
    }

    static bool IsGlobal(string directory) => new[] { "/", "/usr", "/usr/bin", "/usr/lib", "/usr/local", "/usr/local/bin", "/usr/local/lib", "/opt", "/bin", "/lib", "/lib64" }.Contains(Path.TrimEndingDirectorySeparator(directory), StringComparer.Ordinal);
}
