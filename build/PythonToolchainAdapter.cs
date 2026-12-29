using System.Text.Json;
using Lumyte.Build.Native;

namespace Lumyte.Build;

/// <summary>Binds a project-declared Python script to its interpreter and explicitly requested compiler tools.</summary>
internal sealed class PythonToolchainAdapter(string root, bool preparedOnly)
{
    internal async Task<NativeBuildDefinition> ResolveAsync(NativeBuildDefinition definition, CancellationToken token)
    {
        if (definition.Kind != "Python") { return definition; }
        token.ThrowIfCancellationRequested();
        var options = definition.Options.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        var resolver = new NativeToolResolver(root);
        string python = await resolver.PythonAsync(null, options.GetValueOrDefault("PythonExecutable") is { Length: > 0 } explicitPython ? explicitPython : null, preparedOnly).ConfigureAwait(false);
        var environment = new Dictionary<string, string?> { ["PYTHONHOME"] = null, ["PYTHONPATH"] = null, ["PYTHONNOUSERSITE"] = "1", ["PYTHONDONTWRITEBYTECODE"] = "1" };
        var tools = new Dictionary<string, string> { ["Python"] = python };
        var resolved = new Dictionary<string, string>(StringComparer.Ordinal);
        var payloads = NativeToolResolver.DeclaredToolInputs(definition).Append(NativeToolResolver.PythonPayload(python)).ToList();
        if (options.TryGetValue("RustToolchain", out string? selected) && selected.Length > 0)
        {
            (RustToolchain Toolchain, string Sysroot) rust = await resolver.RustAsync(selected, false, preparedOnly, definition.Options.GetValueOrDefault("CargoExecutable"), definition.Options.GetValueOrDefault("RustcExecutable")).ConfigureAwait(false);
            foreach ((string name, string value) in rust.Toolchain.EnvironmentOverrides) { environment[name] = value; }
            environment["RUSTC"] = rust.Toolchain.RustcPath;
            environment["RUSTUP_TOOLCHAIN"] = rust.Toolchain.Toolchain;
            environment["RUSTUP_AUTO_INSTALL"] = "0";
            tools["Cargo"] = rust.Toolchain.CargoPath; tools["Rustc"] = rust.Toolchain.RustcPath;
            resolved["cargo"] = rust.Toolchain.CargoPath; resolved["rustc"] = rust.Toolchain.RustcPath;
            payloads.AddRange([rust.Toolchain.CargoPath, rust.Toolchain.RustcPath, rust.Sysroot]);
            payloads.AddRange(NativeToolResolver.CompilerInputs());
        }
        options["Executable"] = python;
        options["PythonExecutable"] = python;
        options["ResolvedEnvironment"] = JsonSerializer.Serialize(environment.OrderBy(pair => pair.Key, StringComparer.Ordinal).ToDictionary(pair => pair.Key, pair => pair.Value));
        options["ResolvedTools"] = JsonSerializer.Serialize(resolved);
        options["ToolInputs"] = JsonSerializer.Serialize(payloads.Distinct(StringComparer.Ordinal).ToArray());
        NativeToolResolver.BindToolProperties(options, tools);
        return definition with { Options = options };
    }
}
