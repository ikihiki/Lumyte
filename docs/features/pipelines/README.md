# Pipelines

## 処理をつないで段数を数える

入力と変換の2段を一組にします。「もう一組つなぐ」を押すと、実行計画の段数が2、4、6と増えます。

<!-- lumyte:example id=plan kind=signals -->
```csharp
using Lumyte.Pipelines;

var pair = new PipelineTemplate(
    [new PipelineStageDefinition(new LogicalStageKey("Input")),
     new PipelineStageDefinition(new LogicalStageKey("Convert"))],
    [new PipelineDependency(0, 1)]);
var template = pair;
int count = 2;
preview.Text("段数", () => count);
preview.Button("もう一組つなぐ", () =>
{
    if (count == 10) return;
    template = template.Concat(pair, [new PipelineDependency(count - 1, count)]);
    using var plan = new CompiledPipelinePlan(template);
    count = plan.StageCount;
});
```

<!-- lumyte:verify -->
```csharp
preview.Invoke("もう一組つなぐ");
if (count != 4)
{
    throw new InvalidOperationException("Unexpected preview state.");
}
```

依存関係は前の組の末尾から次の組の先頭へ張ります。例は10段で止まります。ここで試すのは計画の構築で、ワーカースレッドの起動ではありません。

例えば画像を読む処理と縮小する処理は直列、同じ原画から異なるサイズを作る処理は分岐です。[画像の読み込み](../resources/images.md)で題材を、[実行基盤](../execution/README.md)で仕事を進める側を確認します。描画パスをつなぐ場合は [RenderGraph](../graphics/gpu.md) と比較してください。

## 手元での実行と検証

段階・分岐・fork/join・外部完了通知を組み合わせます。managed executorで、GPUやAudioなしに実行順序と完了を検証します。

## 実行環境と操作

Run directly or through the sample launcher:

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/pipelines/README.md#workflow
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/pipelines/README.md#workflow
```

The executable throws if any assertion fails. It exercises a straight typed
input/increment template, two flattened invocations with distinct call sites,
and two independent one-shot plans (10 -> 11 and 20 -> 21). It also checks both
branch ports and an explicit OR merge. Resource preparation and payload start
independently; their AND join gates recording, submission and publication.
Publication waits for a manually signaled TaskCompletionSource representing
external completion, not merely submission. Wait is a cleanup stage reached by
an Always edge, so fault/cancellation cannot suppress an already-submitted
operation’s drain. The external adapter retains ownership until callback
quiescence; if submission never happened, Wait completes without a callback.
Ordinary Publish remains suppressed after fault/cancellation. No GPU, audio device or actual
hardware completion is claimed.

Only ManagedExecutor maps logical keys to execution targets and typed callbacks.
Compiled metadata contains no application delegate or target. Reuse immutable
PipelineTemplate metadata through its direct constructor and pure Concat;
construct each CompiledPipelinePlan directly and never rerun it. Array positions
identify call sites; dependencies point from Before to After. Metadata snapshots
caller arrays, demonstrated by mutating the original arrays before execution.

Strict NativeAOT validation uses the same executable and assertions:

```sh
dotnet publish samples/Lumyte.Documentation.Runner -c Release -p:PublishAot=true -p:ILLinkTreatWarningsAsErrors=true -p:IlcTreatWarningsAsErrors=true -o artifacts/pipelines-aot
./artifacts/pipelines-aot/Lumyte.Pipelines.Sample
```

### CPU integration

The same executable also runs CpuPipelineDemo using Lumyte.Pipelines.Execution.
This separate integration library provides CpuPipelineModule and typed CPU
construction scopes; the neutral graph examples above still use direct plans.
No additional executable, launcher ID or AOT producer is needed.

Five programs are built under one module before ExecutionRuntime construction
freezes declarations. Assertions cover heterogeneous unary/binary values with a
shared producer executed once, an actually suspended StageAsync with an
independent sibling and gated consumer, both boolean branch ports with Merge,
identity without a CPU transform, and rejection of a second ExecuteAsync.
The async callback checks that Execution supplies a SynchronizationContext both
before and after its await. No detached Task.Run, automatic pumping or fake
scheduler is used.

Each case runs with Host placement and one worker in Cooperative and ThreadPool
modes on native platforms. Browsers run only Cooperative, selected at runtime
with OperatingSystem.IsBrowser(). The caller synchronously pumps host lifecycle
and jobs with a finite timeout, preserving the fixed host thread, and awaits
each completed source-backed result exactly once. StopAsync is likewise pumped
and observed in finally. Programs are disposed only after their result has
been observed; they do not own the borrowed runtime or managed input. The
runtime exposes StopAsync for teardown, not IDisposable.

The managed samples lane and balanced-2 AOT group both register this consumer.
The existing strict NativeAOT invocation above exercises both the neutral graph
and CPU integration assertions; no GPU or hardware execution is claimed.

### Typed CPU template execution

CpuPipelineDemo.Templates uses the public template API in this separate sample
assembly, without friend access or reflection factories. It runs with one
worker in Cooperative and ThreadPool modes on native platforms, and selects
Cooperative on browser targets. The existing managed launcher and NativeAOT
consumer include these calls; no executable or AOT publication is added.

Assertions cover nested invocation, two independent calls versus sharing one
returned value, a skipped invocation with an ungated outer producer, and typed
reference-backed request inputs. Fixed registrations create fresh instances
after runtime start, keep capacity until successful Dispose, and preserve an
already created instance after binding closure. An actually suspended branch
in one instance does not block or select the other instance's branch. Templates
are closed before runtime construction to verify retained definition pins.

The strict NativeAOT command above exercises both old and new CPU consumers.
Browser-target trimmed publication establishes build compatibility, not actual
browser execution or GPU validation.

### CPU subpipeline boundaries

CpuPipelineDemo.SubPipelines uses the public SubPipeline API from this separate
sample assembly. It checks that an early selected result cannot start its
parent consumer while an unused asynchronous child remains suspended. After
releasing that child, the parent runs exactly once. It also checks immutable
entry/exit/member metadata, nested ParentId relationships and two independently
executed registered template instances after the original template closes.

The existing managed launch and strict NativeAOT consumer include these cases.
Native runs cover Cooperative and ThreadPool with one worker; browser builds
select Cooperative. No new sample ID or executable registration is required.
The boundary is CPU completion, not a GPU submission or hardware fence.

### Direct ten-input CPU operations

CpuPipelineDemo.HighArity directly calls synchronous and asynchronous ten-input
operations using heterogeneous value and reference types. It exercises normal,
template and subpipeline builders, two independent registered template instances,
and a real asynchronous yield through Execution's workflow context. Cooperative
and native ThreadPool modes use one worker; browser builds select Cooperative.
The same public sample remains the NativeAOT consumer, without friend access,
reflection, a new executable or a new catalog entry.

### SingleCommand child execution

CpuPipelineDemo.SingleCommand runs synchronous child work, a repeated-input
10-argument operation, an unused side effect and a nested PerStage child in a
SingleCommand ancestor. It checks the retained logical group metadata, smaller
dispatch plan, same handler-thread execution and publication after all child
work, plus two independent registered template instances. Native ThreadPool
coverage uses four workers, while Cooperative and browser use one. These public
consumer assertions complement the library tests of actual Command invocation;
thread identity alone is not a unique Command identity. The existing managed
and NativeAOT sample consumer includes the new path without another executable.

### Environment isolation

The SingleCommand consumer also declares an asynchronous sibling in both the
normal parent and template definitions. It checks completion for all three inputs
while the synchronous child retains one handler-thread body. This verifies that a
child's command-scoped Environment does not change parent async dispatch or leak
across the two registered template instances. Internal tests separately check the
original node references, environment parent chains and actual Command identity.

The typed boundary example also verifies that ExitBoundary observes the incoming
environment after the derived child plan completes and before the parent successor.
It uses public common APIs in this existing sample executable, including NativeAOT.

### 実行間の状態保持

CpuPipelineDemo.Sessionsは公開APIだけで型付き状態スロットを宣言し、同じ
CpuTemplateBindingから作る一回実行の結果をPipelineSessionで引き継ぐ。
同じレイアウトを使う別セッションの独立性とResetAsyncも確認する。
CooperativeとThreadPoolの両モードを実行し、既存のNativeAOT公開にも含める。
GPUの同期や資産保持はこのCPU用の例では検証しない。

## 実行コード

<!-- lumyte:example id=workflow lane=integration -->
```csharp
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
```

## BoundaryEnvironmentDemo

<!-- lumyte:declarations -->
```csharp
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
```

## CpuPipelineDemo.HighArity

<!-- lumyte:declarations -->
```csharp
using Lumyte.Execution;
using Lumyte.Pipelines.Execution;

internal static partial class CpuPipelineDemo
{
    private static async Task RunHighArityModeAsync(CpuExecutionMode mode)
    {
        var module = new CpuPipelineModule("sample-ten-inputs");
        using CpuPipelineBuilder<int> normal = module.CreateBuilder<int>("normal-ten");
        using CompiledCpuPipeline<int, string> program = normal.Build(DeclareNormalTen(normal));
        using var source = new CpuPipelineTemplateBuilder<int>("template-ten");
        using CpuPipelineTemplate<int, string> template = source.Build(DeclareTemplateTen(source));
        using CpuTemplateBinding<int, string> binding = module.RegisterTemplate("registered-ten", template, new() { MaxInstances = 2 });
        using CpuPipelineBuilder<int> grouped = module.CreateBuilder<int>("subpipeline-ten");
        CpuValue<string> exported = grouped.SubPipeline("ten-input-child", grouped.Input, DeclareChildTen);
        using CompiledCpuPipeline<int, string> childProgram = grouped.Build(exported);
        Check(childProgram.SubPipelines.Count == 1, "Direct ten-input stages must preserve the child boundary.");
        template.Dispose();

        var runtime = new ExecutionRuntime([module]);
        runtime.PrepareOnCurrentHost(OwnerPlacement.Host, mode, 1, new ExecutionOptions());
        try
        {
            ValueTask starting = runtime.StartAsync();
            PumpUntil(runtime, () => starting.IsCompleted);
            await starting;
            ValueTask<string> normalResult = program.ExecuteAsync(1);
            ValueTask<string> childResult = childProgram.ExecuteAsync(9);
            using CompiledCpuPipeline<int, string> first = binding.CreateInstance();
            using CompiledCpuPipeline<int, string> second = binding.CreateInstance();
            ValueTask<string> firstResult = first.ExecuteAsync(2);
            ValueTask<string> secondResult = second.ExecuteAsync(7);
            PumpUntil(runtime, () => normalResult.IsCompleted && childResult.IsCompleted && firstResult.IsCompleted && secondResult.IsCompleted);
            Check(await normalResult == ExpectedTen(1), "Normal direct ten-input sync/async arguments must preserve heterogeneous ordering.");
            Check(await childResult == ExpectedTen(9), "Child direct ten-input stages must finish before publishing their export.");
            Check(await firstResult == ExpectedTen(2) && await secondResult == ExpectedTen(7), "Template direct ten-input instances must not share slots or completion state.");
            Console.WriteLine($"CPU direct inputs: {mode}, one worker; ten heterogeneous inputs, sync/async, normal/template/subpipeline scopes passed (managed; no GPU).");
        }
        finally
        {
            ValueTask stopping = runtime.StopAsync();
            PumpUntil(runtime, () => stopping.IsCompleted);
            await stopping;
        }
    }

    private static CpuValue<string> DeclareNormalTen(CpuPipelineBuilder<int> builder)
    {
        CpuValue<int> a = builder.Input;
        CpuValue<string> b = builder.Stage("b", builder.Input, static _ => "two");
        CpuValue<long> c = builder.Stage("c", builder.Input, static _ => 3L);
        CpuValue<float> d = builder.Stage("d", builder.Input, static _ => 4f);
        CpuValue<double> e = builder.Stage("e", builder.Input, static _ => 5d);
        CpuValue<decimal> f = builder.Stage("f", builder.Input, static _ => 6m);
        CpuValue<short> g = builder.Stage("g", builder.Input, static _ => (short)7);
        CpuValue<byte> h = builder.Stage("h", builder.Input, static _ => (byte)8);
        CpuValue<char> i = builder.Stage("i", builder.Input, static _ => '9');
        CpuValue<ArityReference> j = builder.Stage("j", builder.Input, static _ => new ArityReference("ten"));
        CpuValue<string> sync = builder.Stage("sync-ten", a, b, c, d, e, f, g, h, i, j, FormatTen);
        CpuValue<string> asynchronous = builder.StageAsync("async-ten", a, b, c, d, e, f, g, h, i, j, FormatTenAsync);
        return builder.Stage("combine", sync, asynchronous, static (left, right) => left + ";" + right);
    }

    private static CpuTemplateValue<string> DeclareTemplateTen(CpuPipelineTemplateBuilder<int> builder)
    {
        CpuTemplateValue<int> a = builder.Input;
        CpuTemplateValue<string> b = builder.Stage("b", builder.Input, static _ => "two");
        CpuTemplateValue<long> c = builder.Stage("c", builder.Input, static _ => 3L);
        CpuTemplateValue<float> d = builder.Stage("d", builder.Input, static _ => 4f);
        CpuTemplateValue<double> e = builder.Stage("e", builder.Input, static _ => 5d);
        CpuTemplateValue<decimal> f = builder.Stage("f", builder.Input, static _ => 6m);
        CpuTemplateValue<short> g = builder.Stage("g", builder.Input, static _ => (short)7);
        CpuTemplateValue<byte> h = builder.Stage("h", builder.Input, static _ => (byte)8);
        CpuTemplateValue<char> i = builder.Stage("i", builder.Input, static _ => '9');
        CpuTemplateValue<ArityReference> j = builder.Stage("j", builder.Input, static _ => new ArityReference("ten"));
        CpuTemplateValue<string> sync = builder.Stage("sync-ten", a, b, c, d, e, f, g, h, i, j, FormatTen);
        CpuTemplateValue<string> asynchronous = builder.StageAsync("async-ten", a, b, c, d, e, f, g, h, i, j, FormatTenAsync);
        return builder.Stage("combine", sync, asynchronous, static (left, right) => left + ";" + right);
    }

    private static CpuValue<string> DeclareChildTen(CpuSubPipelineBuilder<int> builder)
    {
        CpuValue<int> a = builder.Input;
        CpuValue<string> b = builder.Stage("b", builder.Input, static _ => "two");
        CpuValue<long> c = builder.Stage("c", builder.Input, static _ => 3L);
        CpuValue<float> d = builder.Stage("d", builder.Input, static _ => 4f);
        CpuValue<double> e = builder.Stage("e", builder.Input, static _ => 5d);
        CpuValue<decimal> f = builder.Stage("f", builder.Input, static _ => 6m);
        CpuValue<short> g = builder.Stage("g", builder.Input, static _ => (short)7);
        CpuValue<byte> h = builder.Stage("h", builder.Input, static _ => (byte)8);
        CpuValue<char> i = builder.Stage("i", builder.Input, static _ => '9');
        CpuValue<ArityReference> j = builder.Stage("j", builder.Input, static _ => new ArityReference("ten"));
        CpuValue<string> sync = builder.Stage("sync-ten", a, b, c, d, e, f, g, h, i, j, FormatTen);
        CpuValue<string> asynchronous = builder.StageAsync("async-ten", a, b, c, d, e, f, g, h, i, j, FormatTenAsync);
        return builder.Stage("combine", sync, asynchronous, static (left, right) => left + ";" + right);
    }

    private static string FormatTen(int a, string b, long c, float d, double e, decimal f, short g, byte h, char i, ArityReference j)
        => FormattableString.Invariant($"{a}|{b}|{c}|{d}|{e}|{f}|{g}|{h}|{i}|{j.Text}");

    private static async ValueTask<string> FormatTenAsync(int a, string b, long c, float d, double e, decimal f, short g, byte h, char i, ArityReference j, CancellationToken token)
    {
        await Task.Yield();
        token.ThrowIfCancellationRequested();
        return FormatTen(a, b, c, d, e, f, g, h, i, j);
    }

    private static string ExpectedTen(int input)
    {
        string single = FormattableString.Invariant($"{input}|two|3|4|5|6|7|8|9|ten");
        return single + ";" + single;
    }

    private sealed record ArityReference(string Text);
}
```

## CpuPipelineDemo.Sessions

<!-- lumyte:declarations -->
```csharp
using Lumyte.Execution;
using Lumyte.Pipelines;
using Lumyte.Pipelines.Execution;

internal static partial class CpuPipelineDemo
{
    private static async Task RunSessionsModeAsync(CpuExecutionMode mode)
    {
        var layoutBuilder = new PipelineStateLayoutBuilder();
        PipelineStateSlot<int> total = layoutBuilder.State("total", 0);
        PipelineStateLayout layout = layoutBuilder.Build();
        await using var session = new PipelineSession(layout, new());
        await using var other = new PipelineSession(layout, new());
        using var source = new CpuPipelineTemplateBuilder<PipelineStateInput<int>>("session-definition");
        CpuTemplateValue<int> output = source.Stage("accumulate", source.Input, input =>
        {
            int next = checked(input.State.Read(total) + input.Input);
            input.State.Write(total, next);
            return next;
        });
        using CpuPipelineTemplate<PipelineStateInput<int>, int> template = source.Build(output);
        var module = new CpuPipelineModule("sample-session");
        using CpuTemplateBinding<PipelineStateInput<int>, int> binding = module.RegisterTemplate("accumulate", template);
        var runtime = new ExecutionRuntime([module]);
        runtime.PrepareOnCurrentHost(OwnerPlacement.Host, mode, 1, new ExecutionOptions());
        try
        {
            ValueTask starting = runtime.StartAsync();
            PumpUntil(runtime, () => starting.IsCompleted);
            await starting;
            ValueTask<int> first = session.ExecuteAsync(binding, 2);
            PumpUntil(runtime, () => first.IsCompleted);
            Check(await first == 2, "A new session starts from the declared initial state.");
            ValueTask<int> second = session.ExecuteAsync(binding, 3);
            PumpUntil(runtime, () => second.IsCompleted);
            Check(await second == 5, "Session state carries over between one-shot instances.");
            ValueTask<int> separate = other.ExecuteAsync(binding, 7);
            PumpUntil(runtime, () => separate.IsCompleted);
            Check(await separate == 7, "Separate sessions do not share mutable state.");
            await session.ResetAsync();
            ValueTask<int> reset = session.ExecuteAsync(binding, 1);
            PumpUntil(runtime, () => reset.IsCompleted);
            Check(await reset == 1, "Reset restores the declared initial state.");
            Console.WriteLine($"CPU sessions: {mode}; carryover, isolation and reset passed.");
        }
        finally
        {
            ValueTask stopping = runtime.StopAsync();
            PumpUntil(runtime, () => stopping.IsCompleted);
            await stopping;
        }
    }
}
```

## CpuPipelineDemo.SingleCommand

<!-- lumyte:declarations -->
```csharp
using Lumyte.Execution;
using Lumyte.Pipelines.Execution;

internal static partial class CpuPipelineDemo
{
    private static async Task RunSingleCommandModeAsync(CpuExecutionMode mode)
    {
        var module = new CpuPipelineModule("sample-single-command");
        using CpuPipelineBuilder<CommandInput> builder = module.CreateBuilder<CommandInput>("single-command");
        _ = builder.StageAsync("parent-async-sibling", builder.Input, ObserveEnvironmentSiblingAsync);
        CpuValue<int> exported = builder.SubPipeline("batch", builder.Input, DeclareCommandChild, executionMode: CpuSubPipelineExecutionMode.SingleCommand);
        using CompiledCpuPipeline<CommandInput, int> program = builder.Build(builder.Stage("after", exported, builder.Input, FinishCommand));
        Check(program.DispatchStageCount < program.StageCount, "SingleCommand must collapse dispatch while retaining logical stage identities.");
        Check(program.SubPipelines.Count == 2 && program.SubPipelines.Any(group => group.ExecutionMode == CpuSubPipelineExecutionMode.SingleCommand), "Nested logical group metadata and the declared mode must survive compilation.");

        using var definition = new CpuPipelineTemplateBuilder<CommandInput>("single-command-template");
        _ = definition.StageAsync("parent-async-sibling", definition.Input, ObserveEnvironmentSiblingAsync);
        CpuTemplateValue<int> templateOutput = definition.SubPipeline("batch", definition.Input, DeclareCommandChild, executionMode: CpuSubPipelineExecutionMode.SingleCommand);
        using CpuPipelineTemplate<CommandInput, int> template = definition.Build(definition.Stage("after", templateOutput, definition.Input, FinishCommand));
        Check(template.DispatchStageCount < template.StageCount, "Templates must retain logical metadata and collapsed dispatch counts.");
        using CpuTemplateBinding<CommandInput, int> binding = module.RegisterTemplate("single-command-instances", template, new() { MaxInstances = 2 });
        template.Dispose();

        var runtime = new ExecutionRuntime([module]);
        runtime.PrepareOnCurrentHost(OwnerPlacement.Host, mode, mode == CpuExecutionMode.ThreadPool ? 4 : 1, new ExecutionOptions());
        try
        {
            ValueTask starting = runtime.StartAsync();
            PumpUntil(runtime, () => starting.IsCompleted);
            await starting;
            var input = new CommandInput(3);
            ValueTask<int> result = program.ExecuteAsync(input);
            using CompiledCpuPipeline<CommandInput, int> first = binding.CreateInstance();
            using CompiledCpuPipeline<CommandInput, int> second = binding.CreateInstance();
            var firstInput = new CommandInput(1);
            var secondInput = new CommandInput(5);
            ValueTask<int> a = first.ExecuteAsync(firstInput);
            ValueTask<int> b = second.ExecuteAsync(secondInput);
            PumpUntil(runtime, () => result.IsCompleted && a.IsCompleted && b.IsCompleted);
            Check(await result == 138 && await a == 118 && await b == 158, "SingleCommand instances must preserve typed inputs, nested work and independent state.");
            Check(input.AsyncSiblingCalls == 1 && firstInput.AsyncSiblingCalls == 1 && secondInput.AsyncSiblingCalls == 1, "A command-scoped Environment must not change parent async sibling dispatch or leak across template instances.");
            Console.WriteLine($"CPU SingleCommand: {mode}; synchronous ten-input work, nested PerStage child, isolated async siblings, logical/dispatch metadata and independent instances passed (managed; no GPU).");
        }
        finally
        {
            ValueTask stopping = runtime.StopAsync();
            PumpUntil(runtime, () => stopping.IsCompleted);
            await stopping;
        }
    }

    private static CpuValue<int> DeclareCommandChild(CpuSubPipelineBuilder<CommandInput> child)
    {
        CpuValue<int> first = child.Stage("increment", child.Input, static input =>
        {
            MarkCommand(input);
            return input.Value + 1;
        });
        CpuValue<int> nested = child.SubPipeline("nested-per-stage", child.Input, inner =>
            inner.Stage("double", inner.Input, static input =>
            {
                MarkCommand(input);
                return input.Value * 2;
            }));
        _ = child.Stage("unused-side-effect", child.Input, static input =>
        {
            MarkCommand(input);
            input.SideEffects++;
            return -1;
        });
        return child.Stage(
            "ten-input",
            first,
            first,
            first,
            first,
            first,
            first,
            first,
            first,
            nested,
            child.Input,
            static (a1, a2, a3, a4, a5, a6, a7, a8, a9, input) =>
            {
                MarkCommand(input);
                return a1 + a2 + a3 + a4 + a5 + a6 + a7 + a8 + a9;
            });
    }

    private static async ValueTask<int> ObserveEnvironmentSiblingAsync(CommandInput input, CancellationToken token)
    {
        await Task.Yield();
        token.ThrowIfCancellationRequested();
        input.AsyncSiblingCalls++;
        return input.Value;
    }

    private static void MarkCommand(CommandInput input) => input.ThreadIds.Add(Environment.CurrentManagedThreadId);

    private static int FinishCommand(int value, CommandInput input)
    {
        Check(input.ThreadIds.Count == 4 && input.ThreadIds.Distinct().Count() == 1 && input.SideEffects == 1, "All child operations must finish on their single handler thread before the parent consumes the export.");
        return value + 100;
    }

    private sealed class CommandInput(int value)
    {
        internal int Value { get; } = value;

        internal List<int> ThreadIds { get; } = [];

        internal int SideEffects { get; set; }

        internal int AsyncSiblingCalls { get; set; }
    }
}
```

## CpuPipelineDemo.SubPipelines

<!-- lumyte:declarations -->
```csharp
using Lumyte.Execution;
using Lumyte.Pipelines.Execution;

internal static partial class CpuPipelineDemo
{
    private static async Task RunSubPipelinesModeAsync(CpuExecutionMode mode)
    {
        var module = new CpuPipelineModule("sample-subpipelines");
        var release = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        int entered = 0;
        int selected = 0;
        int after = 0;
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("whole-child");
        CpuValue<int> childOutput = builder.SubPipeline("prepare", builder.Input, child =>
        {
            CpuValue<int> value = child.Stage("double", child.Input, input =>
            {
                Interlocked.Increment(ref selected);
                return input * 2;
            });
            _ = child.StageAsync<int, int>("unused-async", child.Input, async (input, token) =>
            {
                Interlocked.Increment(ref entered);
                int addition = await release.Task;
                token.ThrowIfCancellationRequested();
                return input + addition;
            });
            return value;
        });
        CpuValue<int> output = builder.Stage("after", childOutput, value =>
        {
            Interlocked.Increment(ref after);
            return value + 1;
        });
        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        Check(entered == 0 && selected == 0 && after == 0, "Subpipeline construction must not run user operations.");
        Check(program.SubPipelines.Count == 1, "A child must retain a structural boundary, not just a name.");
        CpuSubPipelineInfo info = program.SubPipelines[0];
        Check(info.ParentId is null && info.Stages.Contains(info.EntryStage) && info.Stages.Contains(info.ExitStage), "The group must describe its own entry, exit and members.");

        using var definition = new CpuPipelineTemplateBuilder<int>("nested-group-definition");
        CpuTemplateValue<int> templateOutput = definition.SubPipeline("outer", definition.Input, child =>
        {
            CpuValue<int> inner = child.SubPipeline("inner", child.Input, nested =>
                nested.Stage("increment", nested.Input, static value => value + 1));
            return child.Stage("double", inner, static value => value * 2);
        });
        using CpuPipelineTemplate<int, int> template = definition.Build(templateOutput);
        Check(template.SubPipelines.Count == 2 && template.SubPipelines.Count(group => group.ParentId is not null) == 1, "Nested groups must preserve structural parent identities.");
        using CpuTemplateBinding<int, int> binding = module.RegisterTemplate("nested-groups", template, new() { MaxInstances = 2 });
        template.Dispose();

        var runtime = new ExecutionRuntime([module]);
        runtime.PrepareOnCurrentHost(OwnerPlacement.Host, mode, 1, new ExecutionOptions());
        try
        {
            ValueTask starting = runtime.StartAsync();
            PumpUntil(runtime, () => starting.IsCompleted);
            await starting;

            ValueTask<int> result = program.ExecuteAsync(3);
            PumpUntil(runtime, () => Volatile.Read(ref entered) == 1 && Volatile.Read(ref selected) == 1);
            Check(!result.IsCompleted && Volatile.Read(ref after) == 0, "An early selected output must not release the parent while an unused child is suspended.");
            release.SetResult(10);
            PumpUntil(runtime, () => result.IsCompleted);
            Check(await result == 7 && after == 1, "The parent must resume once after all child members terminate.");

            using CompiledCpuPipeline<int, int> first = binding.CreateInstance();
            using CompiledCpuPipeline<int, int> second = binding.CreateInstance();
            Check(first.SubPipelines.Count == 2 && second.SubPipelines.Count == 2, "Registered instances must retain nested group metadata.");
            ValueTask<int> a = first.ExecuteAsync(3);
            ValueTask<int> b = second.ExecuteAsync(7);
            PumpUntil(runtime, () => a.IsCompleted && b.IsCompleted);
            Check(await a == 8 && await b == 16, "Registered subpipelines must have independent typed slots and completion state.");
            Console.WriteLine($"CPU subpipelines: {mode}, one worker; whole-child completion, nested boundaries and retained template instances passed (managed; no GPU).");
        }
        finally
        {
            release.TrySetResult(0);
            ValueTask stopping = runtime.StopAsync();
            PumpUntil(runtime, () => stopping.IsCompleted);
            await stopping;
        }
    }
}
```

## CpuPipelineDemo.Templates

<!-- lumyte:declarations -->
```csharp
using Lumyte.Execution;
using Lumyte.Pipelines.Execution;

internal static partial class CpuPipelineDemo
{
    private static async Task RunTemplatesModeAsync(CpuExecutionMode mode)
    {
        int producerCalls = 0;
        using var source = new CpuPipelineTemplateBuilder<int>("increment-definition");
        CpuTemplateValue<int> next = source.Stage("increment", source.Input, value =>
        {
            Interlocked.Increment(ref producerCalls);
            return value + 1;
        });
        using CpuPipelineTemplate<int, int> increment = source.Build(next);
        using var nestedSource = new CpuPipelineTemplateBuilder<int>("nested-definition");
        CpuTemplateValue<int> nestedInput = nestedSource.Invoke("increment", increment, nestedSource.Input);
        using CpuPipelineTemplate<int, int> nested = nestedSource.Build(nestedSource.Stage("double", nestedInput, static value => value * 2));

        var module = new CpuPipelineModule("sample-templates");
        using CpuPipelineBuilder<int> composedSource = module.CreateBuilder<int>("two-calls-and-sharing");
        CpuValue<int> left = composedSource.Invoke("left", increment, composedSource.Input);
        CpuValue<int> right = composedSource.Invoke("right", increment, composedSource.Input);
        CpuValue<int> shared = composedSource.Stage("share-left", left, left, static (a, b) => a + b);
        using CompiledCpuPipeline<int, int> composed = composedSource.Build(composedSource.Stage("sum", shared, right, static (a, b) => a + b));
        using CpuTemplateBinding<int, int> binding = module.RegisterTemplate("numbers", nested, new() { MaxInstances = 2 });

        int outerCalls = 0;
        using CpuPipelineBuilder<bool> conditionalSource = module.CreateBuilder<bool>("conditional-call");
        CpuBranch condition = conditionalSource.Branch("choose", conditionalSource.Input);
        CpuValue<int> outer = conditionalSource.Stage("outer", conditionalSource.Input, _ =>
        {
            Interlocked.Increment(ref outerCalls);
            return 3;
        });
        CpuValue<int> selected = conditionalSource.Invoke("conditional-template", nested, outer, condition.True);
        CpuValue<int> fallback = conditionalSource.Stage("fallback", conditionalSource.Input, static _ => 99, condition.False);
        using CompiledCpuPipeline<bool, int> conditional = conditionalSource.Build(conditionalSource.Merge("result", selected, fallback));

        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        int yesCalls = 0;
        int noCalls = 0;
        using var choices = new CpuPipelineTemplateBuilder<TemplateRequest>("async-choice-definition");
        CpuBranch choice = choices.Branch("choose", choices.Stage("decision", choices.Input, static input => input.Selected));
        CpuTemplateValue<int> yes = choices.StageAsync(
            "yes",
            choices.Input,
            async (input, token) =>
        {
            Interlocked.Increment(ref yesCalls);
            entered.SetResult();
            int addition = await release.Task;
            token.ThrowIfCancellationRequested();
            return input.Value + addition;
        },
            choice.True);
        CpuTemplateValue<int> no = choices.Stage(
            "no",
            choices.Input,
            input =>
        {
            Interlocked.Increment(ref noCalls);
            return input.Value - 1;
        },
            choice.False);
        using CpuPipelineTemplate<TemplateRequest, int> choiceTemplate = choices.Build(choices.Merge("merge", yes, no));
        using CpuTemplateBinding<TemplateRequest, int> choiceBinding = module.RegisterTemplate("choices", choiceTemplate, new() { MaxInstances = 2 });

        // Already imported programs and registrations retain immutable definitions.
        increment.Dispose();
        nested.Dispose();
        choiceTemplate.Dispose();
        var runtime = new ExecutionRuntime([module]);
        runtime.PrepareOnCurrentHost(OwnerPlacement.Host, mode, 1, new ExecutionOptions());
        try
        {
            ValueTask starting = runtime.StartAsync();
            PumpUntil(runtime, () => starting.IsCompleted);
            await starting;
            ValueTask<int> composedResult = composed.ExecuteAsync(3);
            PumpUntil(runtime, () => composedResult.IsCompleted);
            Check(await composedResult == 12 && producerCalls == 2, "Two template calls are independent while reusing a returned value shares its producer.");
            ValueTask<int> conditionalResult = conditional.ExecuteAsync(false);
            PumpUntil(runtime, () => conditionalResult.IsCompleted);
            Check(await conditionalResult == 99 && outerCalls == 1 && producerCalls == 2, "A skipped template must not gate its outer producer or run internal work.");

            using (CompiledCpuPipeline<int, int> first = binding.CreateInstance())
            using (CompiledCpuPipeline<int, int> second = binding.CreateInstance())
            {
                CheckTemplateCapacity(binding);
                ValueTask<int> firstResult = first.ExecuteAsync(2);
                ValueTask<int> secondResult = second.ExecuteAsync(8);
                PumpUntil(runtime, () => firstResult.IsCompleted && secondResult.IsCompleted);
                Check(await firstResult == 6 && await secondResult == 18, "Parallel template instances must not mix typed slots or inputs.");
                CheckTemplateCapacity(binding);
            }

            using (CompiledCpuPipeline<int, int> nextInstance = binding.CreateInstance())
            {
                binding.Dispose();
                ValueTask<int> nextResult = nextInstance.ExecuteAsync(10);
                PumpUntil(runtime, () => nextResult.IsCompleted);
                Check(await nextResult == 22, "Successful disposal returns capacity; closing the binding preserves an already created instance.");
                bool closed = false;
                try
                {
                    using CompiledCpuPipeline<int, int> unused = binding.CreateInstance();
                }
                catch (ObjectDisposedException)
                {
                    closed = true;
                }

                Check(closed, "A closed binding must reject new instances.");
            }

            using CompiledCpuPipeline<TemplateRequest, int> delayed = choiceBinding.CreateInstance();
            using CompiledCpuPipeline<TemplateRequest, int> immediate = choiceBinding.CreateInstance();
            ValueTask<int> delayedResult = delayed.ExecuteAsync(new(5, true));
            ValueTask<int> immediateResult = immediate.ExecuteAsync(new(10, false));
            PumpUntil(runtime, () => entered.Task.IsCompleted && immediateResult.IsCompleted);
            Check(!delayedResult.IsCompleted && await immediateResult == 9 && yesCalls == 1 && noCalls == 1, "A suspended instance must not block or select branches for another instance.");
            release.SetResult(3);
            PumpUntil(runtime, () => delayedResult.IsCompleted);
            Check(await delayedResult == 8 && producerCalls == 5, "Actual asynchronous completion and fresh per-input template instantiation must be retained.");
            Console.WriteLine($"CPU templates: {mode}, one worker; nested invocation, conditional activation, isolated instances, capacity and retained definitions passed (managed; no GPU).");
        }
        finally
        {
            ValueTask stopping = runtime.StopAsync();
            PumpUntil(runtime, () => stopping.IsCompleted);
            await stopping;
        }
    }

    private static void CheckTemplateCapacity(CpuTemplateBinding<int, int> binding)
    {
        bool exhausted = false;
        try
        {
            using CompiledCpuPipeline<int, int> unexpected = binding.CreateInstance();
        }
        catch (InvalidOperationException)
        {
            exhausted = true;
        }

        Check(exhausted, "Created and observed-but-undisposed instances must retain their capacity.");
    }

    private sealed record TemplateRequest(int Value, bool Selected);
}
```

## CpuPipelineDemo

<!-- lumyte:declarations -->
```csharp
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
```

## ManagedExecutor

<!-- lumyte:declarations -->
```csharp
using Lumyte.Pipelines;

// "Where" and typed application callbacks live only in this consumer, not in compiled metadata.
internal sealed class ManagedExecutor : IPipelineStageExecutor<SampleContext>
{
    internal PipelineStageCompletionToken Preparation { get; private set; }

    internal PipelineStageCompletionToken Payload { get; private set; }

    internal PipelineStageCompletionToken ExternalCompletion { get; private set; }

    public void Start(LogicalStageKey key, int callSiteId, SampleContext context, PipelineStageCompletionToken completion)
    {
        context.Started.Add(key.Id);
        context.CallSites.Add(callSiteId);
        switch (key.Id)
        {
            case "PrepareResources": Preparation = completion; return;
            case "Payload": Payload = completion; return;
            case "Wait":
                if (context.Submitted)
                {
                    ExternalCompletion = completion;
                    return;
                }

                break;
            case "Submit": context.Submitted = true; break;
            case "Increment": Increment(context); break;
            case "Input": context.Value = context.Input; break;
            case "Choose":
            case "Yes":
            case "No":
            case "Merge":
            case "Record":
            case "Publish": break;
            default: throw new InvalidOperationException($"Unknown logical stage: {key.Id}");
        }

        if (!completion.TryComplete(context.Selected))
        {
            throw new InvalidOperationException("The stage already ended.");
        }
    }

    internal async Task NotifyExternalEndAsync(Task actualEnd)
    {
        await actualEnd.ConfigureAwait(false);
        if (!ExternalCompletion.TryComplete())
        {
            throw new InvalidOperationException("External completion was already reported.");
        }
    }

    private static void Increment(SampleContext context) => context.Value++;
}
```

## SampleContext

<!-- lumyte:declarations -->
```csharp
internal sealed class SampleContext(int initial)
{
    internal int Input { get; } = initial;

    internal int Value { get; set; } = initial;

    internal bool Submitted { get; set; }

    internal bool Selected { get; init; }

    internal List<string> Started { get; } = [];

    internal List<int> CallSites { get; } = [];

    internal TaskCompletionSource ExternalEnd { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
}
```
