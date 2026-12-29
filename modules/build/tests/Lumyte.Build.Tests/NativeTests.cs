using Lumyte.Build.Native;
using Xunit;

namespace Lumyte.Build.Tests;

/// <summary>Represents native tests for the build engine.</summary>
public sealed class NativeTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "lumyte-native-" + Guid.NewGuid().ToString("N"));
    /// <summary>Performs native tests for the build operation.</summary>
    public NativeTests() { Directory.CreateDirectory(_root); File.WriteAllText(Path.Combine(_root, "CMakeLists.txt"), "project(test)"); }
    EvaluatedNativeItem Build => new("LumyteCMakeBuild", ".", new Dictionary<string, string> { ["Id"] = "test", ["CMakeTarget"] = "tiny", ["ArtifactKind"] = "SharedLibrary" });
    IReadOnlyList<NativeBuildDefinition> Read(params EvaluatedNativeItem[] extras) => NativeDeclarationReader.Read(_root, "test.csproj", "Release", null, new[] { Build }.Concat(extras));
    /// <summary>Verifies empty required glob survives and fails.</summary>
    [Fact] public void EmptyRequiredGlobSurvivesAndFails() => Assert.Throws<InvalidOperationException>(() => Read(new EvaluatedNativeItem("LumyteNativeInput", "headers", new Dictionary<string, string> { ["Build"] = "test", ["Path"] = "missing/**/*.h" })));
    /// <summary>Verifies optional empty glob is recorded.</summary>
    [Fact] public void OptionalEmptyGlobIsRecorded() => Assert.Empty(Read(new EvaluatedNativeItem("LumyteNativeInput", "headers", new Dictionary<string, string> { ["Build"] = "test", ["Path"] = "missing/**/*.h", ["Required"] = "false" })).Single().Inputs.Single().Files);
    /// <summary>Verifies unknown build reference fails.</summary>
    [Fact] public void UnknownBuildReferenceFails() => Assert.Throws<InvalidOperationException>(() => Read(new EvaluatedNativeItem("LumyteNativeOutput", "Library", new Dictionary<string, string> { ["Build"] = "wrong", ["Usage"] = "Runtime" })));
    /// <summary>Verifies link requires consumer.</summary>
    [Fact] public void LinkRequiresConsumer() => Assert.Throws<InvalidOperationException>(() => Read(new EvaluatedNativeItem("LumyteNativeOutput", "Library", new Dictionary<string, string> { ["Build"] = "test", ["Usage"] = "Link" })));
    /// <summary>Verifies runtime role is preserved.</summary>
    [Fact] public void RuntimeRoleIsPreserved() => Assert.Equal("Runtime", Read(new EvaluatedNativeItem("LumyteNativeOutput", "Library", new Dictionary<string, string> { ["Build"] = "test", ["Usage"] = "Runtime" })).Single().Outputs.Single().Usage.Single());
    /// <summary>Verifies wrong host fails.</summary>
    [Fact] public void WrongHostFails() => Assert.Throws<InvalidOperationException>(() => NativeDeclarationReader.Read(_root, "test.csproj", "Release", "browser-wasm", [Build]));
    /// <summary>Verifies source escape fails.</summary>
    [Fact] public void SourceEscapeFails() => Assert.Throws<InvalidOperationException>(() => NativeDeclarationReader.Read(_root, "test.csproj", "Release", null, [Build with { Include = "../escape" }]));
    /// <summary>Verifies input escape fails.</summary>
    [Fact] public void InputEscapeFails() => Assert.Throws<InvalidOperationException>(() => Read(new EvaluatedNativeItem("LumyteNativeInput", "escape", new Dictionary<string, string> { ["Build"] = "test", ["Path"] = "../*.h" })));
    /// <summary>Verifies generated output escape fails.</summary>
    [Fact] public void GeneratedOutputEscapeFails() => Assert.Throws<InvalidOperationException>(() => Read(new EvaluatedNativeItem("LumyteNativeOutput", "../evil", new Dictionary<string, string> { ["Build"] = "test", ["Origin"] = "BuildOutput", ["Usage"] = "Compile" })));
    /// <summary>Verifies environment value is not serialized.</summary>
    [Fact]
    public void EnvironmentValueIsNotSerialized()
    {
        const string Name = "LUMYTE_NATIVE_TEST_SECRET"; Environment.SetEnvironmentVariable(Name, "secret-value");
        try { NativeBuildDefinition def = Read(new EvaluatedNativeItem("LumyteNativeEnvironment", Name, new Dictionary<string, string> { ["Build"] = "test" })).Single(); Assert.DoesNotContain("secret-value", System.Text.Json.JsonSerializer.Serialize(def)); }
        finally { Environment.SetEnvironmentVariable(Name, null); }
    }

    /// <summary>Verifies intrinsic metadata does not enter options.</summary>
    [Fact]
    public void IntrinsicMetadataDoesNotEnterOptions()
    {
        var metadata = Build.Metadata.ToDictionary(p => p.Key, p => p.Value);
        metadata["FullPath"] = "/sdk/huge"; metadata["ModifiedTime"] = "today";
        NativeBuildDefinition definition = NativeDeclarationReader.Read(_root, "test.csproj", "Release", null, [Build with { Metadata = metadata }]).Single();
        Assert.DoesNotContain("FullPath", definition.Options.Keys);
        Assert.Equal(Read().Single().Options, definition.Options);
    }
    /// <summary>Verifies unknown custom metadata fails.</summary>
    [Fact]
    public void UnknownCustomMetadataFails()
    {
        var metadata = Build.Metadata.ToDictionary(p => p.Key, p => p.Value); metadata["Typo"] = "value";
        Assert.Throws<InvalidOperationException>(() => NativeDeclarationReader.Read(_root, "test.csproj", "Release", null, [Build with { Metadata = metadata }]));
    }
    /// <summary>Verifies output writer rejects collisions and escapes.</summary>
    [Fact]
    public void OutputWriterRejectsCollisionsAndEscapes()
    {
        string a = Path.Combine(_root, "a"); string b = Path.Combine(_root, "b"); File.WriteAllText(a, "a"); File.WriteAllText(b, "b");
        Assert.Throws<InvalidOperationException>(() => NativeOutputProjectWriter.Write(Path.Combine(_root, "o.proj"),
            [new([new(a, "Artifact", ["Runtime"], "same", true), new(b, "Artifact", ["Runtime"], "same", true)])], "linux-x64"));
        Assert.Throws<InvalidOperationException>(() => NativeOutputProjectWriter.Write(Path.Combine(_root, "o.proj"),
            [new([new(a, "Artifact", ["Runtime"], "../outside", true)])], "linux-x64"));
    }

    /// <summary>Cargo executable declarations carry an explicit binary and executable output role.</summary>
    [Fact]
    public void CargoExecutableUsesGenericDeclaration()
    {
        File.WriteAllText(Path.Combine(_root, "Cargo.toml"), "[package]");
        NativeBuildDefinition definition = NativeDeclarationReader.Read(_root, "test.csproj", "Release", null,
            [new("LumyteCargoBuild", "Cargo.toml", new Dictionary<string, string>
                { ["Id"] = "arbitrary-tool", ["Package"] = "unregistered-package", ["Binary"] = "custom-bin", ["ArtifactKind"] = "bin" }),
             new("LumyteNativeOutput", "Executable", new Dictionary<string, string>
                { ["Build"] = "arbitrary-tool", ["Usage"] = "Runtime;Publish", ["Destination"] = "tools/helper" })]).Single();
        Assert.Equal("Cargo", definition.Kind);
        Assert.Equal("custom-bin", definition.Options["Binary"]);
        Assert.Equal("Executable", definition.Outputs.Single().Include);
    }

    /// <summary>Verifies cargo defaults pin toolchain and capture compiler environment.</summary>
    [Fact]
    public void CargoDefaultsPinToolchainAndCaptureCompilerEnvironment()
    {
        const string Profile = "CARGO_PROFILE_RELEASE_LTO";
        string? oldProfile = Environment.GetEnvironmentVariable(Profile);
        string? oldFlags = Environment.GetEnvironmentVariable("CPPFLAGS");
        Environment.SetEnvironmentVariable(Profile, "thin");
        Environment.SetEnvironmentVariable("CPPFLAGS", "-DPRIVATE_FLAG");
        try
        {
            File.WriteAllText(Path.Combine(_root, "Cargo.toml"), "[package]");
            NativeBuildDefinition definition = NativeDeclarationReader.Read(_root, "test.csproj", "Release", null,
                [new("LumyteCargoBuild", "Cargo.toml", new Dictionary<string, string> { ["Package"] = "tiny", ["ArtifactKind"] = "cdylib" })]).Single();
            Assert.Equal(NativeDeclarationReader.DefaultRustToolchain, definition.Options["RustToolchain"]);
            Assert.Contains(definition.Environment, e => e.Name == Profile && e.IsSet);
            Assert.Contains(definition.Environment, e => e.Name == "CPPFLAGS" && e.IsSet);
            Assert.DoesNotContain("PRIVATE_FLAG", System.Text.Json.JsonSerializer.Serialize(definition));
        }
        finally { Environment.SetEnvironmentVariable(Profile, oldProfile); Environment.SetEnvironmentVariable("CPPFLAGS", oldFlags); }
    }

    /// <summary>Compiler-wrapper and target-specific bindgen flags are hashed rather than serialized in plaintext.</summary>
    [Theory]
    [InlineData("RUSTC_WRAPPER")]
    [InlineData("BINDGEN_EXTRA_CLANG_ARGS")]
    [InlineData("BINDGEN_EXTRA_CLANG_ARGS_x86_64_unknown_linux_gnu")]
    public void CargoCapturesCompilerWrapperAndBindgenInputs(string name)
    {
        string? original = Environment.GetEnvironmentVariable(name);
        try
        {
            Environment.SetEnvironmentVariable(name, "fixture-compiler-input");
            File.WriteAllText(Path.Combine(_root, "Cargo.toml"), "[package]");
            NativeBuildDefinition definition = Read().Single();
            Assert.Contains(definition.Environment, input => input.Name == name && input.IsSet);
            Assert.DoesNotContain("fixture-compiler-input", System.Text.Json.JsonSerializer.Serialize(definition));
        }
        finally { Environment.SetEnvironmentVariable(name, original); }
    }

    /// <summary>A consumer-selected link name is a private projection, not a producer inventory mutation.</summary>
    [Fact]
    public void LinkProjectionPreservesRequestedModuleNameAndRepairsChangedBytes()
    {
        string artifact = Path.Combine(_root, "libunknown.a");
        File.WriteAllText(artifact, "static archive bytes");
        var result = new NativeBuildResult([new(artifact, "Artifact", ["Link"], "unknown.a", true)]);
        string project = Path.Combine(_root, "consumer.proj");
        NativeOutputProjectWriter.Write(project, [result], "browser-wasm");
        var xml = System.Xml.Linq.XDocument.Load(project);
        string projected = (string)Assert.Single(xml.Descendants("LumyteResolvedNativeOutput")).Attribute("Include")!;
        Assert.Equal("unknown.a", Path.GetFileName(projected));
        Assert.NotEqual(artifact, projected);
        Assert.Equal(File.ReadAllBytes(artifact), File.ReadAllBytes(projected));
        File.WriteAllText(projected, "tampered input");
        NativeOutputProjectWriter.Write(project, [result], "browser-wasm");
        Assert.Equal(File.ReadAllBytes(artifact), File.ReadAllBytes(projected));
        Assert.Equal("libunknown.a", Path.GetFileName(artifact));
    }

    /// <summary>Literal script arguments must never be treated as paths when constructing producer keys.</summary>
    [Fact]
    public void ScriptArgumentBackslashesCannotAliasForwardSlashes()
    {
        string script = Path.Combine(_root, "produce.py"); File.WriteAllText(script, "# metadata fixture");
        string executable = Environment.ProcessPath ?? throw new InvalidOperationException("Test host executable is unavailable.");
        NativeBuildDefinition Definition(string argument) => new("unregistered-script", "Python", _root, Path.Combine(_root, "consumer.proj"), script,
            "Release", "linux-x64", new Dictionary<string, string>
            {
                ["Executable"] = executable,
                ["Arguments"] = System.Text.Json.JsonSerializer.Serialize(new[] { argument }),
            }, [], [], []);
        Assert.NotEqual(NativeBuildWorker.GetInputKey(Definition(@"a\b")), NativeBuildWorker.GetInputKey(Definition("a//b")));
    }

    /// <summary>Performs excluded host is rejected before native execution for the build operation.</summary>
    /// <param name="cargo">The cargo used by this operation.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExcludedHostIsRejectedBeforeNativeExecution(bool cargo)
    {
        var metadata = Build.Metadata.ToDictionary(p => p.Key, p => p.Value);
        metadata["SupportedRids"] = "unsupported-host";
        EvaluatedNativeItem declaration = Build with { Metadata = metadata };
        if (cargo)
        {
            File.WriteAllText(Path.Combine(_root, "Cargo.toml"), "[package]");
            metadata.Remove("CMakeTarget"); metadata["Package"] = "tiny"; metadata["ArtifactKind"] = "cdylib";
            declaration = new("LumyteCargoBuild", "Cargo.toml", metadata);
        }
        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() =>
            NativeDeclarationReader.Read(_root, "test.csproj", "Release", null, [declaration]));
        Assert.Contains("does not support runtime", exception.Message);
    }
    /// <summary>Performs dispose for the build operation.</summary>
    public void Dispose() => Directory.Delete(_root, true);
}
