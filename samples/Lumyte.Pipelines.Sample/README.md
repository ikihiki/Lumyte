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

The managed samples lane and balanced-2 AOT group both register this consumer.
