using System.Reflection;
using System.Runtime.Loader;
using Xunit;

namespace Lumyte.Build.IntegrationTests;

/// <summary>Exercises root coordinator preparation guards without provisioning a Windows runtime on other hosts.</summary>
public sealed class FullBuildWindowsPreparationIntegrationTests
{
    /// <summary>NoBuild/NoRestore and non-Windows hosts cannot enter package preparation; project links cannot escape the canonical tree.</summary>
    [NativeRunnerFact]
    public void WindowsPreparationGuardsAndCanonicalScope()
    {
        string runner = Path.GetFullPath(Environment.GetEnvironmentVariable("LUMYTE_TEST_NATIVE_RUNNER")!);
        var context = new AssemblyLoadContext("windows-preparation-guards-" + Guid.NewGuid().ToString("N"), isCollectible: true);
        var resolver = new AssemblyDependencyResolver(runner);
        context.Resolving += (load, name) => resolver.ResolveAssemblyToPath(name) is { } path ? load.LoadFromAssemblyPath(path) : null;
        string root = Path.Combine(Path.GetTempPath(), "windows-preparation-" + Guid.NewGuid().ToString("N"));
        string outside = root + "-historical";
        Directory.CreateDirectory(root); Directory.CreateDirectory(outside);
        try
        {
            Type policy = context.LoadFromAssemblyPath(runner).GetType("Lumyte.Build.NativeProjectScope", throwOnError: true)!;
            MethodInfo canonical = policy.GetMethod("CanonicalProject", BindingFlags.Static | BindingFlags.Public)!;
            string project = Path.Combine(root, "Project.csproj");
            File.WriteAllText(project, "<Project/>");
            Assert.Equal(project, canonical.Invoke(null, [root, project]));
            string historical = Path.Combine(outside, "Project.csproj");
            File.WriteAllText(historical, "<Project/>");
            TargetInvocationException escaped = Assert.Throws<TargetInvocationException>(() => canonical.Invoke(null, [root, historical]));
            Assert.IsType<ArgumentException>(escaped.InnerException);
            if (!OperatingSystem.IsWindows())
            {
                Directory.CreateSymbolicLink(Path.Combine(root, "historical"), outside);
                TargetInvocationException linked = Assert.Throws<TargetInvocationException>(() => canonical.Invoke(null, [root, Path.Combine(root, "historical/Project.csproj")]));
                Assert.IsType<ArgumentException>(linked.InnerException);
            }
        }
        finally { context.Unload(); Directory.Delete(root, true); Directory.Delete(outside, true); }
    }
}
