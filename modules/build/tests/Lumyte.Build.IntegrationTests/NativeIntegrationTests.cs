using System.Diagnostics;
using Lumyte.Build.Native;
using Xunit;

namespace Lumyte.Build.IntegrationTests;

/// <summary>Represents native integration tests for the build engine.</summary>
public sealed class NativeIntegrationTests
{


    /// <summary>Verifies declared native hook builds runs and publishes real consumer.</summary>
    [NativeRunnerFact]
    public async Task DeclaredNativeHookBuildsRunsAndPublishesRealConsumerAsync()
    {
        string runner = Path.GetFullPath(Environment.GetEnvironmentVariable("LUMYTE_TEST_NATIVE_RUNNER")!);
        Assert.True(File.Exists(runner), "Provision the isolated runner DLL before running this test.");
        var repository = new DirectoryInfo(AppContext.BaseDirectory);
        while (repository is not null && !File.Exists(Path.Combine(repository.FullName, "modules/build/src/Lumyte.Build/MSBuild/Lumyte.Native.targets")))
        {
            repository = repository.Parent;
        }

        Assert.NotNull(repository);
        string targets = Path.Combine(repository.FullName, "modules/build/src/Lumyte.Build/MSBuild/Lumyte.Native.targets");
        string root = Path.Combine(Path.GetTempPath(), "lumyte-native-hook-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "native"));
        try
        {
            await File.WriteAllTextAsync(Path.Combine(root, "native", "CMakeLists.txt"),
                "cmake_minimum_required(VERSION 3.20)\nproject(tiny LANGUAGES CXX)\nadd_library(tiny SHARED tiny.cpp)\nset_target_properties(tiny PROPERTIES WINDOWS_EXPORT_ALL_SYMBOLS ON)\n");
            await File.WriteAllTextAsync(Path.Combine(root, "native", "tiny.cpp"), "extern \"C\" int add(int a,int b){return a+b;}\n");
            var xml = new System.Xml.Linq.XDocument(new System.Xml.Linq.XElement("Project",
                new System.Xml.Linq.XAttribute("Sdk", "Microsoft.NET.Sdk"),
                new System.Xml.Linq.XElement("PropertyGroup",
                    new System.Xml.Linq.XElement("TargetFramework", "net10.0"),
                    new System.Xml.Linq.XElement("OutputType", "Exe"),
                    new System.Xml.Linq.XElement("LumyteRepositoryRoot", root),
                    new System.Xml.Linq.XElement("LumyteNativeRunner", runner)),
                new System.Xml.Linq.XElement("ItemGroup",
                    new System.Xml.Linq.XElement("LumyteCMakeBuild", new System.Xml.Linq.XAttribute("Include", "native"),
                        new System.Xml.Linq.XElement("Id", "tiny"),
                        new System.Xml.Linq.XElement("CMakeTarget", "tiny"),
                        new System.Xml.Linq.XElement("ArtifactKind", "SharedLibrary"),
                        new System.Xml.Linq.XElement("Generator", "Unix Makefiles")),
                    new System.Xml.Linq.XElement("LumyteNativeOutput", new System.Xml.Linq.XAttribute("Include", "Library"),
                        new System.Xml.Linq.XElement("Build", "tiny"),
                        new System.Xml.Linq.XElement("Usage", "Runtime;Publish;Pack"))),
                new System.Xml.Linq.XElement("Import", new System.Xml.Linq.XAttribute("Project", targets))));


            await File.AppendAllTextAsync(Path.Combine(root, "native", "CMakeLists.txt"),
                "file(WRITE \"${LUMYTE_NATIVE_OUTPUT}/runtime-only.txt\" \"runtime\")\nfile(WRITE \"${LUMYTE_NATIVE_OUTPUT}/publish-only.txt\" \"publish\")\n");
            foreach ((string? name, string? usage) in new[] { ("runtime-only.txt", "Runtime"), ("publish-only.txt", "Publish") })
            {
                xml.Root!.Element("ItemGroup")!.Add(new System.Xml.Linq.XElement("LumyteNativeOutput",
                    new System.Xml.Linq.XAttribute("Include", name),
                    new System.Xml.Linq.XElement("Build", "tiny"),
                    new System.Xml.Linq.XElement("Origin", "BuildOutput"),
                    new System.Xml.Linq.XElement("Usage", usage)));
            }

            xml.Root!.Add(new System.Xml.Linq.XElement("Target",
                new System.Xml.Linq.XAttribute("Name", "InspectNativeMetadata"),
                new System.Xml.Linq.XAttribute("DependsOnTargets", "BuildLumyteDeclaredNative"),
                new System.Xml.Linq.XElement("ItemGroup",
                    new System.Xml.Linq.XElement("ObservedNative", new System.Xml.Linq.XAttribute("Include", "@(None)"),
                        new System.Xml.Linq.XAttribute("Condition", "'%(None.Usage)' != ''"))),
                new System.Xml.Linq.XElement("WriteLinesToFile", new System.Xml.Linq.XAttribute("File", "native-metadata.txt"),
                    new System.Xml.Linq.XAttribute("Overwrite", "true"),
                    new System.Xml.Linq.XAttribute("Lines", "@(ObservedNative->'%(Usage)|%(CopyToOutputDirectory)|%(CopyToPublishDirectory)|%(Pack)')"))));
            xml.Save(Path.Combine(root, "Consumer.csproj"));
            await File.WriteAllTextAsync(Path.Combine(root, "Program.cs"), """
                using System.Runtime.InteropServices;
                class Program {
                  [DllImport("tiny", CallingConvention=CallingConvention.Cdecl)] static extern int add(int a,int b);
                  static int Main() => add(20,22) == 42 ? 0 : 1;
                }
                """);
            await RunDotnetAsync(root, "build", "Consumer.csproj", "-c", "Release");

            await RunDotnetAsync(root, Path.Combine(root, "bin/Release/net10.0/Consumer.dll"));
            Assert.True(File.Exists(Path.Combine(root, "bin/Release/net10.0/runtime-only.txt")));
            Assert.False(File.Exists(Path.Combine(root, "bin/Release/net10.0/publish-only.txt")));
            string reused = await RunDotnetAsync(root, "build", "Consumer.csproj", "-c", "Release", "--no-restore",
                "-p:LumyteNativeRunner=", "-p:LUMYTE_BUILD_ASSEMBLY=" + runner);
            Assert.DoesNotContain("Execute Build:", reused);

            await RunDotnetAsync(root, "msbuild", "Consumer.csproj", "-t:InspectNativeMetadata", "-p:Configuration=Release", "-p:NoBuild=true");
            string[] metadata = await File.ReadAllLinesAsync(Path.Combine(root, "native-metadata.txt"));
            Assert.Contains("Runtime|PreserveNewest|Never|false", metadata);
            Assert.Contains("Publish|Never|PreserveNewest|false", metadata);
            Assert.Contains("Pack|Never|Never|true", metadata);
            string publish = Path.Combine(root, "published");
            string output = await RunDotnetAsync(root, "publish", "Consumer.csproj", "-c", "Release", "--no-build", "--no-restore", "-o", publish);
            Assert.DoesNotContain("Execute Build:", output);
            await RunDotnetAsync(root, Path.Combine(publish, "Consumer.dll"));
            Assert.False(File.Exists(Path.Combine(publish, "runtime-only.txt")));
            Assert.True(File.Exists(Path.Combine(publish, "publish-only.txt")));
            string invocations = Assert.Single(Directory.GetDirectories(Path.Combine(root, "obj"), "native-invocations", SearchOption.AllDirectories));
            Assert.NotEmpty(Directory.GetDirectories(invocations));
        }
        finally { Directory.Delete(root, true); }
    }

    /// <summary>Verifies real ms build evaluation accepts cmake target metadata.</summary>
    [Fact]
    public async Task RealMsBuildEvaluationAcceptsCMakeTargetMetadataAsync()
    {
        string root = Path.Combine(Path.GetTempPath(), "lumyte-native-evaluation-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(root, "CMakeLists.txt"), "cmake_minimum_required(VERSION 3.20)\nproject(tiny)\n");
            await File.WriteAllTextAsync(Path.Combine(root, "fixture.csproj"), """
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>
                  <ItemGroup>
                    <LumyteCMakeBuild Include=".">
                      <Id>tiny</Id>
                      <CMakeTarget>tiny</CMakeTarget>
                      <ArtifactKind>SharedLibrary</ArtifactKind>
                      <Generator>Unix Makefiles</Generator>
                    </LumyteCMakeBuild>
                  </ItemGroup>
                </Project>
                """);
            string output = await RunDotnetAsync(root, "msbuild", "fixture.csproj", "-getItem:LumyteCMakeBuild", "-nologo");
            using var json = System.Text.Json.JsonDocument.Parse(output);
            EvaluatedNativeItem[] evaluated = json.RootElement.GetProperty("Items").GetProperty("LumyteCMakeBuild").EnumerateArray()
                .Select(i => new EvaluatedNativeItem("LumyteCMakeBuild", i.GetProperty("Identity").GetString()!,
                    i.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString()!))).ToArray();
            NativeBuildDefinition definition = NativeDeclarationReader.Read(root, "fixture.csproj", "Release", null, evaluated).Single();
            Assert.Equal("tiny", definition.Options["CMakeTarget"]);
            Assert.DoesNotContain("FullPath", definition.Options.Keys);
            Assert.DoesNotContain("DefiningProjectFullPath", definition.Options.Keys);
        }
        finally { Directory.Delete(root, true); }
    }
    /// <summary>Verifies cmake build produces verified library and stable content key.</summary>
    [Fact]
    public async Task CMakeBuildProducesVerifiedLibraryAndStableContentKeyAsync()
    {
        string root = Path.Combine(Path.GetTempPath(), "lumyte-native-integration-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(root, "CMakeLists.txt"), "cmake_minimum_required(VERSION 3.20)\nproject(tiny LANGUAGES CXX)\nadd_library(tiny SHARED tiny.cpp)\nfile(MAKE_DIRECTORY \"${LUMYTE_NATIVE_OUTPUT}/bindings\")\nfile(WRITE \"${LUMYTE_NATIVE_OUTPUT}/bindings/Native.cs\" \"// generated binding\")\n");
            await File.WriteAllTextAsync(Path.Combine(root, "tiny.cpp"), "extern \"C\" int add(int a,int b){return a+b;}\n");
            await File.WriteAllTextAsync(Path.Combine(root, "toolchain.cmake"), "# fixture toolchain\n");
            await File.WriteAllTextAsync(Path.Combine(root, "helper.dat"), "shared input");
            NativeBuildDefinition definition = NativeDeclarationReader.Read(root, "fixture.csproj", "Release", null,
                [new("LumyteCMakeBuild", ".", new Dictionary<string,string> { ["Id"]="tiny", ["CMakeTarget"]="tiny", ["ArtifactKind"]="SharedLibrary", ["Generator"]="Unix Makefiles", ["ToolchainFile"]="toolchain.cmake" }),
                 new("LumyteNativeInput", "helper.dat", new Dictionary<string,string> { ["Build"]="tiny", ["Path"]="helper.dat" }),
                 new("LumyteNativeOutput", "Library", new Dictionary<string,string> { ["Build"]="tiny", ["Usage"]="Runtime;Publish" })]).Single();
            string key = NativeBuildWorker.GetInputKey(definition);
            NativeBuildResult result = await new NativeBuildWorker().RunAsync(definition);
            Assert.True(File.Exists(result.Outputs.Single().Path));
            Assert.Equal(key, NativeBuildWorker.GetInputKey(definition));
            NativeBuildResult repeated = await new NativeBuildWorker().RunAsync(definition);
            Assert.Equal(result.Outputs.Single().Path, repeated.Outputs.Single().Path);

            NativeBuildDefinition secondConsumer = definition with
            {
                Id = "second-consumer",
                Outputs = [
                new("Library", "Artifact", ["Publish"], true, "second/libtiny.so"),
                new("bindings/Native.cs", "BuildOutput", ["Compile"], true, null)]
            };
            Assert.Equal(key, NativeBuildWorker.GetInputKey(secondConsumer));
            // A second consumer must project an existing producer inventory, not trigger another build.
            Directory.Delete(Path.Combine(Path.GetDirectoryName(NativeBuildWorker.GetOutputDirectory(definition))!, "work"), true);
            NativeBuildResult secondResult = NativeBuildWorker.ReadResult(secondConsumer);
            Assert.Equal("Publish", secondResult.Outputs[0].Usage.Single());
            Assert.Equal("second/libtiny.so", secondResult.Outputs[0].Destination);
            Assert.Equal("Compile", secondResult.Outputs[1].Usage.Single());
            Assert.Contains("// generated binding", await File.ReadAllTextAsync(secondResult.Outputs[1].Path!));
            NativeBuildDefinition projectConsumer = secondConsumer with
            {
                Outputs = [new("helper.dat", "Project", ["Runtime"], true, "second/helper.dat")]
            };
            Assert.Equal(key, NativeBuildWorker.GetInputKey(projectConsumer));
            NativeBuildResult projectResult = NativeBuildWorker.ReadResult(projectConsumer);
            Assert.Equal("shared input", await File.ReadAllTextAsync(Assert.Single(projectResult.Outputs).Path!));
            Assert.Equal("second/helper.dat", projectResult.Outputs[0].Destination);
            Assert.False(Directory.Exists(Path.Combine(Path.GetDirectoryName(NativeBuildWorker.GetOutputDirectory(definition))!, "work")));
            Assert.DoesNotContain("Usage", await File.ReadAllTextAsync(Path.Combine(NativeBuildWorker.GetOutputDirectory(definition), "native-outputs.json")));
            NativeBuildResult staged = NativeBuildWorker.ReadResult(definition);
            Assert.Equal(result.Outputs.Single().Path, staged.Outputs.Single().Path);
            Assert.DoesNotContain(root, await File.ReadAllTextAsync(Path.Combine(NativeBuildWorker.GetOutputDirectory(definition), "native-outputs.json")));

            string relocatedRoot = root + "-relocated";
            try
            {
                Directory.CreateDirectory(relocatedRoot);
                foreach (string? name in new[] { "CMakeLists.txt", "tiny.cpp", "toolchain.cmake", "helper.dat" })
                {
                    File.Copy(Path.Combine(root, name), Path.Combine(relocatedRoot, name));
                }

                NativeBuildDefinition relocated = NativeBuildWorker.Rebase(definition, relocatedRoot);
                Assert.Equal(key, NativeBuildWorker.GetInputKey(relocated));
                string sourceOutputs = NativeBuildWorker.GetOutputDirectory(definition);
                string targetOutputs = NativeBuildWorker.GetOutputDirectory(relocated);
                foreach (string sourceFile in Directory.EnumerateFiles(sourceOutputs, "*", SearchOption.AllDirectories))
                {
                    string targetFile = Path.Combine(targetOutputs, Path.GetRelativePath(sourceOutputs, sourceFile));
                    Directory.CreateDirectory(Path.GetDirectoryName(targetFile)!); File.Copy(sourceFile, targetFile);
                }
                Assert.StartsWith(relocatedRoot, NativeBuildWorker.ReadResult(relocated).Outputs.Single().Path);
            }
            finally
            {
                if (Directory.Exists(relocatedRoot))
                {
                    Directory.Delete(relocatedRoot, true);
                }
            }
            string consumer = Path.Combine(root, "consumer"); Directory.CreateDirectory(consumer);
            string outputProject = Path.Combine(consumer, "native.proj");
            NativeOutputProjectWriter.Write(outputProject, [staged], definition.RuntimeIdentifier);
            await File.WriteAllTextAsync(Path.Combine(consumer, "consumer.csproj"), """
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework></PropertyGroup>
                  <Target Name="ConsumeNative" BeforeTargets="PrepareForBuild">
                    <MSBuild Projects="native.proj" Targets="GetNativeOutputs">
                      <Output TaskParameter="TargetOutputs" ItemName="ResolvedNative" />
                    </MSBuild>
                    <ItemGroup>
                      <None Include="@(ResolvedNative)" Condition="'%(ResolvedNative.Usage)' == 'Runtime'">
                        <Link>%(ResolvedNative.Destination)</Link>
                        <CopyToOutputDirectory>PreserveNewest</CopyToOutputDirectory>
                      </None>
                    </ItemGroup>
                  </Target>
                </Project>
                """);
            await File.WriteAllTextAsync(Path.Combine(consumer, "Program.cs"), """
                using System.Runtime.InteropServices;
                class Program {
                    [DllImport("tiny", CallingConvention=CallingConvention.Cdecl)] static extern int add(int a, int b);
                    static int Main() => add(20, 22) == 42 ? 0 : 1;
                }
                """);
            await RunDotnetAsync(consumer, "build", "consumer.csproj", "-c", "Release");
            await RunDotnetAsync(consumer, Path.Combine(consumer, "bin", "Release", "net10.0", "consumer.dll"));

        }
        finally { Directory.Delete(root, true); }
    }
    /// <summary>Verifies cargo build selects requested crate artifact.</summary>
    [Fact]
    public async Task CargoBuildSelectsRequestedCrateArtifactAsync()
    {
        string root = Path.Combine(Path.GetTempPath(), "lumyte-cargo-integration-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "src"));
        try
        {
            await File.WriteAllTextAsync(Path.Combine(root, "Cargo.toml"), "[package]\nname=\"tiny_native\"\nversion=\"0.1.0\"\nedition=\"2021\"\n[lib]\ncrate-type=[\"cdylib\",\"staticlib\"]\n");
            await File.WriteAllTextAsync(Path.Combine(root, "Cargo.lock"), "version = 4\n[[package]]\nname = \"tiny_native\"\nversion = \"0.1.0\"\n");
            await File.WriteAllTextAsync(Path.Combine(root, "src", "lib.rs"), "#[no_mangle] pub extern \"C\" fn add(a:i32,b:i32)->i32 {a+b}\n");
            NativeBuildDefinition definition = NativeDeclarationReader.Read(root, "fixture.csproj", "Release", null,
                [new("LumyteCargoBuild", "Cargo.toml", new Dictionary<string,string> { ["Id"]="tiny", ["Package"]="tiny_native", ["ArtifactKind"]="cdylib" }),
                 new("LumyteNativeOutput", "Library", new Dictionary<string,string> { ["Build"]="tiny", ["Usage"]="Runtime" })]).Single();
            string cargo = Environment.GetEnvironmentVariable("LUMYTE_TEST_CARGO") ?? NativeBuildWorker.FindCargo(root);
            NativeBuildResult result = await new Lumyte.Build.Cargo.CargoWorker(cargo).ExecuteAsync(definition, Path.Combine(root, "artifacts"));
            Assert.True(File.Exists(result.Outputs.Single().Path));
            Assert.DoesNotContain(".a", result.Outputs.Single().Path!);
            Assert.Empty(Directory.GetFiles(Path.Combine(root, "artifacts/cargo"), OperatingSystem.IsWindows() ? "tiny_native.lib" : "libtiny_native.a", SearchOption.AllDirectories));
        }
        finally { Directory.Delete(root, true); }
    }

    static async Task<string> RunDotnetAsync(string directory, params string[] arguments)
    {
        var start = new System.Diagnostics.ProcessStartInfo("dotnet")
        {
            WorkingDirectory = directory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using Process process = System.Diagnostics.Process.Start(start)!;
        Task<string> stdout = process.StandardOutput.ReadToEndAsync(); Task<string> stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch { process.Kill(true); await process.WaitForExitAsync(); throw; }
        string output = await stdout;
        Assert.True(process.ExitCode == 0, output + await stderr);
        return output;
    }
}


// Explicit opt-in prevents an absent runner from being mistaken for successful integration coverage.
/// <summary>Represents native runner fact attribute for the build engine.</summary>
public sealed class NativeRunnerFactAttribute : FactAttribute
{
    /// <summary>Performs native runner fact attribute for the build operation.</summary>
    public NativeRunnerFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("LUMYTE_TEST_NATIVE_RUNNER")))
        {
            Skip = "Set LUMYTE_TEST_NATIVE_RUNNER to a provisioned isolated _build.dll.";
        }
    }
}
