namespace Lumyte.Pipelines.Execution;

/// <summary>Immutable analyzed CPU metadata. Disposal closes new admissions, not existing pins.</summary>
/// <typeparam name="TInput">The input type.</typeparam>
/// <typeparam name="TOutput">The output type.</typeparam>
public sealed class CpuPipelineTemplate<TInput, TOutput> : IDisposable
{
    private readonly object _gate = new();
    private readonly int _stageCount;
    private CpuDefinition? _definition;

    internal CpuPipelineTemplate(string name, CpuDefinition definition, int output)
    {
        Name = name;
        _definition = definition;
        _stageCount = definition.Factories.Length;
        DispatchStageCount = definition.DispatchMetadata.Stages.Length;
        Output = output;
        SubPipelines = definition.Groups;
    }

    /// <summary>Gets the diagnostic name.</summary>
    public string Name { get; }

    /// <summary>Gets the stage count, including input and controls.</summary>
    public int StageCount => _stageCount;

    /// <summary>Gets physical parent-plan stages after outermost SingleCommand groups collapse; logical group identities remain unchanged.</summary>
    public int DispatchStageCount { get; }

    /// <summary>Gets immutable structural groups retained by this template.</summary>
    public IReadOnlyList<CpuSubPipelineInfo> SubPipelines { get; }

    internal int Output { get; }

    /// <summary>Closes new Invoke and RegisterTemplate calls; existing definition pins remain valid.</summary>
    public void Dispose()
    {
        lock (_gate)
        {
            _definition = null;
        }
    }

    internal CpuDefinition Pin()
    {
        lock (_gate)
        {
            return _definition ?? throw new ObjectDisposedException(Name);
        }
    }
}
