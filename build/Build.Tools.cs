using Fallout.Common;

namespace Lumyte.Build;

internal sealed partial class Build
{
    [Parameter("Setup tool: wasm, cargo, cargo-wasm, dxc, lavapipe, wasm-python, or packages.")]
    public string SetupTool { get; set; } = "wasm";

    [Parameter("Verification scope: environment, sdk, or native.")]
    public string VerifyScope { get; set; } = "environment";

    private Target Native => definition => definition.DependsOn(NativeDeclared);

    private Target Setup => definition => definition.Executes(async () =>
    {
        switch (SetupTool)
        {
            case "packages": await PrefetchPackagesAsync().ConfigureAwait(false); break;
            case "wasm": await InstallWasmToolsAsync().ConfigureAwait(false); break;
            case "cargo": await SetupAsync(wasm: false).ConfigureAwait(false); break;
            case "cargo-wasm": await SetupAsync(wasm: true).ConfigureAwait(false); break;
            case "dxc": await SetupDxcAsync().ConfigureAwait(false); break;
            case "lavapipe": ConfigureLavapipeManifest(); break;
            case "wasm-python": await PrepareWasmToolsAsync().ConfigureAwait(false); break;
            default: throw new ArgumentException("Invalid --setup-tool.");
        }
    });

    private Target Verify => definition => definition.Executes(async () =>
    {
        switch (VerifyScope)
        {
            case "sdk": await VerifySdkAsync().ConfigureAwait(false); break;
            case "native": await RunNativeSmokeAsync().ConfigureAwait(false); break;
            case "environment":
                await FormatNativeSourcesAsync(fix: false).ConfigureAwait(false);
                await CheckMarkdownAsync(fix: false).ConfigureAwait(false);
                await RunNativeSmokeAsync().ConfigureAwait(false);
                break;
            default: throw new ArgumentException("Invalid --verify-scope.");
        }
    });
}
