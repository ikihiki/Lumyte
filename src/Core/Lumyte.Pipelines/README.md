# Logical compiled pipelines

PipelineTemplate is reusable immutable metadata. PipelineBuilder flattens
stages and templates into a **new, one-shot** CompiledPipelinePlan. The plan
itself owns execution state: its only execution entry is ExecuteAsync.
There is no prepared run, reset or executable template.

The graph describes **what and when**, not where. An external
`IPipelineStageExecutor<TContext>` receives the logical key, flattened call-site
index, typed input and completion capability. The executor owns stage
implementations, CPU dispatch, selected devices, queues and native handles.
No device, executor or application context is captured in compiled metadata.
Execute borrows the executor and never disposes it.

## Chain and external execution

After(after, before) requires predecessor success. Every stage starts at most
once. Independent ready stages start without awaiting earlier stages. The
executor may complete inline or retain its token until external work actually
ends. Start must return promptly; the core does not create threads or dispatch
CPU work.

~~~csharp
using var builder = new PipelineBuilder();
PipelineStageHandle prepare = builder.Add(new LogicalStageKey("prepare"));
PipelineStageHandle publish = builder.Add(new LogicalStageKey("publish"));
builder.After(publish, prepare);
using CompiledPipelinePlan plan = builder.Compile();
await plan.ExecuteAsync(executor, typedContext, cancellationToken);
~~~

Here executor implements `IPipelineStageExecutor<TContext>` for the actual
context type. A minimal synchronous typed implementation is:

~~~csharp
sealed class IncrementExecutor : IPipelineStageExecutor<int[]>
{
    public void Start(
        LogicalStageKey key,
        int callSiteId,
        int[] context,
        PipelineStageCompletionToken completion)
    {
        context[callSiteId]++;
        completion.TryComplete();
    }
}
~~~

The context is strongly typed, not an untyped argument bag. For different
stage-specific arguments the external executor can map call-site IDs to its
own typed input/output state. This library does not implement a host/device
type schema, automatic GPU translation or fallback.

## Fan-out and AND join

~~~csharp
PipelineStageHandle source = builder.Add(new LogicalStageKey("source"));
PipelineStageHandle left = builder.Add(new LogicalStageKey("left"));
PipelineStageHandle right = builder.Add(new LogicalStageKey("right"));
PipelineStageHandle merge = builder.Add(new LogicalStageKey("merge"));
builder.After(left, source);
builder.After(right, source);
builder.After(merge, left);
builder.After(merge, right);
~~~

The shared producer starts once. Both children can be pending simultaneously.
The default PipelineJoin.All starts merge only when every incoming condition
matches. Every join resolves after **all predecessors terminate**. Explicit
PipelineJoin.Any then requires at least one matching condition; it is not a
race that starts a consumer while another predecessor is still writing.

Dependencies are unique by (before, after, condition). Repeating that exact
triple is rejected. Multiple different conditions between the same endpoints
are allowed and count as separate incoming conditions: All requires every
condition to match, while Any requires at least one. Thus True and False edges
from one predecessor never activate an All successor, but activate an Any
successor on either successful branch port.

## Branches and skip propagation

~~~csharp
PipelineStageHandle branch = builder.Add(new LogicalStageKey("branch"));
PipelineStageHandle yes = builder.Add(new LogicalStageKey("yes"));
PipelineStageHandle no = builder.Add(new LogicalStageKey("no"));
PipelineStageHandle merge = builder.Add(new LogicalStageKey("merge"), PipelineJoin.Any);
builder.After(yes, branch, PipelineCondition.True);
builder.After(no, branch, PipelineCondition.False);
builder.After(merge, yes);
builder.After(merge, no);
~~~

The branch executor calls completion.TryComplete(selectedPort). The inactive
branch becomes skipped and propagates terminal notifications; OR merge does
not wait forever for work that cannot start. An AND join over both branch
outputs skips instead. Success accepts either successful port; Always accepts
success, failure, cancellation and skip.

## Reusable templates and fresh executions

~~~csharp
using var templateBuilder = new PipelineTemplateBuilder();
PipelineStageHandle input = templateBuilder.Add(new LogicalStageKey("input"));
PipelineStageHandle increment = templateBuilder.Add(new LogicalStageKey("increment"));
templateBuilder.After(increment, input);
PipelineTemplate template = templateBuilder.Build();

using var builder = new PipelineBuilder();
PipelineStageHandle[] first = builder.Include(template);
PipelineStageHandle[] second = builder.Include(template);
builder.After(second[0], first[1]);
using CompiledPipelinePlan plan = builder.Compile();
await plan.ExecuteAsync(executor, typedContext);
~~~

Each Include creates ordinary flattened call sites, not a nested execution.
Returned handles belong to the receiving builder; template-builder and other-
builder handles are rejected. To execute again, create another builder,
include the same template and compile another plan. Build/Compile freezes a
builder once, including failed cycle validation. Dispose closes a builder
without invalidating products already built.

## Prepare, submit, wait, publish

These are ordinary logical keys, not privileged lifecycle operations:

~~~text
PrepareResources ----+
                     +--> Record --> Submit --> Wait --> Publish
Payload -------------+
~~~

Wait must be cleanup-eligible with an Always dependency on Submit, while
Publish stays normal work:

~~~csharp
PipelineStageHandle submit = builder.Add(new LogicalStageKey("Submit"));
PipelineStageHandle wait = builder.Add(new LogicalStageKey("Wait"), cleanup: true);
PipelineStageHandle publish = builder.Add(new LogicalStageKey("Publish"));
builder.After(wait, submit, PipelineCondition.Always);
builder.After(publish, wait);
~~~

The external executor records whether Submit actually accepted an operation
before completing Submit. Wait checks that state: if nothing was accepted,
it completes immediately without waiting; otherwise it retains its token
until the **actual external end notification**. This ownership persists when
cancellation or sibling failure occurs after submission but before Wait
starts. A normal Wait could be skipped in that interval and must not own
an already-accepted operation. Publish remains suppressed after cancellation
or failure even though Wait still drains.

SubmitIsNotExternalCompletionAsync and ExternalOwnershipTests use managed
TaskCompletionSource-driven mock notifications; no real GPU behavior is claimed.

## Faults, cancellation and cleanup

~~~csharp
PipelineStageHandle work = builder.Add(new LogicalStageKey("work"));
PipelineStageHandle cleanup = builder.Add(new LogicalStageKey("cleanup"), cleanup: true);
builder.After(cleanup, work, PipelineCondition.Always);
~~~

- Execute atomically claims the plan. Repeated/concurrent calls throw, including
  after empty, precanceled or failed execution. A null executor is an argument
  error and does not consume execution.
- Cancellation suppresses pending normal starts. Started work is not aborted;
  its executor must still notify completion. During fault/cancellation, cleanup
  starts only after all already-started work drains. Cleanup needs explicit
  matching dependencies, normally Always edges.
- Every started stage must notify once via TryComplete, TryFail or TryCancel.
  Default, duplicate and late tokens return false. Tokens cannot be publicly
  constructed or redirected to another plan.
- The first observed exception wins over cancellation and later exceptions.
  An executor's OperationCanceledException is a **fault**, not requested
  cancellation. A throw from Start after inline completion is still observed.
  No failure is returned before other started work and cleanup terminate.
  A throw without a prior terminal notification declares that stage ended;
  Start must not leave unnotified external work pending when throwing.
- The cancellation registration is disposed exactly once before completion is
  published, without holding the graph lock. No stage buffers are freed by
  cancellation. The executor remains responsible for external lifetimes.
- Plan Dispose is idempotent before start or after completion and rejects
  execution in progress. It never waits, cancels or disposes foreign state.

## Storage and limits

Compilation validates finite PipelineBudget stage, edge and join/control
limits, handle ownership, enum values, duplicate edges and cycles. Include
reserves a whole invocation before copying it. Negative limits are rejected;
zero limits allow an empty graph. Storage is nonpooled initially.

The hot stage table uses only two necessary 32-bit fields (8 bytes): CSR
successor begin and join-control index. Stage/end/spec ID is the implicit
index; the next stage's begin or edge length bounds successors. There are no
padding-only spec IDs or argument-map offsets: typed input is external.
Ordinary single-predecessor stages have no join counter. Only multiple-
predecessor joins get remaining/match/required counters (12 bytes per join).
Additional element storage includes one status byte and one selected-port
boolean per stage, three preallocated integer queues (12 bytes of capacity
per stage), cold immutable stage specifications (key, join, cleanup), and
12-byte dependency records. Object/array headers, keys and capacity metadata
are additional; 8 bytes is not the total memory cost per stage.

These arrays provide iterative O(V + E) control propagation. There are no
per-stage tasks, completion sources, objects or closures.

One updater drains logical readiness on the calling/completion thread, with
Start outside the graph lock and started state published first. Inline ends
enqueue rather than recurse; cross-thread completions use the same lock and
cannot lose a wakeup. This is logical control, not a CPU dispatch scheduler.
Each Start must be finite; the graph does not enforce a wall-clock fairness
slice. Use an external pump/dispatcher when target work needs cooperative
scheduling. No fusion, pooling or reusable plans are provided. No timing or
allocation benchmark result is claimed.

## Executable examples

The strict net10.0 xUnit project tests/Core/Lumyte.Pipelines.Tests covers:

- SynchronousChainIsIterativeAsync: 4096 inline stages, dispatcher depth one.
- ForkJoinStartsEveryReadyBranchAsync: pending children and shared producer.
- BranchPortsAndExplicitJoinsAsync: both ports, skip, AND and OR.
- SubmitIsNotExternalCompletionAsync: parallel prepare/payload and end gating.
- TemplatesFlattenAndPlansAreIndependentAsync: two invocations, inputs 10/20
  yielding 11/21 in separate plans.
- FailureAndCancellationDrainStartedWorkAsync: suppression and cleanup drain.
- StartThrowIsNeverLostAsync: throw before and after inline end.
- FirstFaultSurvivesCancellationAndLaterFaultAsync: original fault identity.
- CompletionCannotCrossPlanOwnershipAsync: tokens retain their original owner.
- ConcurrentClaimAndParallelCompletionAsync: bounded callback stress.
- ExternalOwnershipTests: cancellation and sibling failure inside Submit,
  after acceptance but before Start returns, retain the external end wait.
- ValidationTests: capacities, cycles, foreign/default handles and lifecycle.
