using System.Text.Json;
using Lumyte.Build.Native;

namespace Lumyte.Build;

/// <summary>Binds declared Cargo builds to selected Rust tools, independently of package and project names.</summary>
internal sealed class CargoToolchainAdapter(string root, bool preparedOnly)
{
    internal async Task<NativeBuildDefinition> ResolveAsync(NativeBuildDefinition definition, CancellationToken token)
    {
        if (definition.Kind != "Cargo") { return definition; }
        token.ThrowIfCancellationRequested();
        string selected = definition.Options["RustToolchain"];
        bool wasm = definition.RuntimeIdentifier == "browser-wasm";
        var resolver = new NativeToolResolver(root);
        (RustToolchain Toolchain, string Sysroot) prepared = await resolver.RustAsync(selected, wasm, preparedOnly, definition.Options.GetValueOrDefault("CargoExecutable"), definition.Options.GetValueOrDefault("RustcExecutable")).ConfigureAwait(false);
        var environment = prepared.Toolchain.EnvironmentOverrides.ToDictionary(pair => pair.Key, pair => (string?)pair.Value, StringComparer.Ordinal);
        environment["RUSTC"] = prepared.Toolchain.RustcPath;
        var options = definition.Options.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        options["CargoExecutable"] = prepared.Toolchain.CargoPath;
        options["RustcExecutable"] = prepared.Toolchain.RustcPath;
        options["RustToolchain"] = prepared.Toolchain.Toolchain;
        options["RustSysroot"] = prepared.Sysroot;
        var tools = new Dictionary<string, string> { ["Cargo"] = prepared.Toolchain.CargoPath, ["Rustc"] = prepared.Toolchain.RustcPath, ["Sysroot"] = prepared.Sysroot };
        var payloads = NativeToolResolver.DeclaredToolInputs(definition).Concat(NativeToolResolver.CompilerInputs()).Concat([prepared.Toolchain.RustcPath, prepared.Sysroot]).ToList();
        if (wasm)
        {
            string sdk = options.GetValueOrDefault("EmscriptenSdk", ""), cache = options.GetValueOrDefault("EmscriptenCache", ""), node = options.GetValueOrDefault("NodeExecutable", "");
            if (!Directory.Exists(sdk) || !Directory.Exists(cache) || !File.Exists(node))
            { throw new InvalidOperationException("Cargo Browser builds require declared EmscriptenSdk, EmscriptenCache and NodeExecutable paths."); }
            string python = await resolver.PythonAsync(sdk, options.GetValueOrDefault("PythonExecutable") is { Length: > 0 } explicitPython ? explicitPython : null, preparedOnly).ConfigureAwait(false);
            options["PythonExecutable"] = python; tools["Python"] = python;
            payloads.AddRange([sdk, cache, node, NativeToolResolver.PythonPayload(python)]);
        }
        NativeToolResolver.BindToolProperties(options, tools);
        options["ResolvedEnvironment"] = JsonSerializer.Serialize(environment.OrderBy(pair => pair.Key, StringComparer.Ordinal).ToDictionary(pair => pair.Key, pair => pair.Value));
        options["ToolInputs"] = JsonSerializer.Serialize(payloads.Distinct(StringComparer.Ordinal).ToArray());
        return definition with { Options = options };
    }
}
