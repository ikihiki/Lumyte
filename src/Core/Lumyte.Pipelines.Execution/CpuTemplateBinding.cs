namespace Lumyte.Pipelines.Execution;

/// <summary>A fixed runtime registration with bounded fresh one-shot instances.</summary>
/// <typeparam name="TInput">The input type.</typeparam>
/// <typeparam name="TOutput">The output type.</typeparam>
public sealed class CpuTemplateBinding<TInput, TOutput> : IDisposable
{
    private readonly object _gate = new();
    private readonly CpuPipelineModule _module;
    private readonly CpuProgramRegistration<TInput, TOutput> _registration;
    private int _instances;
    private bool _closed;

    internal CpuTemplateBinding(CpuPipelineModule module, CpuProgramRegistration<TInput, TOutput> registration, int maxInstances)
    {
        _module = module;
        _registration = registration;
        Name = registration.Name;
        MaxInstances = maxInstances;
    }

    /// <summary>Gets the diagnostic registration name.</summary>
    public string Name { get; }

    /// <summary>Gets the snapshotted capacity.</summary>
    public int MaxInstances { get; }

    /// <summary>Reserves capacity and creates fresh state after all module declarations succeed.</summary>
    /// <returns>A one-shot instance. Creation does not imply root admission.</returns>
    public CompiledCpuPipeline<TInput, TOutput> CreateInstance()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_closed, this);
            _module.VerifyDeclared();
            if (_instances == MaxInstances)
            {
                throw new InvalidOperationException("Template instance capacity exhausted.");
            }

            _instances++;
            try
            {
                return _registration.Create(Release);
            }
            catch
            {
                _instances--;
                throw;
            }
        }
    }

    /// <summary>Closes creation without invalidating existing instances or unregistering endpoints.</summary>
    public void Dispose()
    {
        lock (_gate)
        {
            _closed = true;
        }
    }

    private void Release()
    {
        lock (_gate)
        {
            _instances--;
        }
    }
}
