namespace Lumyte.Build;

internal sealed partial class Build
{
    private async Task PrefetchPackagesAsync()
    {
        if (NoRestore || Environment.GetEnvironmentVariable("LUMYTE_PREBUILT_CONSUMER") == "1")
        {
            throw new InvalidOperationException("Package prefetch requires restoration and cannot run in a prebuilt consumer.");
        }

        if ((Cargo is null) != (Rustc is null))
        {
            throw new ArgumentException("Supply both --cargo and --rustc when overriding the Rust executables.");
        }

        await RestoreAsync().ConfigureAwait(false);
        string selected = Toolchain ?? NativeToolchain;
        string? cargo = Cargo;
        var environment = new Dictionary<string, string?>();
        if (cargo is null)
        {
            RustToolchain rust = await RustToolchain.ResolveAsync(RepositoryDirectory, selected, wasm: false).ConfigureAwait(false);
            selected = rust.Toolchain;
            cargo = rust.CargoPath;
            foreach ((string key, string value) in rust.EnvironmentOverrides)
            {
                environment[key] = value;
            }
        }

        foreach (string manifest in Directory.EnumerateFiles(Path.Combine(RepositoryDirectory, "native"), "Cargo.toml", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            await ProcessRunner.RunAsync(cargo, [$"+{selected}", "fetch", "--locked", "--manifest-path", manifest], RepositoryDirectory, environment).ConfigureAwait(false);
        }
    }
}
