using System.Threading.Tasks.Sources;
using Lumyte.Execution;

namespace Lumyte.Pipelines.Execution;

internal sealed class CpuProgramRegistration<TInput, TOutput> : ICpuProgram
{
    private readonly CpuDefinition _definition;
    private readonly int _output;
    private readonly CpuNode[] _endpoints;
    private readonly WorkflowPort<RootCommand, CpuOutcome<TOutput>> _root = new();

    internal CpuProgramRegistration(string name, CpuDefinition definition, int output)
    {
        Name = name;
        _definition = definition;
        _output = output;
        _endpoints = definition.Create(new CpuInstanceMap(definition.Factories.Length));
    }

    internal string Name { get; }

    public void Declare(ModuleBuilder builder, string prefix)
    {
        builder.Workflow<RootCommand, CpuOutcome<TOutput>, RootHandler>(prefix + "/root", new RootHandler(this), _root);
        for (int i = 0; i < _endpoints.Length; i++)
        {
            _endpoints[i].Declare(builder, prefix + "/n" + i.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    internal CompiledCpuPipeline<TInput, TOutput> Create(Action? release)
    {
        var slots = new CpuInstanceMap(_definition.Factories.Length);
        CpuNode[] nodes = _definition.Create(slots);
        for (int i = 0; i < nodes.Length; i++)
        {
            nodes[i].BorrowEndpoint(_endpoints[i]);
        }

        return new CompiledCpuPipeline<TInput, TOutput>(Name, new CompiledPipelinePlan(_definition.DispatchMetadata, _definition.Budget), slots.Get<TInput>(0), slots.Get<TOutput>(_output), nodes, slots.Slots, this, release, _definition.Groups, _definition.Factories.Length);
    }

    internal CommandEnqueueStatus Enqueue(CompiledCpuPipeline<TInput, TOutput> program, TInput input, out IValueTaskSource<CpuOutcome<TOutput>>? source, CancellationToken token)
    {
        var command = new RootCommand(this, program, input);
        return _root.Enqueue(in command, out source, token);
    }

    private readonly record struct RootCommand(CpuProgramRegistration<TInput, TOutput> Owner, CompiledCpuPipeline<TInput, TOutput> Program, TInput Input);

    private sealed class RootHandler(CpuProgramRegistration<TInput, TOutput> owner) : IWorkflowHandler<RootCommand, CpuOutcome<TOutput>>
    {
        public ValueTask<CpuOutcome<TOutput>> ExecuteAsync(RootCommand command, CancellationToken cancellationToken)
        {
            if (!ReferenceEquals(command.Owner, owner) || !command.Program.BelongsTo(owner))
            {
                throw new InvalidOperationException("Foreign CPU root.");
            }

            return command.Program.RunRootAsync(command.Input, cancellationToken);
        }
    }
}
