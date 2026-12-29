using System.Security.Cryptography;
using System.Text.Json;
using Lumyte.Build.Planning;

namespace Lumyte.Build.Artifacts;

/// <summary>Identifies one repository-relative artifact file and its expected content digest.</summary>
/// <param name="Path">The path used by this operation.</param>
/// <param name="Hash">The hash used by this operation.</param>
public sealed record ArtifactFile(string Path, string Hash)
{
    /// <summary>Gets the executable and permission bits on Unix hosts; null on Windows or legacy entries.</summary>
    public int? UnixMode { get; init; }
}
/// <summary>Describes verified files belonging to one content-addressed build result.</summary>
/// <param name="Key">The key used by this operation.</param>
/// <param name="Directories">The directories used by this operation.</param>
/// <param name="Files">The files used by this operation.</param>
public sealed record ArtifactManifest(string Key, string[] Directories, ArtifactFile[] Files);
/// <summary>Records a completed action and the output manifest required by later phases.</summary>
/// <param name="PlanId">The plan id used by this operation.</param>
/// <param name="ActionId">The action id used by this operation.</param>
/// <param name="InputKey">The input key used by this operation.</param>
/// <param name="Manifest">The manifest used by this operation.</param>
public sealed record ActionReceipt(string PlanId, string ActionId, string InputKey, ArtifactManifest Manifest);

/// <summary>Validates artifact boundaries and computes file identities without following symbolic links.</summary>
public static class ArtifactPaths
{
    /// <summary>Performs resolve for the build operation.</summary>
    /// <param name="root">The repository root used to resolve and validate paths.</param>
    /// <param name="relative">The relative used by this operation.</param>
    public static string Resolve(string root, string relative)
    {
        if (string.IsNullOrWhiteSpace(relative) || Path.IsPathRooted(relative) || relative.Contains('\\') || relative.Split('/').Any(x => x is ".." or "." or ""))
        {
            throw new InvalidDataException($"Unsafe path: {relative}");
        }

        root = Path.GetFullPath(root);
        string path = Path.GetFullPath(Path.Combine(root, relative));
        if (!path.StartsWith(Path.TrimEndingDirectorySeparator(root) + (root == Path.GetPathRoot(root) ? "" : Path.DirectorySeparatorChar), StringComparison.Ordinal))
        {
            throw new InvalidDataException("Path escape");
        }

        for (string? current = path; current != null; current = Path.GetDirectoryName(current))
        {
            if ((File.Exists(current) || Directory.Exists(current)) && (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
            {
                throw new InvalidDataException($"Symbolic link rejected: {current}");
            }
        }

        return path;
    }
    /// <summary>Performs hash for the build operation.</summary>
    /// <param name="file">The file used by this operation.</param>
    public static string Hash(string file) { using FileStream stream = File.OpenRead(file); return Convert.ToHexStringLower(SHA256.HashData(stream)); }
    /// <summary>Performs validate hash for the build operation.</summary>
    /// <param name="hash">The hash used by this operation.</param>
    public static void ValidateHash(string hash)
    {
        if (hash.Length != 64 || hash.Any(c => !char.IsAsciiHexDigit(c)))
        {
            throw new InvalidDataException("Invalid SHA256 hash");
        }
    }
    /// <summary>Performs files for the build operation.</summary>
    /// <param name="root">The repository root used to resolve and validate paths.</param>
    /// <param name="directory">The directory used by this operation.</param>
    public static IEnumerable<string> Files(string root, string directory)
    {
        string full = Resolve(root, directory);
        if (!Directory.Exists(full))
        {
            throw new InvalidDataException($"Missing output directory: {directory}");
        }

        foreach (string entry in Directory.EnumerateFileSystemEntries(full))
        {
            string relative = Path.GetRelativePath(root, entry).Replace('\\', '/');
            Resolve(root, relative);
            if (Directory.Exists(entry))
            {
                foreach (string file in Files(root, relative))
                {
                    yield return file;
                }
            }
            else
            {
                yield return relative;
            }
        }
    }
}

/// <summary>Stores and restores verified local artifacts with isolation, quarantine, and completion receipts.</summary>
public sealed class ArtifactStore
{
    readonly string _root;
    readonly string _cache;
    /// <summary>Performs artifact store for the build operation.</summary>
    /// <param name="repositoryRoot">The repository root used to resolve and validate paths.</param>
    /// <param name="cacheRoot">The cache root used by this operation.</param>
    public ArtifactStore(string repositoryRoot, string? cacheRoot = null)
    {
        _root = Path.GetFullPath(repositoryRoot);
        _cache = Path.GetFullPath(cacheRoot ?? Path.Combine(_root, "artifacts/build/cache"));
        // Check every ancestor, including a cache root outside the repository.
        ArtifactPaths.Resolve(Path.GetPathRoot(_cache)!, Path.GetRelativePath(Path.GetPathRoot(_cache)!, _cache).Replace('\\', '/'));
    }
    string Entry(string key) { ArtifactPaths.ValidateHash(key); return ArtifactPaths.Resolve(_cache, "entries/" + key); }
    /// <summary>Performs acquire asynchronously, observing cancellation.</summary>
    /// <param name="token">The cancellation request for this operation.</param>
    public async Task<IDisposable> AcquireAsync(CancellationToken token)
    {
        Directory.CreateDirectory(_cache);
        string path = ArtifactPaths.Resolve(_cache, "execution.lock");
        while (true)
        {
            token.ThrowIfCancellationRequested();
            try { return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
            catch (IOException) { await Task.Delay(50, token); }
        }
    }
    /// <summary>Performs capture for the build operation.</summary>
    /// <param name="key">The key used by this operation.</param>
    /// <param name="directories">The directories used by this operation.</param>
    public ArtifactManifest Capture(string key, IEnumerable<string> directories)
    {
        ArtifactPaths.ValidateHash(key);
        string[] dirs = directories.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        foreach (string? dir in dirs)
        {
            ArtifactPaths.Resolve(_root, dir);
        }

        if (dirs.Any(a => dirs.Any(b => a != b && a.StartsWith(b + "/", StringComparison.Ordinal))))
        {
            throw new InvalidDataException("Overlapping output directories");
        }

        ArtifactFile[] files = dirs.SelectMany(d => ArtifactPaths.Files(_root, d)).Order(StringComparer.Ordinal).Select(p => new ArtifactFile(p, ArtifactPaths.Hash(ArtifactPaths.Resolve(_root, p))) { UnixMode = OperatingSystem.IsWindows() ? null : (int)File.GetUnixFileMode(ArtifactPaths.Resolve(_root, p)) }).ToArray();
        if (files.Length == 0)
        {
            throw new InvalidDataException("No output files");
        }

        return new(key, dirs, files);
    }
    /// <summary>Performs save for the build operation.</summary>
    /// <param name="manifest">The manifest used by this operation.</param>
    public void Save(ArtifactManifest manifest)
    {
        Validate(manifest, _root, false);
        Directory.CreateDirectory(Path.Combine(_cache, "entries"));
        string destination = Entry(manifest.Key);
        string temporary = ArtifactPaths.Resolve(_cache, "entries/" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temporary);
        try
        {
            foreach (ArtifactFile file in manifest.Files)
            {
                string target = ArtifactPaths.Resolve(temporary, "files/" + file.Path);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(ArtifactPaths.Resolve(_root, file.Path), target);
                if (!OperatingSystem.IsWindows() && file.UnixMode is int mode) { File.SetUnixFileMode(target, (UnixFileMode)mode); }
            }
            File.WriteAllText(Path.Combine(temporary, "manifest.json"), JsonSerializer.Serialize(manifest));
            Validate(manifest, Path.Combine(temporary, "files"), true);
            if (Directory.Exists(destination))
            {
                Directory.Delete(destination, true);
            }

            Directory.Move(temporary, destination);
        }
        finally
        {
            if (Directory.Exists(temporary))
            {
                Directory.Delete(temporary, true);
            }
        }
    }
    void Validate(ArtifactManifest manifest, string source, bool cacheFiles, bool verifyModes = true)
    {
        ArtifactPaths.ValidateHash(manifest.Key);
        if (manifest.Directories.Length == 0 || manifest.Files.Length == 0)
        {
            throw new InvalidDataException("Empty manifest");
        }

        foreach (string dir in manifest.Directories)
        {
            ArtifactPaths.Resolve(_root, dir);
        }

        if (manifest.Directories.Distinct(StringComparer.Ordinal).Count() != manifest.Directories.Length || manifest.Directories.Any(a => manifest.Directories.Any(b => a != b && a.StartsWith(b + "/", StringComparison.Ordinal))))
        {
            throw new InvalidDataException("Overlapping manifest directories");
        }

        if (manifest.Files.Select(f => f.Path).Distinct(StringComparer.Ordinal).Count() != manifest.Files.Length)
        {
            throw new InvalidDataException("Duplicate manifest path");
        }

        foreach (ArtifactFile file in manifest.Files)
        {
            ArtifactPaths.ValidateHash(file.Hash);
            if (!manifest.Directories.Any(d => file.Path.StartsWith(d + "/", StringComparison.Ordinal)))
            {
                throw new InvalidDataException("Manifest output outside declared directory");
            }

            string full = ArtifactPaths.Resolve(source, file.Path);
            if (file.UnixMode is int permissions && (permissions < 0 || permissions > 4095)) { throw new InvalidDataException("Invalid artifact file mode"); }
            if (!File.Exists(full) || ArtifactPaths.Hash(full) != file.Hash || (verifyModes && !OperatingSystem.IsWindows() && file.UnixMode is int expectedMode && (int)File.GetUnixFileMode(full) != expectedMode))
            {
                throw new IOException($"Corrupt artifact: {file.Path}");
            }
        }
    }
    /// <summary>Performs try restore for the build operation.</summary>
    /// <param name="key">The key used by this operation.</param>
    /// <param name="directories">The directories used by this operation.</param>
    /// <param name="manifest">The manifest used by this operation.</param>
    /// <param name="outputProjection">Optional one-to-one mapping from cached output directories to SDK output directories.</param>
    public bool TryRestore(string key, IEnumerable<string> directories, out ArtifactManifest? manifest, IReadOnlyDictionary<string, string>? outputProjection = null)
    {
        if (!TryRead(key, directories, out manifest)) { return false; }
        string entry = Entry(key);
        Dictionary<string, string> sourcePaths = manifest.Files.ToDictionary(file => file.Path, file => file.Path, StringComparer.Ordinal);
        if (outputProjection is not null)
        {
            string[] cachedDirectories = manifest.Directories;
            if (outputProjection.Count == 0 || outputProjection.Keys.Any(directory => !cachedDirectories.Contains(directory, StringComparer.Ordinal)))
            { throw new InvalidDataException("Output projection must select declared cached directories."); }
            string[] targets = outputProjection.Values.ToArray();
            foreach (string target in targets) { ArtifactPaths.Resolve(_root, target); }
            if (targets.Distinct(StringComparer.Ordinal).Count() != targets.Length
                || targets.Any(first => targets.Any(second => first != second && first.StartsWith(second + "/", StringComparison.Ordinal))))
            { throw new InvalidDataException("Overlapping projected output directories."); }
            string Project(string path)
            {
                string directory = cachedDirectories.Single(dir => path.StartsWith(dir + "/", StringComparison.Ordinal));
                return outputProjection[directory] + path[directory.Length..];
            }
            ArtifactFile[] selectedFiles = manifest.Files.Where(file => outputProjection.Keys.Any(directory => file.Path.StartsWith(directory + "/", StringComparison.Ordinal))).ToArray();
            sourcePaths = selectedFiles.ToDictionary(file => Project(file.Path), file => file.Path, StringComparer.Ordinal);
            ArtifactFile[] files = selectedFiles.Select(file => file with { Path = Project(file.Path) }).ToArray();
            manifest = manifest with { Directories = outputProjection.Values.ToArray(), Files = files };
        }
        // Stage all outputs before replacing any output directory. Replacements are atomic per directory.
        var swaps = new List<(string Target, string Stage, string Backup)>();
        var installed = new HashSet<string>(StringComparer.Ordinal);
        bool committed = false;
        try
        {
            foreach (string dir in manifest.Directories)
            {
                string target = ArtifactPaths.Resolve(_root, dir);
                if (Directory.Exists(target))
                {
                    _ = ArtifactPaths.Files(_root, dir).ToArray();
                }

                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                string stage = target + ".stage-" + Guid.NewGuid().ToString("N");
                string backup = target + ".backup-" + Guid.NewGuid().ToString("N");
                Directory.CreateDirectory(stage);
                swaps.Add((target, stage, backup));
                foreach (ArtifactFile? file in manifest.Files.Where(f => f.Path.StartsWith(dir + "/", StringComparison.Ordinal)))
                {
                    string destination = ArtifactPaths.Resolve(stage, file.Path[(dir.Length + 1)..]);
                    Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                    File.Copy(ArtifactPaths.Resolve(Path.Combine(entry, "files"), sourcePaths[file.Path]), destination);
                    if (!OperatingSystem.IsWindows() && file.UnixMode is int mode) { File.SetUnixFileMode(destination, (UnixFileMode)mode); }
                }
            }
            foreach ((string Target, string Stage, string Backup) swap in swaps)
            {
                if (Directory.Exists(swap.Target))
                {
                    Directory.Move(swap.Target, swap.Backup);
                }

                Directory.Move(swap.Stage, swap.Target);
                installed.Add(swap.Target);
            }
            committed = true;
        }
        catch
        {
            foreach ((string Target, string Stage, string Backup) swap in swaps.AsEnumerable().Reverse())
            {
                if (installed.Contains(swap.Target))
                {
                    Directory.Delete(swap.Target, true);
                }

                if (Directory.Exists(swap.Backup))
                {
                    Directory.Move(swap.Backup, swap.Target);
                }
            }
            throw;
        }
        finally
        {
            foreach ((string Target, string Stage, string Backup) swap in swaps)
            {
                if (Directory.Exists(swap.Stage))
                {
                    Directory.Delete(swap.Stage, true);
                }
                // Preserve recovery data if rollback itself fails; execution throws and
                // no receipt is written, so partially restored outputs cannot be reused.
                if (committed && Directory.Exists(swap.Backup))
                {
                    Directory.Delete(swap.Backup, true);
                }
            }
        }
        return true;
    }
    /// <summary>Verifies an existing entry without installing any output or running its producer.</summary>
    /// <param name="key">The exact content-addressed identity.</param>
    /// <param name="directories">The expected output inventory.</param>
    /// <param name="manifest">The verified manifest, when the entry is usable.</param>
    public bool TryRead(string key, IEnumerable<string> directories, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out ArtifactManifest? manifest)
        => TryReadCore(key, directories, out manifest, true);

    // ZIP transport loses Unix modes. Content, paths and declared modes remain validated.
    internal bool TryReadTransfer(string key, IEnumerable<string> directories, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out ArtifactManifest? manifest)
        => TryReadCore(key, directories, out manifest, false);

    private bool TryReadCore(string key, IEnumerable<string> directories, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out ArtifactManifest? manifest, bool verifyModes)
    {
        manifest = null;
        string entry = Entry(key);
        if (!Directory.Exists(entry))
        {
            return false;
        }

        bool checkingPaths = true;
        try
        {
            string json = ArtifactPaths.Resolve(entry, "manifest.json");
            checkingPaths = false;
            manifest = JsonSerializer.Deserialize<ArtifactManifest>(File.ReadAllText(json));
            if (manifest == null || manifest.Key != key || manifest.Directories == null || manifest.Files == null || manifest.Directories.Any(d => d == null) || manifest.Files.Any(f => f == null || f.Path == null || f.Hash == null))
            {
                throw new InvalidDataException("Invalid manifest");
            }

            checkingPaths = true;
            foreach (string directory in manifest.Directories)
            {
                ArtifactPaths.Resolve(_root, directory);
            }

            foreach (ArtifactFile file in manifest.Files)
            {
                ArtifactPaths.Resolve(_root, file.Path);
                ArtifactPaths.Resolve(Path.Combine(entry, "files"), file.Path);
                if (!manifest.Directories.Any(directory => file.Path.StartsWith(directory + "/", StringComparison.Ordinal)))
                {
                    throw new InvalidDataException("Manifest output outside declared directory");
                }
            }
            checkingPaths = false;
            if (!manifest.Directories.Order(StringComparer.Ordinal).SequenceEqual(directories.Order(StringComparer.Ordinal)))
            {
                throw new InvalidDataException("Manifest directories differ from plan");
            }

            Validate(manifest, Path.Combine(entry, "files"), true, verifyModes);
        }
        catch (Exception error) when (!checkingPaths && (error is IOException or JsonException or InvalidDataException))
        {
            manifest = null;
            // Move the entire entry out of the lookup namespace for inspection. Do not
            // silently accept a corrupt entry again, or delete evidence of corruption.
            string quarantine = ArtifactPaths.Resolve(_cache, "quarantine");
            Directory.CreateDirectory(quarantine);
            Directory.Move(entry, ArtifactPaths.Resolve(_cache, "quarantine/" + key + "-" + Guid.NewGuid().ToString("N")));
            return false;
        }
        return true;
    }

    string ReceiptPath(string planId, string actionId) => ArtifactPaths.Resolve(_cache, "receipts/" + Convert.ToHexStringLower(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(planId + "\n" + actionId)))) + ".json";
    /// <summary>Performs write receipt for the build operation.</summary>
    /// <param name="planId">The plan id used by this operation.</param>
    /// <param name="action">The authorized action to execute or inspect.</param>
    /// <param name="manifest">The manifest used by this operation.</param>
    public void WriteReceipt(string planId, PlannedAction action, ArtifactManifest manifest)
    {
        string path = ReceiptPath(planId, action.Id); Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp = path + "." + Guid.NewGuid().ToString("N");
        File.WriteAllText(temp, JsonSerializer.Serialize(new ActionReceipt(planId, action.Id, action.InputKey, manifest))); File.Move(temp, path, true);
    }
    /// <summary>Performs has receipt for the build operation.</summary>
    /// <param name="planId">The plan id used by this operation.</param>
    /// <param name="action">The authorized action to execute or inspect.</param>
    public bool HasReceipt(string planId, PlannedAction action)
    {
        string path = ReceiptPath(planId, action.Id);
        if (!File.Exists(path))
        {
            return false;
        }

        try
        {
            ActionReceipt? receipt = JsonSerializer.Deserialize<ActionReceipt>(File.ReadAllText(path));
            if (receipt == null || receipt.PlanId != planId || receipt.ActionId != action.Id || receipt.InputKey != action.InputKey || receipt.Manifest.Key != action.InputKey || !receipt.Manifest.Directories.Order(StringComparer.Ordinal).SequenceEqual(action.OutputDirectories.Order(StringComparer.Ordinal)))
            {
                return false;
            }

            Validate(receipt.Manifest, _root, false); return true;
        }
        catch (IOException) { return false; }
        catch (JsonException) { return false; }
    }
}
