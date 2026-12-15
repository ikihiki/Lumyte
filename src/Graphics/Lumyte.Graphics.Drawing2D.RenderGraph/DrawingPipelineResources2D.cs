using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

/// <summary>Owns explicitly supplied native drawing shaders, independently of reusable symbolic definitions.</summary>
public sealed class DrawingPipelineResources2D : IDisposable
{
    private readonly DrawingResourceState2D _state;

    /// <summary>Initializes a new instance of the <see cref="DrawingPipelineResources2D"/> class.</summary>
    /// <param name="device">The native device borrowed through consumer retirement.</param>
    public DrawingPipelineResources2D(IGraphicDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);
        _state = new(device);
    }

    internal IGraphicsPipeline RootPipeline => _state.Resources.Pipeline;

    /// <summary>Closes host ownership; admitted live preparations retain native resources through retirement.</summary>
    public void Dispose() => _state.Dispose();

    internal IGraphicsPipeline CompositePipeline(IReadOnlyList<DrawingInstruction> instructions) => DrawingShaders2D.IsCompactComposite(instructions) ? Pipeline(14) : RootPipeline;

    internal void ValidateDevice(IGraphicDevice device) => _state.ValidateDevice(device);

    internal IDisposable Retain(IGraphicDevice device)
    {
        _state.ValidateDevice(device);
        return _state.Retain();
    }

    internal IGraphicsPipeline Pipeline(int mode) => (_state.Records() ?? throw new InvalidOperationException("Builtin drawing shaders are unavailable.")).GetPipeline(mode);
}
