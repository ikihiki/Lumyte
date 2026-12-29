using System.Text.Json;
using Lumyte.Build.Stages;
using Xunit;

namespace Lumyte.Build.Tests;

/// <summary>Exercises actual distribution cache keys against selected external tools and flags.</summary>
public sealed class DistributionToolchainTests
{
    /// <summary>Only the selected pack and external compiler affect the distribution key.</summary>
    [Fact]
    public async Task SelectedToolAndPackBytesChangeKeysButUnselectedSdkDoesNotAsync()
    {
        using var fixture = new Fixture();
        DistributionToolchain.Inputs inputs = await fixture.CaptureAsync();
        CachedBuildStage stage = fixture.Stage(inputs);
        var cache = new BuildStageCache(fixture.Root);
        string original = cache.GetKey(stage);
        Assert.Equal(original, cache.GetKey(stage));
        File.WriteAllText(fixture.Unselected, "different unselected SDK");
        Assert.Equal(original, cache.GetKey(stage));
        Assert.DoesNotContain(inputs.Directories, path => path == fixture.Sdk);
        Assert.DoesNotContain(inputs.Files, path => path == fixture.Unselected);
        File.WriteAllText(fixture.Compiler, "selected compiler changed");
        Assert.NotEqual(original, cache.GetKey(stage));
        string toolChanged = cache.GetKey(stage);
        File.WriteAllText(fixture.PackPayload, "selected workload changed");
        Assert.NotEqual(toolChanged, cache.GetKey(stage));
    }

    /// <summary>Tool payload directories inside ignored repository paths must not use source exclusions.</summary>
    [Fact]
    public async Task InRepositorySdkBinsAndNewToolFilesParticipateInKeyAsync()
    {
        using var fixture = new Fixture(sdkInsideRepository: true);
        string pack = Path.Combine(fixture.Sdk, "packs", "Selected.Native.Tools", "10.0.3");
        string import = Path.Combine(pack, "Sdk", "native.targets");
        Directory.CreateDirectory(Path.GetDirectoryName(import)!);
        File.WriteAllText(import, "<Project />");
        var payloads = new List<string>();
        foreach (string ignoredSourceDirectory in new[] { "bin", "obj", "node_modules" })
        {
            string directory = Path.Combine(pack, ignoredSourceDirectory);
            Directory.CreateDirectory(directory);
            string file = Path.Combine(directory, "selected-tool-payload");
            File.WriteAllText(file, "original payload");
            payloads.Add(file);
        }
        DistributionToolchain.Inputs inputs = await DistributionToolchain.CaptureAsync(fixture.Root, fixture.Dotnet, fixture.Properties, [import], []);
        Assert.Contains(pack, inputs.Directories);
        CachedBuildStage stage = fixture.Stage(inputs);
        Assert.Empty(stage.InputDirectories);
        var cache = new BuildStageCache(fixture.Root);
        foreach (string payload in payloads)
        {
            string before = cache.GetKey(stage);
            File.WriteAllText(payload, "changed selected tool payload");
            Assert.NotEqual(before, cache.GetKey(stage));
        }
        string beforeAddition = cache.GetKey(stage);
        File.WriteAllText(Path.Combine(pack, "bin", "new-tool-file"), "new selected dependency");
        Assert.NotEqual(beforeAddition, cache.GetKey(stage));
    }

    /// <summary>Browser SDK tool names resolve inside the selected tool payload, not arbitrary PATH entries.</summary>
    [Fact]
    public async Task BrowserLogicalToolsResolveSelectedSdkPayloadAsync()
    {
        using var fixture = new Fixture();
        string sdk = Path.Combine(fixture.Parent, "selected-emscripten", "tools");
        string nodeRoot = Path.Combine(fixture.Parent, "selected-node", "tools");
        string extension = OperatingSystem.IsWindows() ? ".exe" : "";
        string emcc = Path.Combine(sdk, "emscripten", "emcc.py");
        string clang = Path.Combine(sdk, "bin", "clang" + extension);
        string linker = Path.Combine(sdk, "bin", "wasm-ld" + extension);
        string optimizer = Path.Combine(sdk, "wasm-opt" + extension);
        string node = Path.Combine(nodeRoot, "bin", "node" + extension);
        foreach (string path in new[] { emcc, clang, linker, optimizer, node })
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "selected SDK tool payload");
        }
        fixture.Properties["RuntimeIdentifier"] = "browser-wasm";
        fixture.Properties["EmscriptenSdkToolsPath"] = sdk;
        fixture.Properties["EmscriptenNodeToolsPath"] = nodeRoot;
        fixture.Properties["ClangExecutable"] = "emcc";
        fixture.Properties["WasmClang"] = "emcc";
        fixture.Properties["WasmLd"] = "wasm-ld";
        fixture.Properties["WasmOpt"] = "wasm-opt";
        fixture.Properties["WasmNativeStrip"] = "true";
        fixture.Properties["NodeExecutable"] = "node";
        DistributionToolchain.Inputs inputs = await fixture.CaptureAsync();
        foreach (string path in new[] { emcc, clang, linker, optimizer, node }) { Assert.Contains(path, inputs.Files); }
        CachedBuildStage stage = fixture.Stage(inputs);
        var cache = new BuildStageCache(fixture.Root);
        string before = cache.GetKey(stage);
        File.WriteAllText(emcc, "changed SDK emcc implementation");
        Assert.NotEqual(before, cache.GetKey(stage));
        File.Delete(emcc);
        await Assert.ThrowsAsync<FileNotFoundException>(() => fixture.CaptureAsync());
    }

    /// <summary>Use only the alternative selected by SDK evaluation when its primary cannot be found.</summary>
    [Fact]
    public async Task NativeCompilerUsesOnlyEvaluatedSdkAlternativeAsync()
    {
        using var fixture = new Fixture();
        fixture.Properties["CppCompilerAndLinker"] = "missing-native-compiler-" + Guid.NewGuid().ToString("N");
        fixture.Properties["CppLinker"] = fixture.Properties["CppCompilerAndLinker"];
        fixture.Properties["CppCompilerAndLinkerAlternative"] = fixture.Compiler;
        DistributionToolchain.Inputs inputs = await fixture.CaptureAsync();
        Assert.Contains(fixture.Compiler, inputs.Files);
        fixture.Properties.Remove("CppCompilerAndLinkerAlternative");
        await Assert.ThrowsAsync<FileNotFoundException>(() => fixture.CaptureAsync());
    }

    /// <summary>Environment values are hashed by the cache and change real operation identity.</summary>
    [Fact]
    public async Task CompilerFlagsChangeDistributionKeyAsync()
    {
        using var fixture = new Fixture();
        CachedBuildStage stage = fixture.Stage(await fixture.CaptureAsync());
        var cache = new BuildStageCache(fixture.Root);
        const string Name = "EMCC_CFLAGS";
        string? previous = Environment.GetEnvironmentVariable(Name);
        try
        {
            Environment.SetEnvironmentVariable(Name, "-O1");
            string before = cache.GetKey(stage);
            Environment.SetEnvironmentVariable(Name, "-O3");
            Assert.NotEqual(before, cache.GetKey(stage));
            Assert.Equal(cache.GetKey(stage), cache.GetKey(stage));
        }
        finally { Environment.SetEnvironmentVariable(Name, previous); }
    }

    /// <summary>Mutable Emscripten caches are not part of selected immutable tool payloads.</summary>
    [Fact]
    public async Task MutableCacheChangesDoNotChangePayloadIdentityAsync()
    {
        using var fixture = new Fixture();
        CachedBuildStage stage = fixture.Stage(await fixture.CaptureAsync());
        var cache = new BuildStageCache(fixture.Root);
        string before = cache.GetKey(stage);
        File.WriteAllText(fixture.MutableCache, "mutable compiler cache");
        Assert.Equal(before, cache.GetKey(stage));
    }

    /// <summary>First-use Python and Emscripten caches cannot change an otherwise identical tool payload.</summary>
    [Fact]
    public async Task FirstUseMutableDirectoriesDoNotChangeToolMembershipAsync()
    {
        using var fixture = new Fixture();
        Directory.Delete(Path.GetDirectoryName(fixture.MutableCache)!, true);
        CachedBuildStage original = fixture.Stage(await fixture.CaptureAsync());
        var cache = new BuildStageCache(fixture.Root);
        string before = cache.GetKey(original);
        Directory.CreateDirectory(Path.GetDirectoryName(fixture.MutableCache)!);
        File.WriteAllText(fixture.MutableCache, "first generated cache");
        string bytecode = Path.Combine(Path.GetDirectoryName(fixture.Import)!, "__pycache__");
        Directory.CreateDirectory(bytecode);
        File.WriteAllText(Path.Combine(bytecode, "tool.pyc"), "generated bytecode");
        CachedBuildStage after = fixture.Stage(await fixture.CaptureAsync());
        Assert.Equal(before, cache.GetKey(original));
        Assert.Equal(before, cache.GetKey(after));
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(fixture.Import)!, "new-immutable-tool"), "new tool");
        Assert.NotEqual(before, cache.GetKey(original));
    }

    /// <summary>Assets resolve the actual versioned native compiler package, without package-parent scans.</summary>
    [Fact]
    public async Task AssetsSelectExactIlCompilerPackageAsync()
    {
        using var fixture = new Fixture();
        string folder = Path.Combine(fixture.Parent, "packages");
        string package = Path.Combine(folder, "runtime.linux-x64.microsoft.dotnet.ilcompiler", "10.0.3");
        Directory.CreateDirectory(package);
        string compiler = Path.Combine(package, "ilc.bin");
        File.WriteAllText(compiler, "ilc");
        string assets = Path.Combine(fixture.Root, "project.assets.json");
        File.WriteAllText(assets, JsonSerializer.Serialize(new
        {
            packageFolders = new Dictionary<string, object> { [folder + Path.DirectorySeparatorChar] = new { } },
            libraries = new Dictionary<string, object> { ["runtime.linux-x64.Microsoft.DotNet.ILCompiler/10.0.3"] = new { path = "runtime.linux-x64.microsoft.dotnet.ilcompiler/10.0.3" } },
        }));
        DistributionToolchain.Inputs inputs = await DistributionToolchain.CaptureAsync(fixture.Root, fixture.Dotnet, fixture.Properties, [fixture.Import], [assets]);
        var cache = new BuildStageCache(fixture.Root);
        CachedBuildStage stage = fixture.Stage(inputs);
        string before = cache.GetKey(stage);
        File.WriteAllText(compiler, "ilc patched at same version");
        Assert.NotEqual(before, cache.GetKey(stage));
        Assert.DoesNotContain(folder, inputs.Directories);
    }

    /// <summary>Declared custom closures cannot silently select the parent dotnet installation.</summary>
    [Fact]
    public async Task BroadSdkRootAndMissingExplicitToolFailAsync()
    {
        using var fixture = new Fixture();
        fixture.Properties["LumyteDistributionToolInputs"] = fixture.Sdk;
        await Assert.ThrowsAsync<InvalidDataException>(() => fixture.CaptureAsync());
        fixture.Properties["LumyteDistributionToolInputs"] = Path.Combine(fixture.Parent, "missing-tool");
        await Assert.ThrowsAsync<FileNotFoundException>(() => fixture.CaptureAsync());
    }

    /// <summary>Missing native payload discovery is a hard failure, never an unsupported-cache bypass.</summary>
    [Theory]
    [InlineData("PublishAot", "true")]
    [InlineData("RuntimeIdentifier", "browser-wasm")]
    public async Task UnresolvedNativeDistributionPayloadFailsAsync(string property, string value)
    {
        using var fixture = new Fixture();
        fixture.Properties[property] = value;
        await Assert.ThrowsAsync<InvalidDataException>(() => fixture.CaptureAsync());
    }

    /// <summary>Mutation during execution is rejected rather than saved under the earlier tool key.</summary>
    [Fact]
    public async Task PostExecutionRehashRejectsMutatedToolAsync()
    {
        using var fixture = new Fixture();
        CachedBuildStage stage = fixture.Stage(await fixture.CaptureAsync());
        var cache = new BuildStageCache(fixture.Root);
        bool executed = false;
        await Assert.ThrowsAsync<InvalidDataException>(() => cache.ExecuteAsync(stage, _ =>
        {
            executed = true;
            Directory.CreateDirectory(Path.Combine(fixture.Root, "artifacts/distribution/out"));
            File.WriteAllText(Path.Combine(fixture.Root, "artifacts/distribution/out/result"), "result");
            File.WriteAllText(fixture.Compiler, "tool changed during publish");
            return Task.CompletedTask;
        }));
        Assert.True(executed);
    }

    private sealed class Fixture : IDisposable
    {
        internal string Parent { get; } = Path.Combine(Path.GetTempPath(), "lumyte-distribution-" + Guid.NewGuid().ToString("N"));
        internal string Root => Path.Combine(Parent, "repository");
        internal string Sdk { get; }
        internal string Dotnet => Path.Combine(Sdk, "dotnet");
        internal string Compiler => Path.Combine(Parent, "native-tool", "compiler");
        internal string Import => Path.Combine(Sdk, "packs", "Selected.WebAssembly.Tools", "10.0.3", "Sdk", "tools.targets");
        internal string PackPayload => Path.Combine(Path.GetDirectoryName(Import)!, "compiler.bin");
        internal string MutableCache => Path.Combine(Path.GetDirectoryName(Import)!, "cache", "generated");
        internal string Unselected => Path.Combine(Sdk, "sdk", "unselected", "tool.bin");
        internal Dictionary<string, string> Properties { get; } = [];
        internal Fixture(bool sdkInsideRepository = false)
        {
            Sdk = sdkInsideRepository ? Path.Combine(Root, "artifacts/dev-env/dotnet") : Path.Combine(Parent, "dotnet");
            foreach (string path in new[] { Root, Sdk, Path.GetDirectoryName(Compiler)!, Path.GetDirectoryName(Import)!, Path.GetDirectoryName(MutableCache)!, Path.GetDirectoryName(Unselected)! }) { Directory.CreateDirectory(path); }
            File.WriteAllText(Dotnet, "test driver, not an executable probe");
            File.WriteAllText(Compiler, "selected native compiler");
            File.WriteAllText(Import, "<Project />");
            File.WriteAllText(PackPayload, "selected workload compiler");
            File.WriteAllText(MutableCache, "initial mutable cache");
            File.WriteAllText(Unselected, "unselected SDK version");
            Properties["NativeCompiler"] = Compiler;
        }
        internal Task<DistributionToolchain.Inputs> CaptureAsync() => DistributionToolchain.CaptureAsync(Root, Dotnet, Properties, [Import], []);
        internal CachedBuildStage Stage(DistributionToolchain.Inputs inputs) => new("distribution-test", inputs.Files, ["artifacts/distribution/out"], new Dictionary<string, string> { ["PrerequisiteIdentity"] = "prepared-managed-key" })
        { SdkToolDirectories = inputs.Directories, EnvironmentNames = DistributionToolchain.ActiveEnvironmentNames };
        public void Dispose() => Directory.Delete(Parent, true);
    }
}
