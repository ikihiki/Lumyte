using Lumyte.Pipelines;

await TemplatesAsync();
await BranchAsync(true);
await BranchAsync(false);
await ExternalCompletionAsync(false);
await ExternalCompletionAsync(true);
await BoundaryEnvironmentDemo.RunAsync();
await CpuPipelineDemo.RunAsync();
Console.WriteLine("Pipelines: templates, both branch ports, fork/join and external completion passed (managed; no GPU).");

static async Task TemplatesAsync()
{
    PipelineStageDefinition[] stages =
    [
        new(new LogicalStageKey("Input")),
        new(new LogicalStageKey("Increment")),
    ];
    PipelineDependency[] dependencies = [new(0, 1)];
    var template = new PipelineTemplate(stages, dependencies);
    PipelineTemplate repeated = template.Concat(template, [new PipelineDependency(1, 2)]);

    // Metadata snapshots caller storage, so later edits cannot change either invocation.
    stages[0] = new PipelineStageDefinition(new LogicalStageKey("Unknown"));
    dependencies[0] = new PipelineDependency(1, 0);
    foreach (int initial in new[] { 10, 20 })
    {
        using var plan = new CompiledPipelinePlan(repeated);
        var context = new SampleContext(initial);
        var executor = new ManagedExecutor();
        await plan.ExecuteAsync(executor, context);
        Check(plan.StageCount == 4 && context.Value == initial + 1, "Template invocations must have independent call sites and typed inputs.");
        Check(context.CallSites.Distinct().Count() == 4, "Template call sites must not alias.");
        bool rejected = false;
        try
        {
            await plan.ExecuteAsync(executor, context);
        }
        catch (InvalidOperationException)
        {
            rejected = true;
        }

        Check(rejected, "An executable plan is one-shot; reuse metadata, not execution state.");
    }
}

static async Task BranchAsync(bool selected)
{
    using var plan = new CompiledPipelinePlan(
    [
        new(new LogicalStageKey("Choose")),
        new(new LogicalStageKey("Yes")),
        new(new LogicalStageKey("No")),
        new(new LogicalStageKey("Merge"), PipelineJoin.Any),
    ],
    [
        new(0, 1, PipelineCondition.True),
        new(0, 2, PipelineCondition.False),
        new(1, 3),
        new(2, 3),
    ]);
    var context = new SampleContext(0) { Selected = selected };
    await plan.ExecuteAsync(new ManagedExecutor(), context);
    Check(context.Started.SequenceEqual(new[] { "Choose", selected ? "Yes" : "No", "Merge" }), "Only the selected port may run before the OR merge.");
}

static async Task ExternalCompletionAsync(bool cancel)
{
    using var plan = new CompiledPipelinePlan(
    [
        new(new LogicalStageKey("PrepareResources")),
        new(new LogicalStageKey("Payload")),
        new(new LogicalStageKey("Record")),
        new(new LogicalStageKey("Submit")),
        new(new LogicalStageKey("Wait"), cleanup: true),
        new(new LogicalStageKey("Publish")),
    ],
    [
        new(0, 2),
        new(1, 2),
        new(2, 3),
        new(3, 4, PipelineCondition.Always),
        new(4, 5),
    ]);
    var context = new SampleContext(0);
    var executor = new ManagedExecutor();
    using var cancellation = new CancellationTokenSource();
    Task execution = plan.ExecuteAsync(executor, context, cancellation.Token).AsTask();
    Check(context.Started.SequenceEqual(new[] { "PrepareResources", "Payload" }), "Resource preparation and payload must both start without blocking each other.");
    Check(executor.Preparation.TryComplete(), "Preparation completion must be accepted.");
    Check(!context.Started.Contains("Record"), "Record must wait for both inputs.");
    Check(executor.Payload.TryComplete(), "Payload completion must be accepted.");
    Check(context.Started.Contains("Submit") && context.Started.Contains("Wait"), "Submit must lead to the external completion wait.");
    Check(!execution.IsCompleted && !context.Started.Contains("Publish"), "Submission is not external completion.");

    if (cancel)
    {
        cancellation.Cancel();
        Check(!execution.IsCompleted, "Cancellation must retain the external owner until completion.");
    }

    // A real device adapter would forward its fence/callback here. No device is claimed by this sample.
    Task notification = executor.NotifyExternalEndAsync(context.ExternalEnd.Task);
    context.ExternalEnd.SetResult();
    await notification;
    if (cancel)
    {
        bool canceled = false;
        try
        {
            await execution;
        }
        catch (OperationCanceledException)
        {
            canceled = true;
        }

        Check(canceled && !context.Started.Contains("Publish"), "Canceled work must drain without publication.");
    }
    else
    {
        await execution;
        Check(context.Started[^1] == "Publish", "Publish must follow actual external completion.");
    }

    Check(!executor.ExternalCompletion.TryComplete(), "Duplicate terminal notifications must be rejected.");
}

static void Check(bool condition, string message)
{
    if (!condition)
    {
        throw new InvalidOperationException(message);
    }
}
