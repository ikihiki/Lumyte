using System.Security.Cryptography;
using System.Text;

namespace Lumyte.Build.Native;

// The evaluator supplies expanded item identity and metadata, never unevaluated project XML.
/// <summary>Carries expanded MSBuild item identity and evaluated metadata to the native reader.</summary>
/// <param name="ItemType">The item type used by this operation.</param>
/// <param name="Include">The include used by this operation.</param>
/// <param name="Metadata">The metadata used by this operation.</param>
public sealed record EvaluatedNativeItem(string ItemType, string Include, IReadOnlyDictionary<string, string> Metadata);
/// <summary>Describes an additional native input pattern, its requirement, and resolved files.</summary>
/// <param name="Declaration">The declaration used by this operation.</param>
/// <param name="Pattern">The pattern used by this operation.</param>
/// <param name="Required">The required used by this operation.</param>
/// <param name="Files">The files used by this operation.</param>
public sealed record NativeInput(string Declaration, string Pattern, bool Required, IReadOnlyList<string> Files);
/// <summary>Captures presence and a non-plaintext fingerprint of a native environment input.</summary>
/// <param name="Name">The name used by this operation.</param>
/// <param name="IsSet">The is set used by this operation.</param>
/// <param name="ValueHash">The value hash used by this operation.</param>
public sealed record NativeEnvironment(string Name, bool IsSet, string ValueHash);
/// <summary>Declares a native artifact&apos;s origin and the consumer operations that use it.</summary>
/// <param name="Include">The include used by this operation.</param>
/// <param name="Origin">The origin used by this operation.</param>
/// <param name="Usage">The usage used by this operation.</param>
/// <param name="Required">The required used by this operation.</param>
/// <param name="Destination">The destination used by this operation.</param>
public sealed record NativeOutput(string Include, string Origin, IReadOnlyList<string> Usage, bool Required, string? Destination);
/// <summary>Describes the source, toolchain options, inputs, and output requests for a native producer.</summary>
/// <param name="Id">The id used by this operation.</param>
/// <param name="Kind">The kind used by this operation.</param>
/// <param name="RepositoryRoot">The repository root used by this operation.</param>
/// <param name="ProjectPath">The project path used by this operation.</param>
/// <param name="Source">The source used by this operation.</param>
/// <param name="Configuration">The configuration used by this operation.</param>
/// <param name="RuntimeIdentifier">The runtime identifier used by this operation.</param>
/// <param name="Options">The options used by this operation.</param>
/// <param name="Inputs">The inputs used by this operation.</param>
/// <param name="Environment">The environment used by this operation.</param>
/// <param name="Outputs">The outputs used by this operation.</param>
public sealed record NativeBuildDefinition(string Id, string Kind, string RepositoryRoot, string ProjectPath, string Source,
    string Configuration, string RuntimeIdentifier, IReadOnlyDictionary<string, string> Options,
    IReadOnlyList<NativeInput> Inputs, IReadOnlyList<NativeEnvironment> Environment, IReadOnlyList<NativeOutput> Outputs);
/// <summary>Associates a validated native file with its consumer uses and destination.</summary>
/// <param name="Path">The path used by this operation.</param>
/// <param name="Origin">The origin used by this operation.</param>
/// <param name="Usage">The usage used by this operation.</param>
/// <param name="Destination">The destination used by this operation.</param>
/// <param name="Present">The present used by this operation.</param>
public sealed record NativeResolvedOutput(string? Path, string Origin, IReadOnlyList<string> Usage, string? Destination, bool Present);
/// <summary>Contains native producer artifacts and their resolved consumer projection.</summary>
/// <param name="Outputs">The outputs used by this operation.</param>
public sealed record NativeBuildResult(IReadOnlyList<NativeResolvedOutput> Outputs)
{
    /// <summary>Gets or initializes the artifacts.</summary>
    public IReadOnlyDictionary<string, string> Artifacts { get; init; } = new Dictionary<string, string>();
}
internal sealed record NativeProducerInventory(int SchemaVersion, IReadOnlyDictionary<string, string> Artifacts,
    IReadOnlyList<string> GeneratedFiles, IReadOnlyDictionary<string, string> ProjectFiles);

internal static class NativePaths
{
    public static string Resolve(string root, string basis, string path)
    {
        string full = System.IO.Path.GetFullPath(path, basis);
        string relative = System.IO.Path.GetRelativePath(root, full);
        if (relative == ".." || relative.StartsWith(".." + System.IO.Path.DirectorySeparatorChar) || System.IO.Path.IsPathRooted(relative))
        {
            throw new InvalidOperationException("Native path escapes its allowed root: " + path);
        }
        // Reject symlink escapes as well as lexical traversal.
        string cursor = full;
        while (cursor.Length >= root.Length)
        {
            FileSystemInfo entry = Directory.Exists(cursor) ? new DirectoryInfo(cursor) : new FileInfo(cursor);
            if (entry.LinkTarget is not null)
            {
                string target = entry.ResolveLinkTarget(true)?.FullName ?? throw new InvalidOperationException("Broken native symlink.");
                string r = System.IO.Path.GetRelativePath(root, target);
                if (r == ".." || r.StartsWith(".." + System.IO.Path.DirectorySeparatorChar) || System.IO.Path.IsPathRooted(r))
                {
                    throw new InvalidOperationException("Native symlink escapes allowed root.");
                }
            }
            string? parent = System.IO.Path.GetDirectoryName(cursor);
            if (parent is null || parent == cursor)
            {
                break;
            }

            cursor = parent;
        }
        return full;
    }
    public static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();
    public static string HostRid => System.Runtime.InteropServices.RuntimeInformation.RuntimeIdentifier;
    public static void ValidateHost(string rid)
    {
        if (!string.Equals(rid, HostRid, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Native source build for {rid} is unsupported on host {HostRid}; an explicit validated cross toolchain is required.");
        }
    }
}
