using Lumyte.Execution;

namespace Lumyte.Pipelines.Execution;

/// <summary>Declares private CPU endpoints for multiple typed pipeline programs in one Execution runtime.</summary>
public sealed class CpuPipelineModule : IExecutionModule
{
    private readonly List<ICpuProgram> _programs = [];
    private readonly HashSet<string> _names = new(StringComparer.Ordinal);
    private int _pending;
    private bool _frozen;

    /// <summary>Initializes a new instance of the <see cref="CpuPipelineModule"/> class.</summary>
    /// <param name="name">The unique Execution module name.</param>
    public CpuPipelineModule(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Name = name;
    }

    /// <inheritdoc/>
    public string Name { get; }

    /// <summary>Creates a pure typed construction scope before module declaration. Construction is not thread safe.</summary>
    /// <typeparam name="TInput">The borrowed managed input type.</typeparam>
    /// <param name="programName">A unique diagnostic program name; names remain reserved after abandonment.</param>
    /// <param name="budget">Finite logical graph capacities, including input and control nodes.</param>
    /// <returns>A scope which must be built or disposed before runtime construction.</returns>
    public CpuPipelineBuilder<TInput> CreateBuilder<TInput>(string programName, PipelineBudget? budget = null)
    {
        VerifyMutable();
        ArgumentException.ThrowIfNullOrWhiteSpace(programName);
        if (_names.Contains(programName))
        {
            throw new ArgumentException("Duplicate program name.", nameof(programName));
        }

        var builder = new CpuPipelineBuilder<TInput>(this, programName, budget);
        _names.Add(programName);
        _pending++;
        return builder;
    }

    /// <inheritdoc/>
    public void Declare(ModuleBuilder builder)
    {
        VerifyMutable();
        _frozen = true;
        if (_pending != 0)
        {
            throw new InvalidOperationException("Every construction scope must be built or disposed before declaration.");
        }

        for (int i = 0; i < _programs.Count; i++)
        {
            _programs[i].Declare(builder, "p" + i.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    /// <inheritdoc/>
    public void Configure(ExecutionPlanBuilder builder, OwnerPlacement placement)
    {
    }

    /// <inheritdoc/>
    public ValueTask StartAsync(ModuleContext context, CancellationToken token) => ValueTask.CompletedTask;

    /// <inheritdoc/>
    public ValueTask StopAsync(ModuleContext context) => ValueTask.CompletedTask;

    internal void VerifyMutable()
    {
        if (_frozen)
        {
            throw new InvalidOperationException("CPU declarations are frozen.");
        }
    }

    internal void Finish(ICpuProgram? program)
    {
        if (program is not null)
        {
            VerifyMutable();
            _programs.Add(program);
        }

        _pending--;
    }
}
