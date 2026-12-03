# Logical compiled pipelines

Construct CompiledPipelinePlan directly from logical stage descriptors and
directed dependency descriptors. Its constructor validates and snapshots the
caller data and creates a **one-shot prestart executable graph**. The plan
itself owns execution state; ExecuteAsync is its only execution entry.
There is no prepared run, reset or executable template.

The graph describes **what and when**, not where. An external
stage dispatcher implements the typed executor interface and receives a
logical key, flattened call-site index, typed input and completion capability.
It owns stage implementations, CPU dispatch, selected devices, queues and
native handles. Constructor metadata contains none of these resources.
Execute borrows the executor and never disposes it.

## 1. Direct chain

~~~csharp
using var plan = new CompiledPipelinePlan(
    [new(new LogicalStageKey("prepare")), new(new LogicalStageKey("publish"))],
    [new(before: 0, after: 1)]);
await plan.ExecuteAsync(executor, typedContext, cancellationToken);
~~~

PipelineDependency always names **before first, after second**: stage 0 must
succeed before stage 1. Descriptor position is the stage identity, with the
same index passed to the executor and used internally for end notifications.
Constructor calls cannot start work: executor and context are supplied only
to ExecuteAsync. Each stage starts at most once; independent ready stages
start without awaiting earlier ones. Start must return promptly. The core
does not create threads or dispatch CPU work.

## 2. Strongly typed external state

A minimal synchronous implementation uses a typed context, not an untyped
argument bag. The executor may map indices to its own typed input/output
state for stage-specific arguments.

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

The executor may end inline or retain the token until external work actually
ends. The library provides no host/device type schema, automatic GPU
translation or fallback. Stage descriptors contain managed string keys and
are not stackalloc-compatible unmanaged data.

## 3. Fan-out and AND join

~~~csharp
using var plan = new CompiledPipelinePlan(
    [new(new LogicalStageKey("source")), new(new LogicalStageKey("left")),
     new(new LogicalStageKey("right")), new(new LogicalStageKey("merge"))],
    [new(before: 0, after: 1), new(before: 0, after: 2),
     new(before: 1, after: 3), new(before: 2, after: 3)]);
~~~

The source runs once; both children may be pending simultaneously. Default
PipelineJoin.All requires every incoming condition to match. Every join
resolves after **all predecessors terminate**. PipelineJoin.Any then requires
at least one match; it does not race to start while other predecessors write.

Dependencies are unique by (before, after, condition). Exact duplicates are
rejected. Different conditions between the same endpoints are distinct join
inputs. True and False edges from one predecessor cannot both match an All
successor, but an Any successor accepts either successful port.

## 4. Branch ports and skip propagation

~~~csharp
using var plan = new CompiledPipelinePlan(
    [new(new LogicalStageKey("branch")), new(new LogicalStageKey("yes")),
     new(new LogicalStageKey("no")), new(new LogicalStageKey("merge"), PipelineJoin.Any)],
    [new(before: 0, after: 1, PipelineCondition.True),
     new(before: 0, after: 2, PipelineCondition.False),
     new(before: 1, after: 3), new(before: 2, after: 3)]);
~~~

The branch executor calls completion.TryComplete(selectedPort). The inactive
branch skips and propagates a terminal notification, so the OR join cannot
wait forever for work that will not start. An AND join over both outputs skips.
Success accepts either successful port; Always accepts all terminal outcomes,
including failure, cancellation and skip.

## 5. Immutable templates and cross-boundary composition

~~~csharp
var template = new PipelineTemplate(
    [new(new LogicalStageKey("input")), new(new LogicalStageKey("increment"))],
    [new(before: 0, after: 1)]);
PipelineTemplate twice = template.Concat(template, [new(before: 1, after: 2)]);
using var plan = new CompiledPipelinePlan(twice);
await plan.ExecuteAsync(executor, typedContext);
~~~

Concat returns fresh immutable metadata. It rebases the second template's
indices by the first template's stage count; additional cross-dependencies
already use combined graph indices. The two invocations above are call sites
0/1 and 2/3, with a cross-boundary dependency from 1 to 2. Neither input is
modified. Templates store no execution state and cannot execute.

Stages and Dependencies expose read-only spans over snapshotted immutable
descriptors. Constructors copy caller arrays; later mutation of either a
stage array or dependency array cannot change a plan or template. Templates
may share immutable storage with new plans, but never mutable execution state.

## 6. Fresh plans, independent typed inputs

~~~csharp
foreach (int input in new[] { 10, 20 })
{
    using var plan = new CompiledPipelinePlan(template);
    await plan.ExecuteAsync(executor, input);
}
~~~

The test TemplatesFlattenAndPlansAreIndependentAsync supplies a typed executor
that records increment results 11 and 21 in distinct plans. Repeated Execute
on the same plan is rejected; reuse immutable templates, not execution state.

## 7. Accepted external work remains owned until actual end

PrepareResources and Payload may run in parallel, then Record and Submit.
The external end wait must remain eligible after cancellation or failure:

~~~csharp
using var plan = new CompiledPipelinePlan(
    [new(new LogicalStageKey("Submit")),
     new(new LogicalStageKey("Wait"), cleanup: true),
     new(new LogicalStageKey("Publish"))],
    [new(before: 0, after: 1, PipelineCondition.Always), new(before: 1, after: 2)]);
~~~

Submit records acceptance in external typed state before ending its token.
Wait checks that state: no accepted operation means immediate completion;
otherwise it retains its token until the **actual external end notification**.
This ownership survives cancellation or sibling failure after submission but
before Wait starts. A normal Wait could be suppressed and must not own an
already-accepted operation. Publish remains normal work and is suppressed on
fault/cancellation even though Wait still drains. Tests use managed
TaskCompletionSource notifications, not real GPU proof.

## 8. Cleanup after terminal failure

~~~csharp
using var plan = new CompiledPipelinePlan(
    [new(new LogicalStageKey("work")), new(new LogicalStageKey("cleanup"), cleanup: true)],
    [new(before: 0, after: 1, PipelineCondition.Always)]);
~~~

Cleanup needs explicit matching dependencies, normally Always conditions.
During failure/cancellation it starts only after already-started work drains.

## Execution and ownership contract

- Execute atomically claims the plan, including empty, precanceled and failing
  execution. Repeated/concurrent calls throw. Null executor is an argument
  error and does not consume execution.
- Cancellation suppresses pending normal starts, never aborts started work or
  frees its external buffers. Every started stage must still notify completion.
- TryComplete, TryFail and TryCancel end a stage exactly once. Default,
  duplicate and late tokens return false; callers cannot publicly construct
  or redirect completion capabilities.
- The first observed exception wins over cancellation and later errors.
  An executor's OperationCanceledException is a fault, not requested cancel.
  Start throwing after inline end is still observed; siblings still drain.
  A throw without a prior terminal notification declares that stage ended;
  Start must not leave unnotified external work pending when throwing.
- The cancellation registration is disposed exactly once before completion
  publication, without holding the graph lock. External resources remain
  executor-owned; the borrowed executor is never disposed.
- Dispose is idempotent before start or after completion and rejects execution
  in progress. It never waits, cancels or disposes foreign state.

## Validation, storage and limits

Both descriptor constructors check finite PipelineBudget counts before
copying descriptor storage and allocating execution arrays. Negative limits,
invalid keys/enums, negative/out-of-range endpoints, self dependencies
(including default dependency 0 to 0), exact duplicates and cycles are
rejected. Join control capacity is checked before descriptor snapshots and
execution arrays. Empty stages/dependencies are valid with zero capacities.
Concat uses checked count/index arithmetic and checks combined capacities
before copying descriptors. Caller data must remain stable during constructor
or Concat calls; afterwards caller arrays may freely change.

The hot stage record contains only two necessary 32-bit fields (8 bytes):
CSR successor begin and join-control index. Stage/spec/end ID is implicit.
Next-stage begin or edge length bounds successors. Only multiple-predecessor
joins get remaining/match/required counters (12 bytes per join). Additional
storage includes one status byte and one port boolean per stage, three
preallocated integer queues (12 bytes of capacity per stage), cold immutable
stage descriptors, 12-byte dependency records and validation metadata retained
by reusable templates. Array/object headers and string keys cost additional
memory; 8 bytes is not total per-stage memory.

One updater propagates readiness iteratively in O(V + E) runtime work. Start
runs outside the graph lock after started state is published. Inline ends
enqueue rather than recurse; parallel callbacks use the same lock and cannot
lose wakeups. No per-stage tasks, completion sources, objects or closures are
created. One typed invocation adapter holds the borrowed executor/context
only during execution; one shared completion source belongs to the plan.

This is logical control, not a CPU dispatch scheduler. Start must be finite;
there is no wall-clock fairness slice. External dispatchers/pumps own target
scheduling. No pooling, fusion, reusable plans, native GPU implementation or
performance benchmark claims are provided.

## Executable acceptance examples

The net10.0 strict xUnit project tests/Core/Lumyte.Pipelines.Tests checks:

- 4096 inline stages with dispatcher depth one; ready parallel branches;
  shared producers; both branch ports; explicit All/Any and skip propagation.
- Parallel preparation/payload, Submit/Wait/Publish notification gating, and
  acceptance-to-Wait cancellation/fault races with no premature completion.
- Same-template composition twice, distinct flattened IDs, independent plans,
  stage/dependency array mutation isolation and a read-only public API.
- First-fault identity, throw before/after end, cancellation/draining, duplicate
  and late completion, empty one-shot execution and concurrent claim races.
- Descriptor validation, budgets, cycles, endpoint direction and 8-byte records.

## Typed environments and compiled boundaries

`CompiledPipelinePlan<TEnvironment>` fixes the environment type on the plan itself.
Its constructor accepts a PipelineTemplate and unique boundary dispatch indices.
Indices are validated and copied; caller mutations cannot alter routing.

~~~csharp
using var plan = new CompiledPipelinePlan<MyEnvironment>(template, [1]);
await plan.ExecuteAsync(executor, rootEnvironment, cancellationToken);
~~~

The executor implements `IPipelineEnvironmentExecutor<MyEnvironment>`. At index 1,
the common plan calls EnterBoundary(key, index, environment, completion); elsewhere
it calls Start with the same typed environment. The boundary hook may create a
child environment and execute a separate typed child plan with it. It must notify
the outer token only after the actual child work drains. No shared environment
mutation, automatic thread change, command submission or implicit disposal occurs
inside the common plan. Environments and executors are borrowed until drain.
Cancellation suppresses unstarted work but does not abandon admitted boundaries.
The original non-generic API and dependency engine remain available unchanged.

ExitBoundary receives the same incoming environment and PipelineBoundaryOutcome
when an entered boundary first reports termination. It runs synchronously before
parent dependencies are released, including fault/cancel/false-port outcomes.
Skipped-before-entry boundaries do not exit. Duplicate/reentrant notifications
are rejected. The default hook is empty for existing executors. Hooks must not
block or launch unobserved asynchronous work; they run on the notifying thread.
An exit-hook fault faults the boundary unless a body fault already has priority.
Faulted cancellation exceptions remain faults. Retained tokens do not keep the
interceptor's borrowed environment/executor alive after observation.
