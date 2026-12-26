using System.Text.Json;
using Lumyte.Build.Native;

namespace Lumyte.Build.Cargo;

/// <summary>Projects explicitly declared Cargo/Emscripten tool settings into the producer process.</summary>
internal static class CargoEnvironment
{
    internal static void Apply(NativeBuildDefinition definition, Dictionary<string, string?> environment)
    {
        if (definition.RuntimeIdentifier != "browser-wasm") { return; }
        string sdk = definition.Options["EmscriptenSdk"], cache = definition.Options["EmscriptenCache"], node = definition.Options["NodeExecutable"], python = definition.Options["PythonExecutable"];
        string emscripten = Path.Combine(sdk, "emscripten");
        environment["DOTNET_EMSCRIPTEN_LLVM_ROOT"] = Path.Combine(sdk, "bin");
        environment["DOTNET_EMSCRIPTEN_BINARYEN_ROOT"] = sdk;
        environment["DOTNET_EMSCRIPTEN_NODE_JS"] = node;
        environment["EM_CONFIG"] = Path.Combine(emscripten, ".emscripten");
        environment["EM_CACHE"] = cache;
        environment["EM_FROZEN_CACHE"] = "1";
        foreach (string name in new[] { "EMSDK_PYTHON", "PYTHON", "PYTHON3" }) { environment[name] = python; }
        environment["PYTHONHOME"] = null; environment["PYTHONPATH"] = null;
        environment["PYTHONNOUSERSITE"] = "1"; environment["PYTHONDONTWRITEBYTECODE"] = "1";
        environment["PATH"] = string.Join(Path.PathSeparator, Path.GetDirectoryName(python), emscripten, Path.Combine(sdk, "bin"), environment.GetValueOrDefault("PATH") ?? System.Environment.GetEnvironmentVariable("PATH") ?? "");
        string suffix = OperatingSystem.IsWindows() ? ".bat" : "";
        environment["CC_wasm32_unknown_emscripten"] = Path.Combine(emscripten, "emcc" + suffix);
        environment["AR_wasm32_unknown_emscripten"] = Path.Combine(emscripten, "emar" + suffix);
        environment["CARGO_TARGET_WASM32_UNKNOWN_EMSCRIPTEN_LINKER"] = environment["CC_wasm32_unknown_emscripten"];
        string? encoded = System.Environment.GetEnvironmentVariable("CARGO_ENCODED_RUSTFLAGS");
        if (string.IsNullOrEmpty(encoded) && !string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("RUSTFLAGS")))
        { throw new InvalidOperationException("Browser Cargo requires CARGO_ENCODED_RUSTFLAGS rather than RUSTFLAGS."); }
        string[] declared = JsonSerializer.Deserialize<string[]>(definition.Options.GetValueOrDefault("RustFlags", "[]")) ?? throw new InvalidOperationException("RustFlags must be an array.");
        environment["RUSTFLAGS"] = null;
        environment["CARGO_ENCODED_RUSTFLAGS"] = string.Join('\u001f', new[] { encoded }.Concat(declared).Where(value => !string.IsNullOrEmpty(value)));
        environment["CARGO_PROFILE_RELEASE_LTO"] = "false";
    }
}
