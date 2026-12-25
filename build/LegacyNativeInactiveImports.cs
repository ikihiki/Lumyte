using System.Text.Json;

namespace Lumyte.Build;

/// <summary>Mirrors evaluated legacy target conditions without resolving tools or creating producers.</summary>
internal static class LegacyNativeInactiveImports
{
    /// <summary>Declares only browser inactivity that disables both Parley native items and execution.</summary>
    internal static IReadOnlyCollection<string> Get(JsonElement evaluation)
    {
        if (!evaluation.TryGetProperty("Properties", out JsonElement properties)) { return []; }
        string Get(string name) => properties.TryGetProperty(name, out JsonElement value) ? value.GetString() ?? "" : "";
        bool browser = Get("RuntimeIdentifier").Equals("browser-wasm", StringComparison.OrdinalIgnoreCase)
            || Get("LumyteParleyBrowser").Equals("true", StringComparison.OrdinalIgnoreCase);
        if (!browser) { return []; }
        const string NativeImport = "build/Targets/ParleyNative.targets";
        StringComparison pathComparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        bool imported = Get("MSBuildAllProjects").Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Select(path => path.Replace('\\', '/'))
            .Any(path => path.Equals(NativeImport, pathComparison) || path.EndsWith("/" + NativeImport, pathComparison));
        // The planner intersects this repository-relative declaration with actual imports.
        // LumyteBuildParleyNative=false alone cannot waive desktop None/copy/package assets.
        return imported ? [NativeImport] : [];
    }

}
