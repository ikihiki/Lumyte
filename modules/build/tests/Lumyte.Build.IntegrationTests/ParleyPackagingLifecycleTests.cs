using Lumyte.Build.Execution;
using Xunit;

namespace Lumyte.Build.IntegrationTests;

/// <summary>Pack staging cannot mutate a compilation plan's distribution inputs.</summary>
public sealed class ParleyPackagingLifecycleTests
{
    /// <summary>The production import stages package assets only when the package validation target runs.</summary>
    [NativeRunnerFact]
    public async Task BuildLeavesPackageInventoryUnchangedAndPackStagesPreparedAssetsAsync()
    {
        string runner = Path.GetFullPath(Environment.GetEnvironmentVariable("LUMYTE_TEST_NATIVE_RUNNER")!);
        string repository = Path.GetFullPath("../../../..", Path.GetDirectoryName(runner)!);
        string root = Path.Combine(Path.GetTempPath(), "parley-pack-lifecycle-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string import = Path.Combine(repository, "native/lumyte_text_parley/Native.Build.targets");
            string binary = Path.Combine(root, "prepared.so"), notices = Path.Combine(root, "notices.html");
            File.WriteAllText(binary, "prepared-native");
            File.WriteAllText(notices, "prepared-notices");
            string package = Path.Combine(root, "package");
            string target = Path.Combine(package, "runtimes/linux-x64/native/prepared.so");
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.WriteAllText(target, "prior-package");
            string project = Path.Combine(root, "Fixture.proj");
            var xml = new System.Xml.Linq.XElement("Project",
                new System.Xml.Linq.XElement("PropertyGroup",
                    new System.Xml.Linq.XElement("LumyteRepositoryRoot", repository + Path.DirectorySeparatorChar),
                    new System.Xml.Linq.XElement("LumyteBuildParleyNative", "false"),
                    new System.Xml.Linq.XElement("LumyteParleyNativePath", binary),
                    new System.Xml.Linq.XElement("LumyteParleyRustNoticesPath", notices),
                    new System.Xml.Linq.XElement("LumyteParleyPackageRoot", package),
                    new System.Xml.Linq.XElement("LumyteParleyPackageRid", "linux-x64")),
                new System.Xml.Linq.XElement("Import", new System.Xml.Linq.XAttribute("Project", import)),
                new System.Xml.Linq.XElement("Target", new System.Xml.Linq.XAttribute("Name", "BuildLumyteDeclaredNative")),
                new System.Xml.Linq.XElement("Target", new System.Xml.Linq.XAttribute("Name", "Build"), new System.Xml.Linq.XAttribute("DependsOnTargets", "BuildLumyteParleyNative")),
                new System.Xml.Linq.XElement("Target", new System.Xml.Linq.XAttribute("Name", "ValidateLumyteParleyPackage")));
            xml.Save(project);
            string dotnet = Environment.GetEnvironmentVariable("DOTNET_ROOT") is { } sdk ? Path.Combine(sdk, "dotnet") : "dotnet";
            await ProcessRunner.RunAsync(dotnet, ["msbuild", project, "-target:Build", "-nologo"], root, default);
            Assert.Equal("prior-package", File.ReadAllText(target));
            await ProcessRunner.RunAsync(dotnet, ["msbuild", project, "-target:ValidateLumyteParleyPackage", "-nologo"], root, default);
            Assert.Equal("prepared-native", File.ReadAllText(target));
            Assert.Equal("prepared-notices", File.ReadAllText(Path.Combine(package, "runtimes/linux-x64/native/RUST-STANDARD-LIBRARY-NOTICES.html")));
        }
        finally { Directory.Delete(root, true); }
    }
}
