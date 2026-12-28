using System.Collections.Immutable;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Lumyte.Build.Artifacts;
using Lumyte.Build.Modules;

namespace Lumyte.Build.Stages;

/// <summary>Declares the complete content identity and isolated outputs of one build operation.</summary>
/// <param name="Id">The semantic operation name and version.</param>
/// <param name="InputFiles">Explicit input files, including external tool binaries and absent optional files.</param>
/// <param name="OutputDirectories">Repository-relative, isolated output directories.</param>
/// <param name="Properties">Evaluated operation arguments and non-secret toolchain identities.</param>
public sealed record CachedBuildStage(string Id, IReadOnlyList<string> InputFiles, IReadOnlyList<string> OutputDirectories, IReadOnlyDictionary<string, string> Properties)
{
    /// <summary>Gets source directories whose membership participates in the key, excluding generated subdirectories.</summary>
    public IReadOnlyList<string> InputDirectories { get; init; } = [];
    /// <summary>Gets complete immutable tool or prepared-artifact payload directories, including nested bin, obj, and package files.</summary>
    public IReadOnlyList<string> ToolDirectories { get; init; } = [];
    /// <summary>Gets SDK tool payloads excluding only transient cache/temp/VCS directories and Python bytecode.</summary>
    public IReadOnlyList<string> SdkToolDirectories { get; init; } = [];
    /// <summary>Gets environment variable names; only presence and value hashes are persisted.</summary>
    public IReadOnlyList<string> EnvironmentNames { get; init; } = [];
}

/// <summary>Executes cacheable build stages with keyed exclusion and complete-output restoration.</summary>
public sealed class BuildStageCache(string repositoryRoot, string? cacheRoot = null)
{
    private readonly string _root = Path.GetFullPath(repositoryRoot);
    private readonly string _cache = Path.GetFullPath(cacheRoot ?? Path.Combine(repositoryRoot, "artifacts/build/cache"));
    private static readonly AsyncLocal<ImmutableHashSet<string>?> _active = new();
    private static readonly AsyncLocal<ImmutableHashSet<string>?> _activeOutputs = new();
    /// <summary>Computes an operation key from declared inputs, environment, tools, and implementation.</summary>
    /// <param name="stage">The complete stage declaration.</param>
    /// <returns>The SHA-256 content identity.</returns>
    public string GetKey(CachedBuildStage stage)
    {
        Validate(stage);
        var files = stage.InputFiles.Select(path => Path.GetFullPath(path, _root)).ToHashSet(StringComparer.Ordinal);
        foreach (string directory in stage.InputDirectories) { AddDirectory(directory, true, false); }
        foreach (string directory in stage.ToolDirectories) { AddDirectory(directory, false, false); }
        foreach (string directory in stage.SdkToolDirectories) { AddDirectory(directory, false, true); }
        void AddDirectory(string directory, bool excludeGenerated, bool excludeSdkCaches)
        {
            string full = Path.GetFullPath(directory, _root);
            if (!Directory.Exists(full)) { throw new DirectoryNotFoundException("Declared stage input directory is missing: " + directory); }
            Visit(full, full, excludeGenerated, excludeSdkCaches);
        }
        void Visit(string directory, string inputRoot, bool excludeGenerated, bool excludeSdkCaches)
        {
            foreach (string entry in Directory.EnumerateFileSystemEntries(directory).Order(StringComparer.Ordinal))
            {
                if (excludeSdkCaches && (Directory.Exists(entry) && Path.GetFileName(entry) is "cache" or ".cache" or "__pycache__" or "tmp" or "temp" or ".git"
                    || Path.GetExtension(entry).Equals(".pyc", StringComparison.OrdinalIgnoreCase)
                    || Path.GetExtension(entry).Equals(".pyo", StringComparison.OrdinalIgnoreCase))) { continue; }
                string relative = Path.GetRelativePath(_root, entry).Replace('\\', '/');
                if (!relative.StartsWith("../", StringComparison.Ordinal) && ((excludeGenerated && ModuleCatalog.Excluded(Path.GetRelativePath(inputRoot, entry).Replace('\\', '/'))) || stage.OutputDirectories.Any(output => relative == output || relative.StartsWith(output + "/", StringComparison.Ordinal)))) { continue; }
                if (Directory.Exists(entry))
                {
                    if (new DirectoryInfo(entry).LinkTarget is not null) { throw new InvalidDataException("Stage directory symlinks must be declared as explicit tool inputs."); }
                    Visit(entry, inputRoot, excludeGenerated, excludeSdkCaches);
                }
                else { files.Add(entry); }
            }
        }
        string Identity(string path)
        {
            string relative = Path.GetRelativePath(_root, path).Replace('\\', '/');
            return relative.StartsWith("../", StringComparison.Ordinal) ? Path.GetFullPath(path).Replace('\\', '/') : relative;
        }
        var inputs = files.Order(StringComparer.Ordinal).Select(file => new
        {
            Path = Identity(file),
            Hash = File.Exists(file) ? ArtifactPaths.Hash(file) : null,
            Mode = !OperatingSystem.IsWindows() && File.Exists(file) ? (int?)File.GetUnixFileMode(file) : null
        }).ToArray();
        var environment = stage.EnvironmentNames.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).Select(name =>
        {
            string? value = Environment.GetEnvironmentVariable(name);
            return new { Name = name, Present = value is not null, Hash = value is null ? null : Hash(value) };
        }).ToArray();
        return Hash(JsonSerializer.Serialize(new
        {
            Version = "build-stage-v1",
            stage.Id,
            Engine = ArtifactPaths.Hash(typeof(BuildStageCache).Assembly.Location),
            Host = RuntimeInformation.RuntimeIdentifier,
            Properties = stage.Properties.OrderBy(p => p.Key, StringComparer.Ordinal),
            Outputs = stage.OutputDirectories.Order(StringComparer.Ordinal),
            Inputs = inputs,
            Environment = environment
        }));
    }
    /// <summary>Restores an exact artifact, or runs and caches a successful operation.</summary>
    /// <param name="stage">The stage declaration.</param>
    /// <param name="build">The leaf operation, never another invocation of the same stage.</param>
    /// <param name="cancellationToken">The cancellation request.</param>
    /// <param name="requireCached">Forbids executing the operation on a cache miss.</param>
    /// <returns>True when restored from cache; false when built.</returns>
    public async Task<bool> ExecuteAsync(CachedBuildStage stage, Func<CancellationToken, Task> build, CancellationToken cancellationToken = default, bool requireCached = false)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string key = GetKey(stage);
        ImmutableHashSet<string> previous = _active.Value ?? ImmutableHashSet<string>.Empty;
        if (previous.Contains(key)) { throw new InvalidOperationException("Recursive cached build stage: " + stage.Id); }
        ImmutableHashSet<string> previousOutputs = _activeOutputs.Value ?? ImmutableHashSet<string>.Empty;
        string[] outputs = stage.OutputDirectories.Select(output => Path.TrimEndingDirectorySeparator(ArtifactPaths.Resolve(_root, output))).Order(StringComparer.Ordinal).ToArray();
        StringComparison comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (outputs.Any(output => previousOutputs.Any(active => output.Equals(active, comparison) || output.StartsWith(active + Path.DirectorySeparatorChar, comparison) || active.StartsWith(output + Path.DirectorySeparatorChar, comparison))))
        {
            throw new InvalidOperationException("Nested cached stages cannot own overlapping outputs.");
        }
        _active.Value = previous.Add(key);
        _activeOutputs.Value = previousOutputs.Union(outputs);
        try
        {
            var store = new ArtifactStore(_root, _cache);
            string locks = ArtifactPaths.Resolve(_cache, "stage-locks");
            Directory.CreateDirectory(locks);
            FileStream? lease = null;
            while (lease is null)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try { lease = new FileStream(ArtifactPaths.Resolve(_cache, "stage-locks/" + key + ".lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
                catch (IOException) { await Task.Delay(50, cancellationToken); }
            }
            using (lease)
            using (IDisposable outputLeases = await AcquireOutputsAsync(outputs, cancellationToken))
            {
                if (GetKey(stage) != key) { throw new InvalidDataException("Build inputs changed while waiting for the cache lock."); }
                if (store.TryRestore(key, stage.OutputDirectories, out _))
                {
                    Console.WriteLine("Stage cache hit: " + stage.Id + " " + key);
                    return true;
                }
                if (requireCached) { throw new InvalidOperationException("Required cached build stage is missing: " + stage.Id); }
                Console.WriteLine("Execute stage: " + stage.Id + " " + key);
                await build(cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                if (GetKey(stage) != key) { throw new InvalidDataException("Build inputs changed during execution; result was not cached."); }
                store.Save(store.Capture(key, stage.OutputDirectories));
                return false;
            }
        }
        finally { _active.Value = previous; _activeOutputs.Value = previousOutputs; }
    }
    private async Task<IDisposable> AcquireOutputsAsync(string[] outputs, CancellationToken token)
    {
        var leases = new List<FileStream>();
        try
        {
            foreach (string output in outputs)
            {
                string identity = OperatingSystem.IsWindows() ? output.ToUpperInvariant() : output;
                string lockFile = ArtifactPaths.Resolve(_cache, "stage-locks/output-" + Hash(identity) + ".lock");
                FileStream? lease = null;
                while (lease is null)
                {
                    token.ThrowIfCancellationRequested();
                    try { lease = new FileStream(lockFile, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
                    catch (IOException) { await Task.Delay(50, token); }
                }
                leases.Add(lease);
            }
            return new OutputLeases(leases);
        }
        catch { foreach (FileStream lease in leases) { lease.Dispose(); } throw; }
    }
    private sealed class OutputLeases(IReadOnlyList<FileStream> streams) : IDisposable
    {
        public void Dispose() { foreach (FileStream stream in streams.Reverse()) { stream.Dispose(); } }
    }
    private void Validate(CachedBuildStage stage)
    {
        if (string.IsNullOrWhiteSpace(stage.Id) || stage.OutputDirectories.Count == 0) { throw new InvalidDataException("A build stage requires an identity and isolated outputs."); }
        if (stage.OutputDirectories.Distinct(StringComparer.Ordinal).Count() != stage.OutputDirectories.Count || stage.OutputDirectories.Any(first => stage.OutputDirectories.Any(second => first != second && first.StartsWith(second + "/", StringComparison.Ordinal))))
        {
            throw new InvalidDataException("Overlapping or duplicate stage output directories.");
        }
        foreach (string input in stage.InputFiles)
        {
            if (Directory.Exists(Path.GetFullPath(input, _root))) { throw new InvalidDataException("Directory inputs must use InputDirectories or ToolDirectories: " + input); }
        }
        foreach (string directory in stage.ToolDirectories.Concat(stage.SdkToolDirectories))
        {
            string tool = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory, _root));
            StringComparison comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            bool Overlaps(string path) => path.Equals(tool, comparison) || path.StartsWith(tool + Path.DirectorySeparatorChar, comparison) || tool.StartsWith(path + Path.DirectorySeparatorChar, comparison);
            if (new DirectoryInfo(tool).LinkTarget is not null || Overlaps(Path.TrimEndingDirectorySeparator(_cache))
                || stage.OutputDirectories.Any(output => Overlaps(Path.TrimEndingDirectorySeparator(ArtifactPaths.Resolve(_root, output)))))
            { throw new InvalidDataException("A complete tool payload cannot link to or overlap mutable cache/output directories."); }
        }
        foreach (string output in stage.OutputDirectories)
        {
            string full = ArtifactPaths.Resolve(_root, output);
            string[] segments = output.Split('/');
            if (!(output.StartsWith("artifacts/", StringComparison.Ordinal) || segments.Contains("bin") || segments.Contains("obj")) || segments.Contains(".git"))
            {
                throw new InvalidDataException("Stage output is not isolated: " + output);
            }
            foreach (System.Reflection.Assembly? assembly in new[] { System.Reflection.Assembly.GetEntryAssembly(), typeof(BuildStageCache).Assembly })
            {
                if (assembly is null || string.IsNullOrEmpty(assembly.Location)) { continue; }
                string loaded = Path.GetFullPath(assembly.Location);
                StringComparison comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
                if (loaded == full || loaded.StartsWith(Path.TrimEndingDirectorySeparator(full) + Path.DirectorySeparatorChar, comparison)) { throw new InvalidDataException("Stage output contains a running build assembly."); }
            }
            if (stage.InputFiles.Any(input => Path.GetFullPath(input, _root).StartsWith(full + Path.DirectorySeparatorChar, StringComparison.Ordinal))) { throw new InvalidDataException("Stage output contains a declared input."); }
        }
    }
    private static string Hash(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
