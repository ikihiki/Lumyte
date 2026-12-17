using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Lumyte.Graphics.Direct3D12;

/// <summary>Loads the pinned redistributable software driver before native WARP initialization.</summary>
public sealed partial class Direct3D12Device
{
    // Keep the module alive for the process: DXGI/D3D12 can retain its entry points.
    private static readonly Lazy<nint> _warpLibrary = new(LoadWarpRuntime);

    private static void RequireWarpRuntime()
    {
        nint module = _warpLibrary.Value;
        if (module == 0 && Environment.GetEnvironmentVariable("LUMYTE_REQUIRE_REDISTRIBUTABLE_WARP") == "1")
        {
            throw new InvalidOperationException("The pinned redistributable WARP could not be loaded. Check WARP/d3d10warp.dll, its architecture and Windows version requirements.");
        }
    }

    private static nint LoadWarpRuntime()
    {
        // Microsoft requires an absolute path outside the executable directory.
        string path = Path.Combine(AppContext.BaseDirectory, "WARP", "d3d10warp.dll");
        if (File.Exists(path) && NativeLibrary.TryLoad(path, out nint module))
        {
            Console.Error.WriteLine($"WARP: loaded {path}; version {FileVersionInfo.GetVersionInfo(path).FileVersion}");
            return module;
        }

        // Loading the redistributable does not automatically load Windows WARP.
        // The caller separately attempts normal device creation and checks its HRESULT.
        Console.Error.WriteLine($"WARP: could not load {path}; attempting Windows WARP.");
        return 0;
    }
}
