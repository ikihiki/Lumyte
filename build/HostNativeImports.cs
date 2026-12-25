namespace Lumyte.Build;

/// <summary>Mirrors the host-only producer conditions in Direct3D12Native and CefSupervisor targets.</summary>
internal static class HostNativeImports
{
    internal static IReadOnlyCollection<string> Inactive => Get(OperatingSystem.IsWindows(), OperatingSystem.IsLinux());

    internal static IReadOnlyCollection<string> Get(bool windows, bool linux)
    {
        var imports = new List<string>();
        if (!windows) { imports.Add("build/Targets/Direct3D12Native.targets"); }
        if (!linux) { imports.Add("build/Targets/CefSupervisor.targets"); }
        return imports;
    }
}
