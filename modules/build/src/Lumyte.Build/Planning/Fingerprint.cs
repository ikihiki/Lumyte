using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;

namespace Lumyte.Build.Planning;

/// <summary>Computes stable input identities used by planning and artifact lookup.</summary>
public static class Fingerprint
{
    /// <summary>Performs hash for the build operation.</summary>
    /// <param name="value">The value used by this operation.</param>
    public static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();
    /// <summary>Performs compute for the build operation.</summary>
    /// <param name="inputs">The inputs used by this operation.</param>
    public static string Compute(IEnumerable<InputFile> inputs) => Hash(string.Join("\n", inputs.OrderBy(x => x.Path, StringComparer.Ordinal).Select(x => $"{x.Path.Length}:{x.Path}:{x.ContentHash ?? "<missing>"}")));
    /// <summary>Performs capture for the build operation.</summary>
    /// <param name="root">The repository root used to resolve and validate paths.</param>
    /// <param name="paths">The paths used by this operation.</param>
    public static ImmutableArray<InputFile> Capture(string root, IEnumerable<string> paths) => paths.Select(p => Path.GetFullPath(p, root)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).Select(p => new InputFile(Path.GetRelativePath(root, p).Replace('\\', '/'), File.Exists(p) ? Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p))).ToLowerInvariant() : null)).ToImmutableArray();
}
