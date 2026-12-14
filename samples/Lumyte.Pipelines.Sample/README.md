# Logical pipelines (managed)

Run directly or through the sample launcher:

```sh
dotnet run --project samples/Lumyte.Pipelines.Sample -c Release
dotnet run --project samples/Lumyte.Samples -c Release -- --sample pipelines --backend managed --configuration Release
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
dotnet publish samples/Lumyte.Pipelines.Sample -c Release -p:PublishAot=true -p:ILLinkTreatWarningsAsErrors=true -p:IlcTreatWarningsAsErrors=true -o artifacts/pipelines-aot
./artifacts/pipelines-aot/Lumyte.Pipelines.Sample
```

## CPU integration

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

## Typed CPU template execution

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

## CPU subpipeline boundaries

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

## Direct ten-input CPU operations

CpuPipelineDemo.HighArity directly calls synchronous and asynchronous ten-input
operations using heterogeneous value and reference types. It exercises normal,
template and subpipeline builders, two independent registered template instances,
and a real asynchronous yield through Execution's workflow context. Cooperative
and native ThreadPool modes use one worker; browser builds select Cooperative.
The same public sample remains the NativeAOT consumer, without friend access,
reflection, a new executable or a new catalog entry.

## SingleCommand child execution

CpuPipelineDemo.SingleCommand runs synchronous child work, a repeated-input
10-argument operation, an unused side effect and a nested PerStage child in a
SingleCommand ancestor. It checks the retained logical group metadata, smaller
dispatch plan, same handler-thread execution and publication after all child
work, plus two independent registered template instances. Native ThreadPool
coverage uses four workers, while Cooperative and browser use one. These public
consumer assertions complement the library tests of actual Command invocation;
thread identity alone is not a unique Command identity. The existing managed
and NativeAOT sample consumer includes the new path without another executable.

## Environment isolation

The SingleCommand consumer also declares an asynchronous sibling in both the
normal parent and template definitions. It checks completion for all three inputs
while the synchronous child retains one handler-thread body. This verifies that a
child's command-scoped Environment does not change parent async dispatch or leak
across the two registered template instances. Internal tests separately check the
original node references, environment parent chains and actual Command identity.

The typed boundary example also verifies that ExitBoundary observes the incoming
environment after the derived child plan completes and before the parent successor.
It uses public common APIs in this existing sample executable, including NativeAOT.

## 実行間の状態保持

CpuPipelineDemo.Sessionsは公開APIだけで型付き状態スロットを宣言し、同じ
CpuTemplateBindingから作る一回実行の結果をPipelineSessionで引き継ぐ。
同じレイアウトを使う別セッションの独立性とResetAsyncも確認する。
CooperativeとThreadPoolの両モードを実行し、既存のNativeAOT公開にも含める。
GPUの同期や資産保持はこのCPU用の例では検証しない。
