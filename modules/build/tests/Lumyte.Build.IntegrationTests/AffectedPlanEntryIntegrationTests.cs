using System.Diagnostics;
using System.Text.Json;
using Xunit;

namespace Lumyte.Build.IntegrationTests;

/// <summary>Checks public affected planning uses the same isolated variants as cached compilation and CI.</summary>
public sealed class AffectedPlanEntryIntegrationTests
{
    /// <summary>Different compiler variants never share the ordinary bin or obj directories.</summary>
    [NativeRunnerFact]
    public async Task PlanAffectedSeparatesCompilerVariantsAsync()
    {
        string root = Path.Combine(Path.GetTempPath(), "affected-entry-" + Guid.NewGuid().ToString("N"));
        string runner = Path.GetFullPath(Environment.GetEnvironmentVariable("LUMYTE_TEST_NATIVE_RUNNER")!);
        string dotnet = Environment.GetEnvironmentVariable("DOTNET_ROOT") is { Length: > 0 } sdk ? Path.Combine(sdk, "dotnet") : "dotnet";
        try
        {
            void Write(string path, string text)
            {
                string file = Path.Combine(root, path); Directory.CreateDirectory(Path.GetDirectoryName(file)!); File.WriteAllText(file, text);
            }
            Write(".gitignore", "artifacts/\n**/bin/\n**/obj/\n.fallout/\n");
            Write("A/A.csproj", "<Project Sdk='Microsoft.NET.Sdk'><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup><ItemGroup><ProjectReference Include='../B/B.csproj' AdditionalProperties='Flavor=One'/><ProjectReference Include='../B/B.csproj' AdditionalProperties='Flavor=Two'/></ItemGroup></Project>");
            Write("B/B.csproj", "<Project Sdk='Microsoft.NET.Sdk'><PropertyGroup><TargetFramework>net10.0</TargetFramework><DefineConstants>$(Flavor)</DefineConstants></PropertyGroup></Project>");
            Write("A/Class.cs", "public class A {}"); Write("B/Class.cs", "public class B {}");
            Write("Module.slnx", "<Solution><Properties Name='Lumyte.Module'><Property Name='Id' Value='fixture'/><Property Name='SchemaVersion' Value='1'/></Properties><Project Path='A/A.csproj'/><Project Path='B/B.csproj'/></Solution>");
            Directory.CreateDirectory(Path.Combine(root, ".fallout"));
            await RunAsync("git", ["init", "-q"]); await RunAsync("git", ["add", "."]);
            await RunAsync("git", ["-c", "user.name=Fixture", "-c", "user.email=f@example.invalid", "commit", "-qm", "fixture"]);
            File.AppendAllText(Path.Combine(root, "A/Class.cs"), "\n// affected consumer");
            await RunAsync(dotnet, [runner, "--target", "PlanAffected", "--base", "HEAD", "--head", "HEAD", "--include-working-tree", "--repository-root", root, "--dotnet-path", dotnet]);
            using var plan = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "artifacts/plans/affected.json")));
            JsonElement[] actions = plan.RootElement.GetProperty("Actions").EnumerateArray().ToArray();
            Assert.NotEmpty(actions);
            Assert.All(actions, action => Assert.All(action.GetProperty("OutputDirectories").EnumerateArray(),
                output => Assert.StartsWith("artifacts/build/variants/", output.GetString()!, StringComparison.Ordinal)));
            Assert.False(Directory.Exists(Path.Combine(root, "A/bin")));
            Assert.False(Directory.Exists(Path.Combine(root, "B/bin")));
        }
        finally { if (Directory.Exists(root)) { Directory.Delete(root, true); } }

        async Task RunAsync(string executable, string[] arguments)
        {
            var start = new ProcessStartInfo(executable) { WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (string argument in arguments) { start.ArgumentList.Add(argument); }
            using Process process = Process.Start(start)!;
            Task<string> stdout = process.StandardOutput.ReadToEndAsync(), stderr = process.StandardError.ReadToEndAsync();
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            try { await process.WaitForExitAsync(timeout.Token); }
            catch { if (!process.HasExited) { process.Kill(true); await process.WaitForExitAsync(); } throw; }
            Assert.True(process.ExitCode == 0, await stdout + await stderr);
        }
    }
}
