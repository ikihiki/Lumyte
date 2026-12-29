using System.Collections.Concurrent;
using System.Collections.Immutable;
using Lumyte.Build.Execution;
using Lumyte.Build.Planning;
using Xunit;

namespace Lumyte.Build.Tests;

/// <summary>Exercises bounded managed scheduling without changing native/test serialization or integrity checks.</summary>
public sealed class ParallelExecutorTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "parallel-executor-" + Guid.NewGuid().ToString("N"));

    /// <summary>Creates an isolated output root.</summary>
    public ParallelExecutorTests() { Directory.CreateDirectory(_root); }

    private static PlannedAction Action(string id, params string[] dependencies) => new(id, ActionKind.Build, "fixture.csproj", "Release", Fingerprint.Hash(id), dependencies.ToImmutableArray(), [])
    { OutputDirectories = ["artifacts/outputs/" + id] };
    private static BuildPlan Plan(params PlannedAction[] actions) => new(1, "base", "head", Fingerprint.Compute([]), actions.ToImmutableArray());

    /// <summary>Runs independent managed roots concurrently but respects bounds and prerequisite completion.</summary>
    /// <param name="parallelism">The maximum number of independent managed builds.</param>
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public async Task IndependentBuildsOverlapWithinBoundAndDependenciesWaitAsync(int parallelism)
    {
        var worker = new ObservedWorker(_root);
        BuildPlan plan = Plan(Action("a"), Action("b"), Action("c"), Action("d"), Action("e", "a", "b", "c", "d"));
        await new PlanExecutor(_root, worker: worker, maxBuildParallelism: parallelism).ExecuteAsync(plan, ["a", "b", "c", "d", "e"], default);
        Assert.Equal(parallelism, worker.Maximum);
        Assert.Equal(5, worker.Completed.Count);
        Directory.Delete(Path.Combine(_root, "artifacts/outputs"), true);
        await new PlanExecutor(_root, worker: worker, maxBuildParallelism: parallelism).ExecuteAsync(plan, ["a", "b", "c", "d", "e"], default);
        Assert.Equal(5, worker.Calls);
        Assert.All(plan.Actions, action => Assert.True(File.Exists(Path.Combine(_root, action.OutputDirectories[0], action.Id))));
    }

    /// <summary>Serializes overlapping output directories even for independent managed roots.</summary>
    [Fact]
    public async Task OverlappingOutputsNeverRunTogetherAsync()
    {
        var worker = new ObservedWorker(_root);
        PlannedAction a = Action("a") with { OutputDirectories = ["artifacts/outputs/shared"] };
        PlannedAction b = Action("b") with { OutputDirectories = ["artifacts/outputs/shared/nested"] };
        await new PlanExecutor(_root, worker: worker, maxBuildParallelism: 2).ExecuteAsync(Plan(a, b), ["a", "b"], default);
        Assert.Equal(1, worker.Maximum);
    }

    /// <summary>Native actions and test executions never overlap with managed builds or one another.</summary>
    [Fact]
    public async Task NativeAndVerificationRemainExclusiveAsync()
    {
        var worker = new ObservedWorker(_root);
        BuildPlan plan = Plan(Action("a"), Action("b"), Action("n") with { Worker = "FixtureNative" },
            Action("v") with { Kind = ActionKind.Verify });
        var executor = new PlanExecutor(_root, worker: worker, nativeWorker: worker, maxBuildParallelism: 2);
        await executor.ExecuteAsync(plan, ["a", "b", "n", "v"], default);
        Assert.Equal(2, worker.Maximum);
        Assert.Equal(1, worker.ExclusiveMaximum);
        await executor.ExecuteAsync(plan, ["a", "b", "n", "v"], default);
        Assert.Equal(5, worker.Calls);
    }

    /// <summary>Cancels and joins all in-flight workers before propagating a failure or releasing cache exclusion.</summary>
    [Fact]
    public async Task FailureCancelsAndJoinsSiblingWithoutCachingPartialOutputsAsync()
    {
        var worker = new FailingPairWorker(_root);
        BuildPlan plan = Plan(Action("a"), Action("b"));
        await Assert.ThrowsAnyAsync<Exception>(() => new PlanExecutor(_root, worker: worker, maxBuildParallelism: 2)
            .ExecuteAsync(plan, ["a", "b"], default).WaitAsync(TimeSpan.FromSeconds(15)));
        Assert.True(worker.SiblingCancelled);
        Assert.Equal(0, worker.Active);
        Assert.All(plan.Actions, action => Assert.False(Directory.Exists(Path.Combine(_root, "artifacts/build/cache/entries", action.InputKey))));
    }

    /// <summary>Rejects source mutation during parallel compilation before publishing either stale result.</summary>
    [Fact]
    public async Task SourceMutationStillRejectsParallelResultsAsync()
    {
        string source = Path.Combine(_root, "input.cs");
        File.WriteAllText(source, "original");
        ImmutableArray<InputFile> inputs = Fingerprint.Capture(_root, ["input.cs"]);
        BuildPlan plan = Plan(Action("a"), Action("b")) with { Inputs = inputs, InputFingerprint = Fingerprint.Compute(inputs) };
        var worker = new ObservedWorker(_root, source);
        await Assert.ThrowsAnyAsync<Exception>(() => new PlanExecutor(_root, worker: worker, maxBuildParallelism: 2)
            .ExecuteAsync(plan, ["a", "b"], default));
        Assert.All(plan.Actions, action => Assert.False(Directory.Exists(Path.Combine(_root, "artifacts/build/cache/entries", action.InputKey))));
    }

    private sealed class ObservedWorker(string root, string? mutateSource = null) : IBuildActionWorker
    {
        private int _active;
        private readonly object _gate = new();
        public int Maximum { get; private set; }
        public int ExclusiveMaximum { get; private set; }
        public int Calls { get; private set; }
        public ConcurrentDictionary<string, bool> Completed { get; } = new();
        public async Task ExecuteAsync(BuildPlan plan, PlannedAction action, CancellationToken token)
        {
            Assert.All(action.PrerequisiteIds, dependency => Assert.True(Completed.ContainsKey(dependency)));
            lock (_gate)
            {
                Calls++;
                _active++;
                Maximum = Math.Max(Maximum, _active);
                if (action.Worker != "MSBuild" || action.Kind != ActionKind.Build)
                { ExclusiveMaximum = Math.Max(ExclusiveMaximum, _active); Assert.Equal(1, _active); }
            }
            try
            {
                if (mutateSource is not null) { File.WriteAllText(mutateSource, "changed"); }
                await Task.Delay(75, token);
                string output = Path.Combine(root, action.OutputDirectories[0]);
                Directory.CreateDirectory(output);
                File.WriteAllText(Path.Combine(output, action.Id), action.Id);
                Completed[action.Id] = true;
            }
            finally { lock (_gate) { _active--; } }
        }
    }

    private sealed class FailingPairWorker(string root) : IBuildActionWorker
    {
        private readonly TaskCompletionSource _bothStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _active;
        public int Active => Volatile.Read(ref _active);
        public bool SiblingCancelled { get; private set; }
        public async Task ExecuteAsync(BuildPlan plan, PlannedAction action, CancellationToken token)
        {
            if (Interlocked.Increment(ref _active) == 2) { _bothStarted.TrySetResult(); }
            try
            {
                string output = Path.Combine(root, action.OutputDirectories[0]);
                Directory.CreateDirectory(output);
                File.WriteAllText(Path.Combine(output, "partial"), "incomplete");
                await _bothStarted.Task.WaitAsync(token);
                if (action.Id == "a") { throw new InvalidOperationException("fixture failure"); }
                try { await Task.Delay(Timeout.Infinite, token); }
                catch (OperationCanceledException) { SiblingCancelled = true; throw; }
            }
            finally { Interlocked.Decrement(ref _active); }
        }
    }

    /// <summary>Removes the isolated fixture.</summary>
    public void Dispose() => Directory.Delete(_root, true);
}
