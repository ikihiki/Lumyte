using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Pipelines;

/// <summary>Retains borrowed concrete imports for exactly one admission with their declared initial states.</summary>
public sealed class GraphicsBoundPipelineTemplate : IDisposable
{
    private readonly IGraphicDevice _device;
    private Func<GraphicsPipelineBuilder, GraphicsOutputSelection, GraphicsPipelineTemplateInstance>? _admit;
    private Action? _release;

    internal GraphicsBoundPipelineTemplate(IGraphicDevice device, Func<GraphicsPipelineBuilder, GraphicsOutputSelection, GraphicsPipelineTemplateInstance> admit, Action release)
    {
        _device = device;
        _admit = admit;
        _release = release;
    }

    /// <summary>Closes admission and releases retained references, never disposing borrowed native imports.</summary>
    public void Dispose()
    {
        Interlocked.Exchange(ref _admit, null);
        Interlocked.Exchange(ref _release, null)?.Invoke();
    }

    internal GraphicsPipelineTemplateInstance Admit(GraphicsPipelineBuilder builder, GraphicsOutputSelection outputs)
    {
        if (!ReferenceEquals(builder.Device, _device))
        {
            throw new ArgumentException("Bound template requires its authoring device.", nameof(builder));
        }

        Func<GraphicsPipelineBuilder, GraphicsOutputSelection, GraphicsPipelineTemplateInstance> admit = Interlocked.Exchange(ref _admit, null) ?? throw new InvalidOperationException("Bound template is closed or already admitted; reauthor with current native states.");
        try
        {
            return admit(builder, outputs);
        }
        finally
        {
            Interlocked.Exchange(ref _release, null)?.Invoke();
        }
    }
}
