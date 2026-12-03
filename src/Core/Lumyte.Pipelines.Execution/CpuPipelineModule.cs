using Lumyte.Execution;

namespace Lumyte.Pipelines.Execution;

/// <summary>Declares fixed private CPU endpoints for typed programs and template bindings.</summary>
public sealed class CpuPipelineModule : IExecutionModule
{
    private readonly object _gate = new();
    private readonly List<ICpuProgram> _programs = [];
    private readonly HashSet<string> _names = new(StringComparer.Ordinal);
    private int _pending;
    private int _state;

    /// <summary>Initializes a new instance of the <see cref="CpuPipelineModule"/> class.</summary>
    /// <param name="name">A unique module name.</param>
    public CpuPipelineModule(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Name = name;
    }

    /// <inheritdoc/>
    public string Name { get; }

    /// <summary>Creates a construction scope before declaration.</summary>
    /// <typeparam name="TInput">The input type.</typeparam>
    /// <param name="programName">Unique program name.</param>
    /// <param name="budget">Finite graph capacities.</param>
    /// <returns>A scope which must be built or abandoned before declaration.</returns>
    public CpuPipelineBuilder<TInput> CreateBuilder<TInput>(string programName, PipelineBudget? budget = null)
    {
        lock (_gate)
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
    }

    /// <summary>Pins metadata and reserves fixed endpoints before declaration.</summary>
    /// <typeparam name="TInput">The input type.</typeparam>
    /// <typeparam name="TOutput">The output type.</typeparam>
    /// <param name="name">Unique program or binding name.</param>
    /// <param name="template">The open template to pin.</param>
    /// <param name="options">Positive instance capacity, snapshotted here.</param>
    /// <returns>A bounded binding which can create instances after declaration.</returns>
    public CpuTemplateBinding<TInput, TOutput> RegisterTemplate<TInput, TOutput>(string name, CpuPipelineTemplate<TInput, TOutput> template, CpuTemplateOptions? options = null)
    {
        lock (_gate)
        {
            VerifyMutable();
            ArgumentException.ThrowIfNullOrWhiteSpace(name);
            ArgumentNullException.ThrowIfNull(template);
            int maximum = options?.MaxInstances ?? 1;
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximum);
            if (_names.Contains(name))
            {
                throw new ArgumentException("Duplicate program name.", nameof(name));
            }

            CpuDefinition definition = template.Pin();
            var registration = new CpuProgramRegistration<TInput, TOutput>(name, definition, template.Output);
            var binding = new CpuTemplateBinding<TInput, TOutput>(this, registration, maximum);
            try
            {
                _names.Add(name);
                _programs.Add(registration);
            }
            catch
            {
                _names.Remove(name);
                _programs.Remove(registration);
                throw;
            }

            return binding;
        }
    }

    /// <inheritdoc/>
    public void Declare(ModuleBuilder builder)
    {
        lock (_gate)
        {
            VerifyMutable();
            _state = 1;
            if (_pending != 0)
            {
                _state = 3;
                throw new InvalidOperationException("All construction scopes must be built or abandoned.");
            }
        }

        try
        {
            for (int i = 0; i < _programs.Count; i++)
            {
                _programs[i].Declare(builder, "p" + i.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }

            lock (_gate)
            {
                _state = 2;
            }
        }
        catch
        {
            lock (_gate)
            {
                _state = 3;
            }

            throw;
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
        lock (_gate)
        {
            if (_state != 0)
            {
                throw new InvalidOperationException("CPU declarations are frozen.");
            }
        }
    }

    internal void VerifyDeclared()
    {
        lock (_gate)
        {
            if (_state != 2)
            {
                throw new InvalidOperationException("Module declaration has not succeeded.");
            }
        }
    }

    internal void Finish(ICpuProgram? program)
    {
        lock (_gate)
        {
            if (program is not null)
            {
                VerifyMutable();
                _programs.Add(program);
            }

            _pending--;
        }
    }
}
