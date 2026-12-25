using System.Text.Json;

namespace Lumyte.Build.Planning;

/// <summary>Recognizes exact file inventories declared by restored NuGet packages.</summary>
internal sealed class RestoredPackageInputs
{
    private readonly HashSet<string> _files;

    private RestoredPackageInputs(HashSet<string> files)
    {
        _files = files;
    }

    /// <summary>Reads package membership without restoring packages or trusting directory names.</summary>
    internal static RestoredPackageInputs Read(string assetsFile)
    {
        using var document = JsonDocument.Parse(File.ReadAllBytes(assetsFile));
        JsonElement root = document.RootElement;
        var files = new HashSet<string>(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        if (!root.TryGetProperty("packageFolders", out JsonElement folders) || !root.TryGetProperty("libraries", out JsonElement libraries))
        {
            throw new InvalidDataException("Restored package assets must declare packageFolders and libraries: " + assetsFile);
        }
        string[] roots = folders.EnumerateObject().Select(folder =>
        {
            if (!Path.IsPathFullyQualified(folder.Name))
            {
                throw new InvalidDataException("Package folder must be absolute: " + folder.Name);
            }
            return Path.GetFullPath(folder.Name);
        }).ToArray();
        foreach (JsonProperty library in libraries.EnumerateObject())
        {
            if (!library.Value.TryGetProperty("type", out JsonElement type) || type.GetString() != "package")
            {
                continue;
            }
            string packagePath = SafeRelative(library.Value.GetProperty("path").GetString());
            foreach (JsonElement file in library.Value.GetProperty("files").EnumerateArray())
            {
                string relative = SafeRelative(file.GetString());
                foreach (string folder in roots)
                {
                    files.Add(Path.GetFullPath(Path.Combine(folder, packagePath, relative)));
                }
            }
        }
        return new RestoredPackageInputs(files);
    }

    /// <summary>Tests exact declared membership and requires the restored file to exist.</summary>
    internal bool Contains(string absoluteFile) => _files.Contains(Path.GetFullPath(absoluteFile)) && File.Exists(absoluteFile);

    private static string SafeRelative(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || Path.IsPathRooted(value) || value.Contains(':')
            || value.Split(['/', '\\']).Any(part => part is "" or "." or ".."))
        {
            throw new InvalidDataException("Unsafe restored package inventory path: " + value);
        }
        return value.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
    }
}
