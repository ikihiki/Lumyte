using Lumyte.Pipelines;

internal static class BoundaryEnvironmentDemo
{
    internal static async Task RunAsync()
    {
        var template = new PipelineTemplate(
            [new(new LogicalStageKey("child")), new(new LogicalStageKey("after"))],
            [new(0, 1)]);
        using var plan = new CompiledPipelinePlan<Environment>(template, [0]);
        var trace = new List<string>();
        await plan.ExecuteAsync(new Executor(), new Environment("root", trace));
        if (!trace.SequenceEqual(new[] { "enter:root", "stage:child", "exit:root", "stage:root" }))
        {
            throw new InvalidOperationException("Typed boundary exit must precede parent continuation.");
        }

        Console.WriteLine("Typed boundaries: parent entry, derived child environment and exit-before-successor passed.");
    }

    private sealed record Environment(string Name, List<string> Trace);

    private sealed class Executor : IPipelineEnvironmentExecutor<Environment>
    {
        public void Start(LogicalStageKey key, int callSiteId, Environment environment, PipelineStageCompletionToken completion)
        {
            environment.Trace.Add($"stage:{environment.Name}");
            completion.TryComplete();
        }

        public void EnterBoundary(LogicalStageKey key, int callSiteId, Environment environment, PipelineStageCompletionToken completion)
        {
            environment.Trace.Add($"enter:{environment.Name}");
            using var child = new CompiledPipelinePlan<Environment>(
                new PipelineTemplate([new(new LogicalStageKey("body"))], []));
            ValueTask work = child.ExecuteAsync(this, new Environment("child", environment.Trace));
            if (!work.IsCompleted)
            {
                throw new InvalidOperationException("This sample child must finish inline.");
            }

            work.GetAwaiter().GetResult();
            completion.TryComplete();
        }

        public void ExitBoundary(LogicalStageKey key, int callSiteId, Environment environment, PipelineBoundaryOutcome outcome)
        {
            if (outcome.Error is not null || outcome.IsCanceled || !outcome.SelectedPort)
            {
                throw new InvalidOperationException("Unexpected sample boundary outcome.");
            }

            environment.Trace.Add($"exit:{environment.Name}");
        }
    }
}
