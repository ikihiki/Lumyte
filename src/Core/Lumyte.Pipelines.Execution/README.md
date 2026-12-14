# Typed CPU pipelines on Execution

CpuPipelineModule adds typed CPU value wiring to the existing Execution
runtime. It does not change the direct-construction API of the generic Core
CompiledPipelinePlan, and it does not introduce a scheduler. User operations
are registered only as private CPU commands or CPU workflows.

## Build, register, execute and observe

~~~csharp
var module = new CpuPipelineModule("application-cpu");
using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("label");
CpuValue<int> next = builder.Stage("increment", builder.Input, value => value + 1);
CpuValue<string> text = builder.Stage("format", next, value => "value=" + value);
using CompiledCpuPipeline<int, string> program = builder.Build(text);

var runtime = new ExecutionRuntime([module]);
runtime.PrepareOnCurrentHost(
    OwnerPlacement.Host, CpuExecutionMode.Cooperative, 1, new ExecutionOptions());
ValueTask start = runtime.StartAsync();
while (!start.IsCompleted)
{
    runtime.PumpHostLifecycle(32, TimeSpan.FromMilliseconds(2));
}

start.GetAwaiter().GetResult();
ValueTask<string> result = program.ExecuteAsync(10);
while (!result.IsCompleted)
{
    runtime.PumpJobs(32, TimeSpan.FromMilliseconds(2));
    runtime.PumpHostLifecycle(32, TimeSpan.FromMilliseconds(2));
}

string label = result.GetAwaiter().GetResult(); // "value=11"; releases root capacity.
ValueTask stop = runtime.StopAsync();
while (!stop.IsCompleted)
{
    runtime.PumpJobs(32, TimeSpan.FromMilliseconds(2));
    runtime.PumpHostLifecycle(32, TimeSpan.FromMilliseconds(2));
}

stop.GetAwaiter().GetResult();
~~~

Imports are System, System.Threading.Tasks, Lumyte.Execution and
Lumyte.Pipelines.Execution. The caller owns Runtime lifecycle and fixed-host
pumping. The example reads results only after completion; it never blocks a
worker on pending work. Applications can put these pump calls in their normal
host turns. ThreadPool mode uses the same program and existing runtime worker
limit; the library never automatically pumps or stops a borrowed runtime.

One CpuPipelineModule may hold many programs. ExecutionRuntime rejects two
instances of the same module implementation type, so use CreateBuilder with
unique program names instead of adding a module per program. Program and stage
names are diagnostic; private endpoint names use numeric prefixes and cannot
collide because a user name contains slashes.

## Heterogeneous binary arguments and a shared producer

~~~csharp
CpuValue<int> source = builder.Stage("source", builder.Input, value => value + 1);
CpuValue<string> label = builder.Stage("label", source, value => "n=" + value);
CpuValue<int> doubled = builder.Stage("double", source, source, (a, b) => a + b);
CpuValue<string> joined = builder.Stage("join", label, doubled, (s, n) => s + ":" + n);
~~~

Both binary arguments keep their declared types and order. Repeating the same
value is legal: the dependency is deduplicated but both argument references
remain. The producer executes once, including across fan-out and diamond joins.
Managed reference DTOs and structs containing references are supported; public
input and output types do not have a struct constraint.

## Asynchronous CPU work

~~~csharp
CpuValue<int> loaded = builder.StageAsync<int, int>(
    "load", builder.Input, async (value, token) =>
    {
        await externalReady.Task;
        token.ThrowIfCancellationRequested();
        return value + 1;
    });
CpuValue<string> final = builder.StageAsync<int, string, string>(
    "join", loaded, label, async (number, text, token) =>
    {
        await anotherReady.Task;
        token.ThrowIfCancellationRequested();
        return text + ":" + number;
    });
~~~

Here externalReady and anotherReady are application-owned TaskCompletionSource
notifications. A StageAsync function returns ValueTask and runs as a registered
Execution CPU workflow. Its normal awaits return to that workflow's scheduler;
waiting does not retain the only CPU worker. Independent branches can await and
release one another even with concurrency one. ConfigureAwait(false), async
void, detached work and blocking worker waits are outside the Execution workflow
contract. User operations must return promptly in each synchronous step.

## Boolean branches and selective typed merge

~~~csharp
using CpuPipelineBuilder<bool> choice = module.CreateBuilder<bool>("choice");
CpuBranch branch = choice.Branch("decision", choice.Input);
CpuValue<string> yes = choice.Stage("yes", choice.Input, _ => "yes", branch.True);
CpuValue<string> no = choice.Stage("no", choice.Input, _ => "no", branch.False);
CpuValue<string> selected = choice.Merge("select", yes, no);
using CompiledCpuPipeline<bool, string> program = choice.Build(selected);
~~~

Branch is an explicit logical boolean control node, not a type-reflection rule.
Merge uses Core Any semantics: wait for both predecessors to terminate, then
read exactly one available typed slot. An inactive branch propagates skip.
Two available candidates fault, no available candidate remains skipped, and
selecting unavailable output faults rather than returning default. Passing the
same handle twice to Merge is rejected; it is not a way to duplicate a choice.
Default CpuCondition means unconditional. Default or foreign CpuValue, foreign
conditions and default CpuBranch ports are rejected.

## Construction freeze and one-shot programs

- CreateBuilder, Stage, StageAsync, Branch and Build are pure declarations:
  no user operation, thread or runtime lifecycle work is invoked by building.
- Construction is not thread safe. Stage names are unique within a scope;
  Input is reserved for the logical input node. Program names are unique within
  the module and remain reserved even when a scope is abandoned.
- Build freezes once and includes every declared node, not only output
  ancestors. An identity Build(builder.Input) still executes declared side
  effects, and includes one logical input stage with no user work endpoint.
- Before Runtime construction, every scope must either Build or Dispose.
  Declare freezes the module immediately and rejects forgotten unbuilt scopes.
  Later construction is rejected. Disposing a built scope never invalidates
  its program; disposing an abandoned scope removes the pending declaration.
- ExecuteAsync atomically claims one submission before root admission. Repeated
  and concurrent calls are rejected, including after NotRunning, QueueFull or
  pre-cancellation. There is no public Run, Prepare, Reset or raw Core plan.

## Existing Execution owns all work and continuations

Each program registers one generic root WorkflowPort with a private typed
outcome result. Its struct payload holds the program and typed input. Input slots are initialized only when that root
actually enters, not before admission. A rejected or canceled-before-entry root
cannot leave input retained in a program slot.

The root captures its existing Execution SynchronizationContext, then executes
its own Core one-shot plan. Every logical Start posts to that root context
before a private endpoint is enqueued. Even an external-thread notification
cannot accidentally submit children outside workflow authority. Input, branch
and merge nodes perform only logical control/value transfer; user Func bodies
execute only in private Command or Workflow handlers registered for CPU work.
No arbitrary port, owner key, work options, untyped factory, global registry or
reflection-based target inference is accepted.

Every admitted node retains a generic typed observer, not a per-stage Task
bridge or async-void wrapper. Completion notifications only post back to the
root context. Observation captures source status before GetResult, consumes
it once to release Execution capacity, stores the typed result, then ends the
Core token. A Faulted OperationCanceledException remains the same original
fault; a source reporting Canceled is handled as cancellation. Rejections and
routing failures end the logical token rather than abandoning a started node.
The root spans logical completion and all accepted root-context callbacks.

## Result observation and disposal

ExecuteAsync returns a ValueTask backed by the program's single result adapter.
The root returns a private typed outcome containing the explicit Core terminal
status, value or original ExceptionDispatchInfo. Only an actually Succeeded
root source is mapped to that logical outcome; actual root callback faults
and pre-entry cancellation remain authoritative. Continuations delegate to the
actual root source. GetResult consumes that source exactly once before returning
the value or rethrowing the stored original exception. It does not convert the
operation to Task, automatically observe capacity, or classify cancellation
by exception type or the current user-token state.

Dispose is allowed before submission, after rejection with no accepted source,
or **after the accepted root result has been observed**. Active execution and
completed-but-unobserved accepted results both reject Dispose. Observe the
returned ValueTask exactly once, including faults and cancellation: GetResult
releases root capacity, then clears all typed slots and routing references.
Duplicate and pending reads are rejected. Dispose/Execute compete atomically.

Input/output objects, delegates and Runtime are borrowed. Clearing slots never
calls IDisposable on DTOs, native objects or other referents. Disposing a program
never stops Runtime or invalidates another program. User-captured delegate
state remains the user's responsibility; there is no owned-output cleanup API.

## Cancellation, stop and capacities

A user token suppresses pending normal Core starts and cooperatively reaches
StageAsync. Already-started work still finishes and is observed; synchronous
work that has begun retains its actual side effects and result. The first
observed stage fault wins over cancellation and later faults, and no root
completion discards an admitted sibling.

Public result status is Canceled for cancellation before root entry or an
explicitly Canceled Core execution after entry. A user handler faulting with
OperationCanceledException remains Faulted with the original exception, even
if the user token was also canceled. This distinction follows explicit Core
completion status through the private root outcome, not exception-type
inference. Cancellation after entry still waits for actual stage completion.
The actual root reservation remains held until public GetResult consumes the
real root source, including when logical cancellation is already visible.

Runtime Stop(Drain) and Stop(CancelPending) both preserve started roots under
the existing workflow-child continuation contract. Children queued by that
root remain admissible during Quiescing until the pipeline actually ends.
CancelPending can cancel an unentered root. Runtime stop is not a request to
cancel every unstarted logical node in an already-entered root; user tokens
provide that separate request. Caller pumping remains necessary in Cooperative.

Root plus private children consume ordinary Execution reservations. QueueFull
fails admission; it never waits for capacity while retaining the only slot.
There is no reserved lifecycle-cleanup admission guarantee. PipelineBudget
bounds logical stages, edges and join controls before growth and copied Core
storage. It includes input, branch and merge nodes, but is not the Runtime's
MaxGraphNodes accounting. Typed slots, node/handler/observer objects and DTO
referents have additional storage costs; DTO buffer bytes remain caller-owned
and are not automatically charged to Execution's payload budget. CPU integration
uses per-node typed objects and makes no zero-allocation or benchmark claim.

## Tests and scope

Tests/Core/Lumyte.Pipelines.Execution.Tests uses actual ExecutionRuntime, not
mock port dispatch. Coverage includes Cooperative/ThreadPool with one worker,
multiple workers, heterogeneous and repeated arguments, asynchronous
cross-release, branches/merge, identity, all-node execution, module freeze,
QueueFull, shutdown continuation admission, cancellation/fault status identity,
exact result observation, borrowed lifetime and submission/disposal races.

No native GPU, host/device schema, owned lease, automatic fallback, fusion,
custom CPU scheduler or automatic host pump is implemented by this package.

## Reusable analyzed CPU templates

CpuPipelineTemplateBuilder builds immutable typed factories and neutral
PipelineTemplate metadata. It never evaluates user operations. The resulting
CpuPipelineTemplate has no Execute, Prepare or Reset method. Ordinary CPU
builders can Invoke it, including nested or conditional calls. Each invocation
has separate identities; only reuse of its returned CpuValue shares a producer.
Conditional invocation gates all internal work, including unused operations and
Any merges, without gating the caller's input producer. Import failure rolls
back the added graph, names and capacities.

For repeated inputs on one runtime, register a template before Runtime
construction and create fresh one-shot instances after declaration:

~~~csharp
using var source = new CpuPipelineTemplateBuilder<int>("increment");
using var template = source.Build(source.Stage("add", source.Input, static x => x + 1));
var module = new CpuPipelineModule("cpu");
using var binding = module.RegisterTemplate("numbers", template,
    new CpuTemplateOptions { MaxInstances = 2 });
// Construct and start ExecutionRuntime with module using the host loop above.
using CompiledCpuPipeline<int, int> instance = binding.CreateInstance();
ValueTask<int> result = instance.ExecuteAsync(10);
// Pump until completion and observe the actual result once, as above: 11.
~~~

Fixed typed endpoints belong to the registration. Every instance owns fresh
slots, node/completion/source state and a CompiledPipelinePlan built from the
shared immutable metadata; CreateInstance does not Declare or reconnect ports.
Input DTOs may contain references. Handler captures are borrowed and may run
concurrently across calls, bindings or runtimes; callers own synchronization.

MaxInstances defaults to one and is reserved before state allocation. Unused,
active, completed-unobserved and observed-undisposed instances all retain a
slot. Successful instance.Dispose returns it once; a rejected Dispose does
not. This limit is independent of Execution root/child queue admission. A
rejected root still consumes that instance's one-shot execution right.

Template.Dispose closes new Invoke/RegisterTemplate admissions while retained
definitions remain valid. Binding.Dispose closes new creation but preserves
already created instances. Neither unregisters endpoints or disposes borrowed
input, output or handlers. There is no new scheduler or reusable execution state.
[ADR-CORE-0010](../../../docs/adr/core/CORE-0010-cpu-pipeline-execution-builder.md#テンプレートによる定義の再利用)
contains the canonical contract.

## Subpipeline completion boundaries

Use SubPipeline to define a private child graph. Its exported value becomes
available to the parent only after every child member has terminated, including
asynchronous side effects that do not produce the selected output.

~~~csharp
CpuValue<int> prepared = builder.SubPipeline("prepare", builder.Input, child =>
{
    CpuValue<int> value = child.Stage("double", child.Input, static input => input * 2);
    _ = child.StageAsync<int, int>("side-effect", child.Input, async (input, token) =>
    {
        await externalReady.Task;
        token.ThrowIfCancellationRequested();
        return input;
    });
    return value;
});
CpuValue<int> next = builder.Stage("after-child", prepared, static value => value + 1);
~~~

The configure callback runs once during construction; it only declares work.
Do not execute application work in that callback. The child has its own Input,
Stage/StageAsync, Branch/Merge, Invoke and nested SubPipeline operations. Parent,
foreign and default symbols are rejected inside the child. A captured child
builder is closed when the callback exits. Only the returned parent-owned value
crosses the boundary; even returning child.Input waits for all child members.

SubPipeline is a structural completion group, not another template-registration
or execution API. Templates may contain groups, and Invoke preserves their
entry/exit/member identities. CompiledCpuPipeline.SubPipelines and
CpuPipelineTemplate.SubPipelines expose immutable definition-local group IDs,
ParentId and stage membership. Reusing metadata does not share runtime slots.

The existing Execution runtime runs every child stage. There is no child
runtime, nested ExecuteAsync, scheduler or worker-blocking wait. Independent
branches keep their concurrency. Cancellation suppresses pending work while
started asynchronous operations drain; faults never publish the child output.
Input DTOs, captured state and the runtime remain borrowed. Capacity includes
synthetic entry/exit/control nodes and expansion is transactional.

The existing pipelines sample exercises this boundary in Cooperative and
ThreadPool modes, including an early selected output with an unused suspended
sibling, nested groups and independent registered template instances.

## Direct input arities up to ten

Stage and StageAsync directly accept one through ten typed values on the normal,
template and subpipeline builders. Inputs may have different types. For three
or more inputs, callers no longer need a packing Stage or an intermediate tuple.

~~~csharp
CpuValue<int> sum = builder.Stage("sum-three", a, b, c, static (x, y, z) => x + y + z);
CpuValue<int> ten = builder.Stage("sum-ten", a, b, c, d, e, f, g, h, i, j,
    static (v1, v2, v3, v4, v5, v6, v7, v8, v9, v10) =>
        v1 + v2 + v3 + v4 + v5 + v6 + v7 + v8 + v9 + v10);
~~~

The symbols above are previously declared local `CpuValue<int>` inputs. Each call
adds one operation node with all input-success dependencies and the optional
condition; no packing operations are inserted. Reusing one producer in multiple
argument positions preserves every argument while deduplicating its dependency.
StageAsync places CancellationToken last in the callback, after all data inputs.
All arguments and delegate validity are checked before graph mutation.

Template imports remap all inputs and outputs into fresh instance slots. Child
completion still waits for the whole group, including unused asynchronous work.
This extends stage arity only: program/template/subpipeline entry schemas remain
one typed aggregate input. The runtime, scheduler, ownership and cancellation
contracts are unchanged. Inputs beyond ten can still be represented by a typed
aggregate; no object-array or reflection invocation API is introduced.

## One synchronous child Command

The default subpipeline mode is PerStage. To run a closed synchronous child in
one actual Execution CPU Command invocation, select SingleCommand:

~~~csharp
CpuValue<int> value = builder.SubPipeline("batch", builder.Input, child =>
{
    CpuValue<int> a = child.Stage("prepare", child.Input, static input => input + 1);
    return child.Stage("finish", a, static input => input * 2);
}, executionMode: CpuSubPipelineExecutionMode.SingleCommand);
~~~

StageAsync is rejected throughout the child, including completed ValueTasks,
skipped branches, templates and nested groups. Never block a synchronous handler
waiting for sibling or external work; use PerStage for asynchronous operations.
All synchronous input arities remain typed. A SingleCommand ancestor runs nested
PerStage and SingleCommand declarations inline within its one Command. It does
not create another runtime or scheduler, and is not a fixed host-thread setting.

StageCount and SubPipelines membership remain logical. DispatchStageCount reports
the collapsed parent plan size, including control work; it is not a Command
count. EntryStage/ExitStage/Stages are not indices into that collapsed dispatch
array. Template instances retain logical mode/hierarchy metadata and independent
slots and plans. The real Command result is observed before publishing an export.
A skipped export genuinely skips its dependent parent stages rather than supplying
a default value. Cancellation stops pending inline work between callbacks but
cannot forcibly interrupt a running synchronous delegate. Runtime CancelPending
drains an already-started SingleCommand body unless user cancellation or a parent
fault requests an inline checkpoint stop; no runtime shutdown token is invented.
Existing root result
observation, fault classification and borrowed input ownership remain in force.

## Scope-local Environment and boundary hooks

Every logical CpuNode receives a CpuExecutionEnvironment through Execute.
The original logical CpuNode array and its operation objects are preserved.
Normal environments dispatch through the existing CPU Command/Workflow endpoints;
a derived command environment verifies its real WorkContext and invokes the same
node inline. Environment selection never uses mutable global or thread-local
routing policy. The internal Command-context marker is diagnostic only.

The parent and private plans are `CompiledPipelinePlan<CpuExecutionEnvironment>`.
The common typed plan snapshots boundary dispatch indices and calls the typed
IPipelineEnvironmentExecutor.EnterBoundary rather than Start at those indices.
The CPU executor only connects that hook to CpuBoundaryRunner; it no longer
chooses ordinary versus boundary dispatch itself. The private plan receives the
derived command environment as its ExecuteAsync argument, not an executor capture.
The non-generic dependency engine remains shared and unchanged.

There is no CpuSingleCommandNode and no substitute group node. CpuBoundaryRunner
is a separate boundary/endpoint object: Begin captures the parent environment,
starts one Command, derives command/scoped environments inside its handler, and
End observes the real result source before notifying the parent. Nested scopes
inherit the active command lease. A parent environment is never overwritten or
restored as shared mutable state. Fresh template instances keep their own nodes,
environments, boundary state and slots, while borrowing fixed registered endpoints.

The physical dispatch metadata and index mapping still lower a maximal
SingleCommand region into one dispatch unit. Its table points to a boundary hook,
not a replacement CpuNode. Logical StageCount and group membership remain intact;
DispatchStageCount still describes physical control-plan stages, not command count.
The private closed plan references the original member node objects. Asynchronous
siblings outside the region continue using their normal environment. Existing
sync-only validation, outcome/skip/cancellation semantics and disposal rules remain.

After CpuBoundaryRunner.End observes the actual Command result, its terminal
notification passes through the common plan's ExitBoundary hook before releasing
parent successors. Existing CPU executors use the default empty hook; custom
common executors may override it. It is synchronous and retains no additional
Command, scheduler or mutable shared Environment.
