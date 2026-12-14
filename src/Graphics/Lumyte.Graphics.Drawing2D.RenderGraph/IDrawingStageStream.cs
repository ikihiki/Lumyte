using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

/// <summary>Declares one finite staging and device-local transfer pair.</summary>
internal interface IDrawingStageStream
{
    /// <summary>Gets the static Upload resource index.</summary>
    int Upload { get; }

    /// <summary>Gets the static device-local resource index.</summary>
    int Data { get; }

    /// <summary>Resolves the exact predeclared device-local opaque reference.</summary>
    /// <param name="context">The fixed-reference CPU scope.</param>
    /// <param name="run">The invocation-local logical resources.</param>
    void Resolve(GraphicsCpuStageContext context, DrawingStageRun run);

    /// <summary>Creates the static reference requirement for the consuming payload schema.</summary>
    /// <typeparam name="T">The payload type.</typeparam>
    /// <param name="field">The exact resource field.</param>
    /// <returns>The immutable reference declaration.</returns>
    GraphicsReferenceRequirement Reference<T>(GraphicsResourceField field);

    /// <summary>Packs values into the declared Upload storage through common tracked writes.</summary>
    /// <param name="context">The CPU upload scope.</param>
    /// <param name="run">The invocation-local resources and resolved references.</param>
    /// <param name="token">Cancellation drained before returning.</param>
    /// <returns>The completed packing operation.</returns>
    ValueTask PackAsync(GraphicsCpuStageContext context, DrawingStageRun run, CancellationToken token);

    /// <summary>Records one copy into the device-local allocation.</summary>
    /// <param name="context">The declared transfer scope.</param>
    /// <param name="run">The invocation-local logical resources.</param>
    void Copy(GraphicsRecordingStageContext context, DrawingStageRun run);
}
