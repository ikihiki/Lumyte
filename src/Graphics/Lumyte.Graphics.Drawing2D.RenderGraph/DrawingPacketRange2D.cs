using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

internal abstract class DrawingPacketRange2D : IDisposable
{
    internal static readonly BarrierScope Read = new(PipelineStage.VertexShader | PipelineStage.FragmentShader | PipelineStage.ComputeShader, ResourceAccess.ShaderRead);
    internal static readonly BarrierScope CopyRead = new(PipelineStage.Copy, ResourceAccess.CopyRead);
    internal static readonly BarrierScope CopyWrite = new(PipelineStage.Copy, ResourceAccess.CopyWrite);
    internal static readonly BarrierScope HostWrite = new(PipelineStage.Host, ResourceAccess.HostWrite);

    internal bool Resident { get; set; }

    internal bool Recorded { get; set; }

    public abstract void Dispose();

    internal abstract ValueTask UploadAsync(CancellationToken token);

    internal virtual void EndUpload()
    {
    }

    internal abstract void Declare(GraphicsPipelineBuilder builder, GraphicsPipelinePass pass, bool copy, HashSet<object> declared);

    internal abstract void Copy(IGraphicsCommandBuffer commands);

    internal abstract void Complete();
}
