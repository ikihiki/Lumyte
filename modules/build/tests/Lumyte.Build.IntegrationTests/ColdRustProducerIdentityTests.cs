using System.Reflection;
using System.Text.Json;
using Lumyte.Build.Native;
using Xunit;

namespace Lumyte.Build.IntegrationTests;

/// <summary>Serializes ambient Rust environment mutations against all other test collections.</summary>
[CollectionDefinition("Cold Rust producer environment", DisableParallelization = true)]
public sealed class ColdRustProducerEnvironmentCollection { }

/// <summary>Exercises first-install versus warm-probe identity using the actual root Rust resolver.</summary>
[Collection("Cold Rust producer environment")]
public sealed class ColdRustProducerIdentityTests
{
    /// <summary>Cold installation cannot leave a native inventory unreachable on the next warm plan.</summary>
    [UnixRustRunnerFact]
    public Task ColdInstallAndWarmProbeKeepProducerIdentityAsync() => VerifyAsync(configureCargo: true, configureRustup: true, initiallyReady: false);

    /// <summary>Single-home and ambient selections retain their actual homes and executable identities.</summary>
    [UnixRustRunnerTheory]
    [InlineData(true, true, true)]
    [InlineData(false, true, false)]
    [InlineData(true, false, false)]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    [InlineData(false, false, true)]
    [InlineData(false, false, false)]
    public Task ExistingAndPrivateSelectionsPreserveActualHomesAsync(bool configureCargo, bool configureRustup, bool initiallyReady) =>
        VerifyAsync(configureCargo, configureRustup, initiallyReady);

    private static async Task VerifyAsync(bool configureCargo, bool configureRustup, bool initiallyReady)
    {
        if (OperatingSystem.IsWindows()) { throw new PlatformNotSupportedException("Unix shell fixture"); }
        string root = Path.Combine(Path.GetTempPath(), "cold-rust-producer-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        string[] names = ["CARGO_HOME", "RUSTUP_HOME", "PATH"];
        Dictionary<string, string?> saved = names.ToDictionary(name => name, Environment.GetEnvironmentVariable);
        try
        {
            string cargoHome = Path.Combine(root, "cargo"), rustupHome = Path.Combine(root, "rustup");
            string ambientRustup = Path.Combine(root, "ambient-rustup");
            string bin = Path.Combine(root, "tool-bin");
            Directory.CreateDirectory(bin);
            string readyHome = configureRustup ? rustupHome : ambientRustup;
            if (initiallyReady)
            {
                string installed = Path.Combine(readyHome, "toolchains/fixture/lib/rustlib/src/rust/library/Cargo.toml");
                Directory.CreateDirectory(Path.GetDirectoryName(installed)!); File.WriteAllText(installed, "[package]\nname='fixture'\n");
                File.WriteAllText(Path.Combine(readyHome, "ready"), "ready");
            }
            string script = $$"""
                #!/bin/sh
                home="${RUSTUP_HOME:-{{ambientRustup}}}"
                sysroot="$home/toolchains/fixture"
                case "${0##*/}" in
                rustup)
                  case "$1" in
                    run) test -f "$home/ready" || exit 1; printf '%s\n' "$sysroot";;
                    toolchain) /bin/mkdir -p "$sysroot/lib/rustlib/src/rust/library"; printf "[package]\nname='fixture'\n" > "$sysroot/lib/rustlib/src/rust/library/Cargo.toml"; : > "$home/ready";;
                    *) exit 1;;
                  esac;;
                cargo) printf 'cargo 1.99.0 (fixture)\n';;
                rustc) printf '%s\n' "$sysroot";;
                esac
                """;
            foreach (string tool in new[] { "rustup", "cargo", "rustc" })
            {
                string path = Path.Combine(bin, tool); File.WriteAllText(path, script);
                File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
            Environment.SetEnvironmentVariable("CARGO_HOME", configureCargo ? cargoHome : null);
            Environment.SetEnvironmentVariable("RUSTUP_HOME", configureRustup ? rustupHome : null);
            Environment.SetEnvironmentVariable("PATH", bin + Path.PathSeparator + saved["PATH"]);
            Type resolver = Assembly.LoadFrom(Path.GetFullPath(Environment.GetEnvironmentVariable("LUMYTE_TEST_NATIVE_RUNNER")!)).GetType("Lumyte.Build.RustToolchain", true)!;
            async Task<IReadOnlyDictionary<string, string>> ResolveAsync()
            {
                var task = (Task)resolver.GetMethod("ResolveAsync", BindingFlags.Static | BindingFlags.Public)!.Invoke(null, [root, "fixture", true])!;
                await task;
                object result = task.GetType().GetProperty("Result")!.GetValue(task)!;
                Assert.Equal(Path.Combine(bin, "cargo"), resolver.GetProperty("CargoPath")!.GetValue(result));
                Assert.Equal(Path.Combine(bin, "rustc"), resolver.GetProperty("RustcPath")!.GetValue(result));
                return (IReadOnlyDictionary<string, string>)resolver.GetProperty("EnvironmentOverrides")!.GetValue(result)!;
            }
            string source = Path.Combine(root, "native"); Directory.CreateDirectory(source);
            string input = Path.Combine(source, "input.txt"); File.WriteAllText(input, "immutable source");
            IReadOnlyDictionary<string, string> coldEnvironment = await ResolveAsync();
            if (initiallyReady)
            {
                Assert.Equal(configureCargo, coldEnvironment.ContainsKey("CARGO_HOME"));
                Assert.Equal(configureRustup, coldEnvironment.ContainsKey("RUSTUP_HOME"));
                Assert.False(Directory.Exists(Path.Combine(root, "artifacts/build/tools/rustup")));
            }
            else
            {
                Assert.Equal(configureCargo ? cargoHome : Path.Combine(root, "artifacts/build/tools/cargo"), coldEnvironment["CARGO_HOME"]);
                Assert.Equal(configureRustup ? rustupHome : Path.Combine(root, "artifacts/build/tools/rustup"), coldEnvironment["RUSTUP_HOME"]);
            }
            string effectiveRustup = coldEnvironment.GetValueOrDefault("RUSTUP_HOME") ?? (configureRustup ? rustupHome : ambientRustup);
            string sysroot = Path.Combine(effectiveRustup, "toolchains/fixture");
            string sources = Path.Combine(sysroot, "lib/rustlib/src/rust/library/Cargo.toml");
            Assert.True(File.Exists(Path.Combine(effectiveRustup, "ready")));
            NativeBuildDefinition Definition(IReadOnlyDictionary<string, string> environment) => new("legacy:usvg-wasm", "Command", root,
                Path.Combine(root, "Root.csproj"), source, "Release", "browser-wasm",
                new Dictionary<string, string>
                {
                    ["Executable"] = "/bin/sh",
                    ["ToolInputs"] = JsonSerializer.Serialize(new[] { bin, sysroot }),
                    ["Arguments"] = JsonSerializer.Serialize(new[] { "-c", "printf artifact > \"$1/generated.a\"", "fixture", "{output}", "--native-tool-environment", JsonSerializer.Serialize(environment) }),
                    ["OutputFiles"] = "{\"archive\":\"generated.a\"}"
                }, [new("source", input, true, [input])], [], [new("archive", "Artifact", ["Link"], true, "archive.a")]);
            NativeBuildDefinition cold = Definition(coldEnvironment);
            string coldKey = NativeBuildWorker.GetInputKey(cold);
            string[] coldTools = CommandNativeWorker.ToolchainIdentity(cold).ToArray();
            Assert.False(Directory.Exists(Path.Combine(root, "artifacts/native")));
            await new NativeBuildWorker().RunAsync(cold);
            Assert.True(File.Exists(Path.Combine(NativeBuildWorker.GetOutputDirectory(cold), "native-outputs.json")));
            IReadOnlyDictionary<string, string> warmEnvironment = await ResolveAsync();
            NativeBuildDefinition warm = Definition(warmEnvironment);
            Assert.Equal(coldTools, CommandNativeWorker.ToolchainIdentity(warm));
            string warmKey = NativeBuildWorker.GetInputKey(warm);
            if (configureRustup && !configureCargo && !initiallyReady)
            {
                // Preserve the existing resolver's genuinely different omitted-home
                // behavior; normalizing redundant explicit homes must not erase it.
                Assert.Equal(Path.Combine(root, "artifacts/build/tools/cargo"), coldEnvironment["CARGO_HOME"]);
                Assert.False(warmEnvironment.ContainsKey("CARGO_HOME"));
                Assert.NotEqual(coldKey, warmKey);
                Assert.ThrowsAny<IOException>(() => NativeBuildWorker.ReadResult(warm));
                return;
            }
            Assert.Equal(coldKey, warmKey);
            Assert.Single(NativeBuildWorker.ReadResult(warm).Artifacts);
            File.WriteAllText(input, "changed source");
            Assert.NotEqual(warmKey, NativeBuildWorker.GetInputKey(warm));
            File.WriteAllText(input, "immutable source");
            File.AppendAllText(sources, "# changed SDK/tool source payload\n");
            Assert.NotEqual(warmKey, NativeBuildWorker.GetInputKey(warm));
        }
        finally
        {
            foreach (string name in names) { Environment.SetEnvironmentVariable(name, saved[name]); }
            Directory.Delete(root, true);
        }
    }
}

/// <summary>Requires the real root resolver and Unix fake-tool execution support.</summary>
public sealed class UnixRustRunnerFactAttribute : FactAttribute
{
    /// <summary>Reports missing gates rather than silently passing an unexecuted cold-tool test.</summary>
    public UnixRustRunnerFactAttribute()
    {
        if (OperatingSystem.IsWindows()) { Skip = "Unix shell fixture"; }
        else if (Environment.GetEnvironmentVariable("LUMYTE_TEST_NATIVE_RUNNER") is not { Length: > 0 } runner || !File.Exists(runner))
        { Skip = "Set LUMYTE_TEST_NATIVE_RUNNER to the isolated root runner assembly."; }
    }
}

/// <summary>Runs the resolver environment matrix only with an actual isolated runner on Unix.</summary>
public sealed class UnixRustRunnerTheoryAttribute : TheoryAttribute
{
    /// <summary>Reports unsupported hosts or missing real-runner gates explicitly.</summary>
    public UnixRustRunnerTheoryAttribute()
    {
        if (OperatingSystem.IsWindows()) { Skip = "Unix shell fixture"; }
        else if (Environment.GetEnvironmentVariable("LUMYTE_TEST_NATIVE_RUNNER") is not { Length: > 0 } runner || !File.Exists(runner))
        { Skip = "Set LUMYTE_TEST_NATIVE_RUNNER to the isolated root runner assembly."; }
    }
}
