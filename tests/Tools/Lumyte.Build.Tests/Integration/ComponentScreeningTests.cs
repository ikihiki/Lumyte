using System.Diagnostics;
using System.Text.Json.Nodes;
using Xunit;

namespace Lumyte.Build.Tests;

/// <summary>Managed screening selection, strict data validation and bounded execution contracts.</summary>
public sealed partial class ComponentScreeningTests
{
    /// <summary>A shared deadline kills a process tree and preserves partial logs.</summary>
    /// <returns>Completion of deadline assertions.</returns>
    [Fact]
    [Trait("Execution", "Integration")]
    public async Task DeadlineAndFailureAsync()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var temp = new ScreeningTemporaryDirectory();
        var runner = new ComponentScreeningProcess(temp.Path, 0.5);
        ScreeningFailure failure = await Assert.ThrowsAsync<ScreeningFailure>(() => runner.CallAsync("/bin/sh", ["-c", "sleep 30 & echo $! > child.pid; echo partial; wait"], temp.Path, "timeout"));
        Assert.Equal("timeout", failure.Status);
        Assert.Contains("partial", File.ReadAllText(System.IO.Path.Combine(temp.Path, "timeout.log")), StringComparison.Ordinal);
        int pid = int.Parse(File.ReadAllText(System.IO.Path.Combine(temp.Path, "child.pid")), System.Globalization.CultureInfo.InvariantCulture);
        bool alive;
        try
        {
            using var child = Process.GetProcessById(pid);
            alive = !child.HasExited && (!File.Exists("/proc/" + pid + "/stat") || !File.ReadAllText("/proc/" + pid + "/stat").Contains(") Z", StringComparison.Ordinal));
        }
        catch (ArgumentException)
        {
            alive = false;
        }

        Assert.False(alive);
        Assert.Equal(900, new ComponentScreeningProcess(temp.Path, 5000).LimitSeconds);
        var failed = new ComponentScreeningProcess(temp.Path, 5);
        Assert.Equal("execution_error", (await Assert.ThrowsAsync<ScreeningFailure>(() => failed.CallAsync("/bin/sh", ["-c", "exit 4"], temp.Path, "failed"))).Status);
    }

    /// <summary>An exited parent cannot leave output draining beyond the shared deadline.</summary>
    /// <returns>Completion of retained-pipe assertions.</returns>
    [Fact]
    [Trait("Execution", "Integration")]
    public async Task RetainedPipeDeadlineAsync()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var temp = new ScreeningTemporaryDirectory();
        var runner = new ComponentScreeningProcess(temp.Path, 0.5);
        try
        {
            ScreeningFailure failure = await Assert.ThrowsAsync<ScreeningFailure>(() => runner.CallAsync("/bin/sh", ["-c", "sleep 30 & echo $! > orphan.pid; echo partial; exit 0"], temp.Path, "retained"));
            Assert.Equal("timeout", failure.Status);
            Assert.Contains("partial", File.ReadAllText(System.IO.Path.Combine(temp.Path, "retained.log")), StringComparison.Ordinal);
        }
        finally
        {
            string pidFile = System.IO.Path.Combine(temp.Path, "orphan.pid");
            if (File.Exists(pidFile))
            {
                try
                {
                    using var child = Process.GetProcessById(int.Parse(File.ReadAllText(pidFile), System.Globalization.CultureInfo.InvariantCulture));
                    child.Kill(entireProcessTree: true);
                }
                catch (ArgumentException)
                {
                }
            }
        }
    }

    /// <summary>Every ordinary failure writes a final report, including invalid timeouts and plans.</summary>
    /// <returns>Completion of final-report assertions.</returns>
    /// <param name="seconds">Fixture seconds.</param>
    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(5)]
    [Trait("Execution", "Integration")]
    public async Task FinallyReportAsync(double seconds)
    {
        using var temp = new ScreeningTemporaryDirectory();
        string plan = System.IO.Path.Combine(temp.Path, "plan.json");
        File.WriteAllText(plan, "{}");
        Assert.False(await ComponentScreening.RunAsync(temp.Path, plan, temp.Path, "dotnet", seconds));
        Assert.True(File.Exists(System.IO.Path.Combine(temp.Path, "result.json")));
        Assert.Contains(seconds > 0 ? "incomparable" : "execution_error", File.ReadAllText(System.IO.Path.Combine(temp.Path, "summary.md")), StringComparison.Ordinal);
    }

    /// <summary>Exact two-commit diff includes deletion; snapshots exclude dirty sources and replace the whole harness.</summary>
    /// <returns>Completion of Git integration assertions.</returns>
    [Fact]
    [Trait("Execution", "Integration")]
    public async Task ExactShaPlanAndSnapshotAsync()
    {
        using var temp = new ScreeningTemporaryDirectory();
        string repo = System.IO.Path.Combine(temp.Path, "repository 日本語");
        Directory.CreateDirectory(repo);
        var runner = new ComponentScreeningProcess(temp.Path, 30);
        async Task<string> GitAsync(params string[] args) => await runner.CallAsync("git", args, repo, "git-" + Guid.NewGuid().ToString("N"));
        await GitAsync("init", "-q");
        await GitAsync("config", "user.email", "fixture@example.invalid");
        await GitAsync("config", "user.name", "fixture");
        string harness = System.IO.Path.Combine(repo, ComponentScreening.Harness);
        Directory.CreateDirectory(harness);
        string shared = System.IO.Path.Combine(repo, ComponentScreening.SharedHarness);
        Directory.CreateDirectory(shared);
        File.WriteAllText(System.IO.Path.Combine(shared, "BenchmarkEntry.cs"), "old shared");
        File.WriteAllText(System.IO.Path.Combine(harness, "stale.cs"), "stale");
        File.WriteAllText(System.IO.Path.Combine(repo, "README.md"), "first");
        File.WriteAllText(System.IO.Path.Combine(repo, "global.json"), "{\"sdk\":{\"version\":\"10.0.403\"}}");
        await GitAsync("add", ".");
        await GitAsync("commit", "-qm", "initial");
        string first = await GitAsync("rev-parse", "HEAD");
        File.WriteAllText(System.IO.Path.Combine(repo, " unknown.cs"), "tracked");
        await GitAsync("add", ".");
        await GitAsync("commit", "-qm", "unknown source");
        string second = await GitAsync("rev-parse", "HEAD");
        File.Delete(System.IO.Path.Combine(harness, "stale.cs"));
        File.WriteAllText(System.IO.Path.Combine(harness, "frozen.cs"), "frozen harness");
        File.WriteAllText(System.IO.Path.Combine(shared, "BenchmarkEntry.cs"), "frozen shared");
        File.WriteAllText(System.IO.Path.Combine(repo, " unknown.cs"), "dirty source");
        string output = System.IO.Path.Combine(temp.Path, "plan output");
        JsonObject plan = await ComponentScreening.CreatePlanAsync(repo, second, first, output, false);
        Assert.Equal(second, plan["base_sha"]!.ToString());
        Assert.Equal(first, plan["head_sha"]!.ToString());
        Assert.Equal(" unknown.cs", Assert.Single(plan["changed_paths"]!.AsArray())!.ToString());
        Assert.Single(ComponentScreening.ValidatePlan(plan, repo));
        string snapshot = System.IO.Path.Combine(temp.Path, "snapshot");
        await ComponentScreening.SnapshotAsync(repo, second, snapshot, harness, runner, temp.Path, "snapshot", shared);
        Assert.Equal("tracked", File.ReadAllText(System.IO.Path.Combine(snapshot, " unknown.cs")));
        Assert.Equal(ComponentScreening.TreeHash(harness), ComponentScreening.TreeHash(System.IO.Path.Combine(snapshot, ComponentScreening.Harness)));
        Assert.Equal("frozen shared", File.ReadAllText(System.IO.Path.Combine(snapshot, ComponentScreening.SharedHarness, "BenchmarkEntry.cs")));
        Assert.Equal(ComponentScreening.HarnessHash(harness, shared), plan["harness_sha256"]!.ToString());
        File.WriteAllText(System.IO.Path.Combine(shared, "BenchmarkEntry.cs"), "changed shared");
        Assert.Equal("incomparable", Assert.Throws<ScreeningFailure>(() => ComponentScreening.ValidatePlan(plan, repo)).Status);
        File.WriteAllText(System.IO.Path.Combine(shared, "BenchmarkEntry.cs"), "frozen shared");
        Assert.False(File.Exists(System.IO.Path.Combine(snapshot, ComponentScreening.Harness, "stale.cs")));
        Assert.True(Directory.Exists(System.IO.Path.Combine(snapshot, "artifacts/nuget")));
        string frozenPlan = System.IO.Path.Combine(output, "plan.json");
        string timeoutOutput = System.IO.Path.Combine(temp.Path, "timeout result");
        Assert.False(await ComponentScreening.RunAsync(repo, frozenPlan, timeoutOutput, "dotnet", 1e-12));
        Assert.Equal("timeout", JsonNode.Parse(File.ReadAllText(System.IO.Path.Combine(timeoutOutput, "result.json")))!["status"]!.ToString());
        string mismatchOutput = System.IO.Path.Combine(temp.Path, "mismatch result");
        Assert.False(await ComponentScreening.RunAsync(repo, frozenPlan, mismatchOutput, "dotnet", 10, headDirectory: repo));
        Assert.Equal("incomparable", JsonNode.Parse(File.ReadAllText(System.IO.Path.Combine(mismatchOutput, "result.json")))!["status"]!.ToString());
        plan["harness_version"] = "legacy";
        Assert.Equal("incomparable", Assert.Throws<ScreeningFailure>(() => ComponentScreening.ValidatePlan(plan, repo)).Status);
        JsonObject skip = await ComponentScreening.CreatePlanAsync(repo, first, first, output, false);
        Assert.False(skip["selected"]!.GetValue<bool>());
        Assert.Contains("skipped", File.ReadAllText(System.IO.Path.Combine(output, "summary.md")), StringComparison.Ordinal);
        File.WriteAllText(System.IO.Path.Combine(repo, "global.json"), "{\"sdk\":{\"version\":\"11.0.100\"}}");
        await GitAsync("add", "global.json");
        await GitAsync("commit", "-qm", "different SDK policy");
        string third = await GitAsync("rev-parse", "HEAD");
        await ComponentScreening.CreatePlanAsync(repo, first, third, output, true);
        string sdkOutput = System.IO.Path.Combine(temp.Path, "SDK mismatch result");
        Assert.False(await ComponentScreening.RunAsync(repo, frozenPlan, sdkOutput, "dotnet", 10));
        Assert.Contains("global.json SDK policies differ", File.ReadAllText(System.IO.Path.Combine(sdkOutput, "result.json")), StringComparison.Ordinal);
    }
}
