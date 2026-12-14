using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Ahjo.Wgpu.Native;

namespace Lumyte.Graphics.Wgpu;

/// <summary>Isolates the corrected, ABI-compatible native dependency from the upstream runtime asset.</summary>
internal static class WgpuNativeRuntime
{
    private static readonly Lazy<nint> _library = new(() => NativeLibrary.Load("lumyte_wgpu_native", typeof(WGPU).Assembly, null));
    private static readonly bool _installed = Install();

    internal static void EnsureInstalled() => _ = _installed;

    private static unsafe bool Install()
    {
        NativeLibrary.SetDllImportResolver(typeof(WGPU).Assembly, Resolve);
        if (Environment.GetEnvironmentVariable("LUMYTE_WGPU_LOG") == "1")
        {
            // The native logger is process-wide. Leave a host's callback alone by default.
            WGPU.wgpuSetLogCallback(&OnLog, null);
            WGPU.wgpuSetLogLevel(WGPULogLevel.Debug);
        }

        return true;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static unsafe void OnLog(WGPULogLevel level, WGPUStringView message, void* context)
    {
        try
        {
            if (message.data == null || message.length > 65536)
            {
                return;
            }

            ReadOnlySpan<byte> bytes = new(message.data, (int)message.length);
            if (level is WGPULogLevel.Warn or WGPULogLevel.Error || bytes.IndexOf("Request adapter result AdapterInfo"u8) >= 0)
            {
                Console.Error.WriteLine($"wgpu {level}: {System.Text.Encoding.UTF8.GetString(bytes)}");
            }
        }
        catch
        {
            // Never propagate logging failures through the native callback.
        }
    }

    private static nint Resolve(string name, Assembly assembly, DllImportSearchPath? searchPath)
    {
        if (name != "wgpu_native")
        {
            return 0;
        }

        // Never fall back to Ahjo 0.7.0's leaking unsubmitted-command implementation.
        return _library.Value;
    }
}
