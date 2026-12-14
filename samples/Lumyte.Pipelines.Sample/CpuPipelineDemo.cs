using System.Diagnostics;
using Lumyte.Execution;
using Lumyte.Pipelines.Execution;

internal static partial class CpuPipelineDemo
{
    internal static async Task RunAsync()
    {
        await RunModeAsync(CpuExecutionMode.Cooperative);
        await RunTemplatesModeAsync(CpuExecutionMode.Cooperative);
        await RunSessionsModeAsync(CpuExecutionMode.Cooperative);
        await RunSubPipelinesModeAsync(CpuExecutionMode.Cooperative);
        await RunHighArityModeAsync(CpuExecutionMode.Cooperative);
        await RunSingleCommandModeAsync(CpuExecutionMode.Cooperative);
        if (!OperatingSystem.IsBrowser())
        {
            await RunModeAsync(CpuExecutionMode.ThreadPool);
            await RunTemplatesModeAsync(CpuExecutionMode.ThreadPool);
            await RunSessionsModeAsync(CpuExecutionMode.ThreadPool);
            await RunSubPipelinesModeAsync(CpuExecutionMode.ThreadPool);
            await RunHighArityModeAsync(CpuExecutionMode.ThreadPool);
            await RunSingleCommandModeAsync(CpuExecutionMode.ThreadPool);
        }
    }

    private static async Task RunModeAsync(CpuExecutionMode mode)
    {
        var module = new CpuPipelineModule("sample-cpu");
        int producerCalls = 0;
        using CpuPipelineBuilder<int> arithmeticBuilder = module.CreateBuilder<int>("heterogeneous");
        CpuValue<int> shared = arithmeticBuilder.Stage("double", arithmeticBuilder.Input, value =>
        {
            Interlocked.Increment(ref producerCalls);
            return value * 2;
        });
        CpuValue<string> text = arithmeticBuilder.Stage("text", shared, static value => $"value={value}");
        CpuValue<string> combined = arithmeticBuilder.Stage("combine", shared, text, static (value, label) => $"{label}; sum={value + 1}");
        using CompiledCpuPipeline<int, string> arithmetic = arithmeticBuilder.Build(combined);

        var release = new TaskCompletionSource<int>();
        int asyncEntered = 0;
        int independentCalls = 0;
        int consumerCalls = 0;
        int workflowContext = 0;
        using CpuPipelineBuilder<int> asyncBuilder = module.CreateBuilder<int>("async-fork");
        CpuValue<int> delayed = asyncBuilder.StageAsync("delayed", asyncBuilder.Input, async (value, token) =>
        {
            if (SynchronizationContext.Current is not null)
            {
                Interlocked.Increment(ref workflowContext);
            }

            Interlocked.Increment(ref asyncEntered);
            int addition = await release.Task;
            token.ThrowIfCancellationRequested();
            if (SynchronizationContext.Current is not null)
            {
                Interlocked.Increment(ref workflowContext);
            }

            return value + addition;
        });
        CpuValue<int> independent = asyncBuilder.Stage("independent", asyncBuilder.Input, value =>
        {
            Interlocked.Increment(ref independentCalls);
            return value * 2;
        });
        CpuValue<int> joined = asyncBuilder.Stage("join", delayed, independent, (left, right) =>
        {
            Interlocked.Increment(ref consumerCalls);
            return left + right;
        });
        using CompiledCpuPipeline<int, int> asynchronous = asyncBuilder.Build(joined);

        int yesCalls = 0;
        int noCalls = 0;
        using CompiledCpuPipeline<bool, string> yes = CreateBranch(module, "true-path", () => Interlocked.Increment(ref yesCalls), () => Interlocked.Increment(ref noCalls));
        using CompiledCpuPipeline<bool, string> no = CreateBranch(module, "false-path", () => Interlocked.Increment(ref yesCalls), () => Interlocked.Increment(ref noCalls));
        using CpuPipelineBuilder<string> identityBuilder = module.CreateBuilder<string>("identity");
        using CompiledCpuPipeline<string, string> identity = identityBuilder.Build(identityBuilder.Input);

        // All construction scopes are built before the runtime declares and freezes the module.
        var runtime = new ExecutionRuntime([module]);
        runtime.PrepareOnCurrentHost(OwnerPlacement.Host, mode, 1, new ExecutionOptions());
        try
        {
            ValueTask starting = runtime.StartAsync();
            PumpUntil(runtime, () => starting.IsCompleted);
            await starting;

            ValueTask<string> arithmeticResult = arithmetic.ExecuteAsync(10);
            PumpUntil(runtime, () => arithmeticResult.IsCompleted);
            Check(await arithmeticResult == "value=20; sum=21" && producerCalls == 1, "Typed unary/binary consumers must share one producer execution.");
            bool rejected = false;
            try
            {
                _ = arithmetic.ExecuteAsync(20);
            }
            catch (InvalidOperationException)
            {
                rejected = true;
            }

            Check(rejected, "A CPU program must reject a second submission.");

            ValueTask<int> asyncResult = asynchronous.ExecuteAsync(4);
            PumpUntil(runtime, () => Volatile.Read(ref asyncEntered) == 1 && Volatile.Read(ref independentCalls) == 1);
            Check(!asyncResult.IsCompleted && Volatile.Read(ref consumerCalls) == 0, "An awaited CPU workflow must not block its independent sibling or release its consumer early.");
            release.SetResult(3);
            PumpUntil(runtime, () => asyncResult.IsCompleted);
            Check(await asyncResult == 15 && consumerCalls == 1 && workflowContext == 2, "Async completion must resume through Execution before the typed join.");

            ValueTask<string> yesResult = yes.ExecuteAsync(true);
            PumpUntil(runtime, () => yesResult.IsCompleted);
            Check(await yesResult == "yes" && yesCalls == 1 && noCalls == 0, "Only the true branch may execute before Merge.");
            ValueTask<string> noResult = no.ExecuteAsync(false);
            PumpUntil(runtime, () => noResult.IsCompleted);
            Check(await noResult == "no" && yesCalls == 1 && noCalls == 1, "Only the false branch may execute before Merge.");

            const string Borrowed = "borrowed identity";
            ValueTask<string> identityResult = identity.ExecuteAsync(Borrowed);
            PumpUntil(runtime, () => identityResult.IsCompleted);
            Check(ReferenceEquals(await identityResult, Borrowed) && identity.StageCount == 1, "Identity has one logical input and no CPU transform.");
            Console.WriteLine($"CPU pipelines: {mode}, one worker; typed sharing, awaited fork/join, both branches, identity and one-shot passed (managed; no GPU).");
        }
        finally
        {
            // Preserve fixed host affinity: pump synchronously, then observe each completed result once.
            ValueTask stopping = runtime.StopAsync();
            PumpUntil(runtime, () => stopping.IsCompleted);
            await stopping;
        }
    }

    private static CompiledCpuPipeline<bool, string> CreateBranch(CpuPipelineModule module, string name, Action yes, Action no)
    {
        using CpuPipelineBuilder<bool> builder = module.CreateBuilder<bool>(name);
        CpuBranch branch = builder.Branch("choose", builder.Input);
        CpuValue<string> left = builder.Stage(
            "yes",
            builder.Input,
            _ =>
            {
                yes();
                return "yes";
            },
            branch.True);
        CpuValue<string> right = builder.Stage(
            "no",
            builder.Input,
            _ =>
            {
                no();
                return "no";
            },
            branch.False);
        return builder.Build(builder.Merge("selected", left, right));
    }

    private static void PumpUntil(ExecutionRuntime runtime, Func<bool> complete)
    {
        long start = Stopwatch.GetTimestamp();
        while (!complete())
        {
            runtime.PumpHostLifecycle(64, TimeSpan.FromMilliseconds(2));
            runtime.PumpJobs(64, TimeSpan.FromMilliseconds(2));
            if (Stopwatch.GetElapsedTime(start) > TimeSpan.FromSeconds(15))
            {
                throw new TimeoutException("CPU pipeline host pumping did not complete.");
            }

            if (!OperatingSystem.IsBrowser())
            {
                Thread.Sleep(1);
            }
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }
}
