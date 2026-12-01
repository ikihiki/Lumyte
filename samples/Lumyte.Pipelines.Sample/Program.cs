using Lumyte.Pipelines;

await TemplatesAsync();
await BranchAsync(true);
await BranchAsync(false);
await ExternalCompletionAsync(false);
await ExternalCompletionAsync(true);
Console.WriteLine("Pipelines: templates, both branch ports, fork/join and external completion passed (managed; no GPU).");

static async Task TemplatesAsync()
{
    using var templateBuilder = new PipelineTemplateBuilder();
    PipelineStageHandle input = templateBuilder.Add(new LogicalStageKey("Input"));
    PipelineStageHandle increment = templateBuilder.Add(new LogicalStageKey("Increment"));
    templateBuilder.After(increment, input);
    PipelineTemplate template = templateBuilder.Build();
    foreach (int initial in new[] { 10, 20 })
    {
        using var builder = new PipelineBuilder();
        PipelineStageHandle[] first = builder.Include(template);
        PipelineStageHandle[] second = builder.Include(template);
        builder.After(second[0], first[1]);
        using CompiledPipelinePlan plan = builder.Compile();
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
    using var builder = new PipelineBuilder();
    PipelineStageHandle branch = builder.Add(new LogicalStageKey("Choose"));
    PipelineStageHandle yes = builder.Add(new LogicalStageKey("Yes"));
    PipelineStageHandle no = builder.Add(new LogicalStageKey("No"));
    PipelineStageHandle merge = builder.Add(new LogicalStageKey("Merge"), PipelineJoin.Any);
    builder.After(yes, branch, PipelineCondition.True);
    builder.After(no, branch, PipelineCondition.False);
    builder.After(merge, yes);
    builder.After(merge, no);
    using CompiledPipelinePlan plan = builder.Compile();
    var context = new SampleContext(0) { Selected = selected };
    await plan.ExecuteAsync(new ManagedExecutor(), context);
    Check(context.Started.SequenceEqual(new[] { "Choose", selected ? "Yes" : "No", "Merge" }), "Only the selected port may run before the OR merge.");
}

static async Task ExternalCompletionAsync(bool cancel)
{
    using var builder = new PipelineBuilder();
    PipelineStageHandle prepare = builder.Add(new LogicalStageKey("PrepareResources"));
    PipelineStageHandle payload = builder.Add(new LogicalStageKey("Payload"));
    PipelineStageHandle record = builder.Add(new LogicalStageKey("Record"));
    PipelineStageHandle submit = builder.Add(new LogicalStageKey("Submit"));
    PipelineStageHandle wait = builder.Add(new LogicalStageKey("Wait"), cleanup: true);
    PipelineStageHandle publish = builder.Add(new LogicalStageKey("Publish"));
    builder.After(record, prepare);
    builder.After(record, payload);
    builder.After(submit, record);
    builder.After(wait, submit, PipelineCondition.Always);
    builder.After(publish, wait);
    using CompiledPipelinePlan plan = builder.Compile();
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
