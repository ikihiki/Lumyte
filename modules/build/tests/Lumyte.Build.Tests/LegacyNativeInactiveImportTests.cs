using System.Diagnostics;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using Xunit;

namespace Lumyte.Build.Tests;

/// <summary>Checks evaluated Parley import inactivity without native compilation or provisioning.</summary>
public sealed class LegacyNativeInactiveImportTests
{
    private const string NativeImport = "native/lumyte_text_parley/Native.Build.targets";
    private static string Repository
    {
        get
        {
            string? directory = AppContext.BaseDirectory;
            while (directory is not null && !File.Exists(Path.Combine(directory, "build/_build.csproj"))) { directory = Path.GetDirectoryName(directory); }
            return directory ?? throw new DirectoryNotFoundException("Run isolated test artifacts beneath the repository.");
        }
    }
    private static string Dotnet => Environment.GetEnvironmentVariable("DOTNET_HOST_PATH")
        ?? Path.GetFullPath(Path.Combine(System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", "..", OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet"));
    /// <summary>Real target evaluation disables native None items only under browser conditions.</summary>
    [Theory]
    [InlineData("browser-wasm", "", "true", 0, true)]
    [InlineData("", "true", "true", 0, true)]
    [InlineData("", "", "true", 0, false)]
    [InlineData("", "", "false", 2, false)]
    public async Task RealTargetMetadataAgreesWithInactiveDeclarationAsync(string rid, string browser, string enabled, int items, bool inactive)
    {
        string root = Path.Combine(Path.GetTempPath(), "parley-import-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string project = Path.Combine(root, "fixture.proj");
            new XDocument(new XElement("Project",
                new XElement("PropertyGroup", new XElement("RuntimeIdentifier", rid), new XElement("LumyteParleyBrowser", browser), new XElement("LumyteBuildParleyNative", enabled)),
                new XElement("Import", new XAttribute("Project", Path.Combine(Repository, NativeImport))))).Save(project);
            var start = new ProcessStartInfo(Dotnet) { WorkingDirectory = root, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (string argument in new[] { "msbuild", project, "-nologo", "-getProperty:RuntimeIdentifier,LumyteParleyBrowser,LumyteBuildParleyNative,MSBuildAllProjects", "-getItem:None,LumyteCargoBuild,LumyteNativeOutput" }) { start.ArgumentList.Add(argument); }
            using Process process = Process.Start(start)!;
            Task<string> stdout = process.StandardOutput.ReadToEndAsync(), stderr = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            Assert.True(process.ExitCode == 0, await stderr);
            JsonNode data = JsonNode.Parse(await stdout)!;
            Assert.Equal(items, data["Items"]!["None"]!.AsArray().Count);
            Assert.Equal(inactive || enabled == "false" ? 0 : 1, data["Items"]!["LumyteCargoBuild"]!.AsArray().Count);
            Assert.Equal(inactive || enabled == "false" ? 0 : 3, data["Items"]!["LumyteNativeOutput"]!.AsArray().Count);
        }
        finally { Directory.Delete(root, true); }
    }
}
