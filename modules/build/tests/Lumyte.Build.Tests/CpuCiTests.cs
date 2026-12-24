using System.Collections.Immutable;
using Lumyte.Build.Planning;
using Xunit;

namespace Lumyte.Build.Tests;

/// <summary>Verifies CPU CI selection and execution boundaries.</summary>
public sealed class CpuCiTests
{
    private static PlannedAction Action(string id, ActionKind kind, string? category = null, bool affected = true, params string[] dependencies) =>
        new(id, kind, id + ".csproj", id, "", [.. dependencies], []) { Category = category, Affected = affected };
    private static BuildPlan Plan(params PlannedAction[] actions) => new(1, "", "", "", [.. actions]);

    /// <summary>Verifies transitive prerequisites and exact phase IDs exclude unrelated work.</summary>
    [Fact]
    public async Task ExecutesOnlyCpuClosureAsync()
    {
        BuildPlan plan = Plan(Action("unrelated", ActionKind.Build), Action("gpu", ActionKind.Verify, "Gpu"),
            Action("unchanged", ActionKind.Verify, "Cpu", false),
            Action("build", ActionKind.Build), Action("reuse", ActionKind.Reuse),
            Action("publish", ActionKind.Publish, null, true, "build", "reuse"),
            Action("cpu", ActionKind.Verify, "Cpu", true, "publish"));
        var executor = new RecordingExecutor();
        ImmutableArray<PlannedAction> selected = await CpuCiPlan.ExecuteAsync(plan, executor);
        Assert.Equal(new[] { "build", "reuse", "publish", "cpu" }, selected.Select(a => a.Id));
        Assert.Equal(3, executor.Calls.Count);
        Assert.Equal(new[] { "build", "reuse" }, executor.Calls[0]);
        Assert.Equal(new[] { "publish" }, executor.Calls[1]);
        Assert.Equal(new[] { "cpu" }, executor.Calls[2]);
    }

    /// <summary>Verifies an empty CPU lane does not compile products.</summary>
    [Fact]
    public async Task EmptyCpuDoesNotExecuteAsync()
    {
        var executor = new RecordingExecutor();
        Assert.Empty(await CpuCiPlan.ExecuteAsync(Plan(Action("product", ActionKind.Build), Action("gpu", ActionKind.Verify, "Gpu")), executor));
        Assert.Empty(executor.Calls);
    }

    /// <summary>Verifies malformed dependencies fail closed even outside the selected lane.</summary>
    /// <param name="cycle">Whether to introduce a cycle rather than a missing dependency.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RejectsInvalidDag(bool cycle)
    {
        BuildPlan plan = Plan(Action("a", ActionKind.Build, null, true, "b"),
            Action("b", ActionKind.Build, null, true, cycle ? "a" : "missing"));
        Assert.Throws<InvalidDataException>(() => CpuCiPlan.Select(plan));
    }

    /// <summary>Verifies unrelated verification is never run as a CPU prerequisite.</summary>
    [Fact]
    public void RejectsNonCpuVerificationPrerequisite()
    {
        Assert.Throws<InvalidDataException>(() => CpuCiPlan.Select(Plan(
            Action("gpu", ActionKind.Verify, "Gpu"),
            Action("cpu", ActionKind.Verify, "Cpu", true, "gpu"))));
    }

    /// <summary>Verifies duplicate IDs and backwards phase edges fail closed.</summary>
    [Fact]
    public void RejectsAmbiguousOrBackwardsActions()
    {
        Assert.Throws<InvalidDataException>(() => CpuCiPlan.Select(Plan(Action("a", ActionKind.Build), Action("a", ActionKind.Build))));
        Assert.Throws<InvalidDataException>(() => CpuCiPlan.Select(Plan(
            Action("publish", ActionKind.Publish), Action("build", ActionKind.Build, null, true, "publish"),
            Action("cpu", ActionKind.Verify, "Cpu", true, "build"))));
    }

    /// <summary>Verifies execution failures propagate rather than reporting success.</summary>
    [Fact]
    public async Task ExecutionFailurePropagatesAsync()
    {
        var executor = new RecordingExecutor { Fail = true };
        await Assert.ThrowsAsync<InvalidOperationException>(() => CpuCiPlan.ExecuteAsync(
            Plan(Action("cpu", ActionKind.Verify, "Cpu")), executor));
    }

    /// <summary>Verifies the temporary fallback does not swallow other graph or input failures.</summary>
    [Fact]
    public void LegacyFallbackIsNarrow()
    {
        const string Collision = "Conflicting variant output src/Core/bin/Release/net10.0: default and Platform=Native; isolate bin and obj by variant";
        Assert.True(CpuCiPlan.TryLegacyReason(new InvalidDataException(Collision), out string reason));
        Assert.Equal(Collision, reason);
        Assert.True(CpuCiPlan.TryLegacyReason(new NotSupportedException("Selected projects require unsupported legacy toolchain adapters:\nshader"), out _));
        foreach (Exception error in new Exception[]
        {
            new InvalidOperationException(Collision),
            new InvalidDataException("Conflicting variant output incomplete"),
            new InvalidDataException("Other collision; isolate bin and obj by variant"),
            new InvalidDataException("Missing prerequisite: a"),
            new InvalidDataException("Action dependency cycle: a"),
            new InvalidDataException("Stale inputs"),
            new NotSupportedException("Other unsupported feature"),
        })
        {
            Assert.False(CpuCiPlan.TryLegacyReason(error, out string rejected));
            Assert.Empty(rejected);
        }
    }

    private sealed class RecordingExecutor : IPlanExecutor
    {
        public List<ImmutableArray<string>> Calls { get; } = [];
        public bool Fail { get; init; }
        public Task ExecuteAsync(BuildPlan plan, ImmutableArray<string> requestedActionIds, CancellationToken cancellationToken)
        {
            Calls.Add(requestedActionIds);
            if (Fail) { throw new InvalidOperationException("Test failure"); }
            return Task.CompletedTask;
        }
    }
}
