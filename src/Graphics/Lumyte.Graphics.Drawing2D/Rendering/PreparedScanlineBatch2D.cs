using System.Numerics;
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Drawing2D;

// The prepared batch owns its compute scratch, inputs and argument bindings.
// Retained frames lease it exclusively until command disposal and GPU completion.
internal sealed class PreparedScanlineBatch2D : IRetainedCommandBatch2D
{
    private readonly FillMethodRenderer2D _renderer;
    private readonly RenderPreparationContext2D _context;
    private readonly IDisposable _lease;

    private PreparedScanlineBatch2D(RenderPreparationContext2D context)
    {
        _context = context;
        _lease = context.RetainResources();
        try
        {
            _renderer = new(context.Device, context.Target, FillMethod2D.GpuScanline, retainScanline: false, retainCpuPreparation: false);
        }
        catch
        {
            _lease.Dispose();
            throw;
        }
    }

    public long EstimatedBytes => _renderer.ScratchBytes + _renderer.ProgressiveResidentBytes + _renderer.ProgressiveCpuBytes;

    public void Record(IGraphicsCommandBuffer commands, IGraphicsTextureView target)
    {
        _context.ValidateResources();
        _renderer.RecordScanlines(commands, target);
    }

    public void RecordRetained(IGraphicsCommandBuffer commands, IGraphicsTextureView target, bool resident)
        => Record(commands, target);

    public void DeclareResources(IDrawingResourceDeclarations2D resources)
    {
        // Solid fills have no externally sampled images or samplers.
    }

    public void Dispose()
    {
        _renderer.Dispose();
        _lease.Dispose();
    }

    internal static bool Supports(DeviceCaps caps, DrawingTargetInfo2D target)
        => target.Description is { Width: <= 2048, Height: <= 2048 }
            && !target.RetainVectorClips && caps.MaxComputeInvocationsPerWorkgroup >= 128
            && caps.MaxComputeWorkgroupSizeX >= 128 && caps.MaxComputeWorkgroupsPerDimension >= 65535
            && caps.MaxComputeSharedMemoryBytes >= 16 * 1024
            && caps.MaxStorageBuffersPerStage >= 4
            && Math.Min(caps.MaxBufferSize, caps.MaxStorageBufferBindingSize) >= 2048 * 2048 * sizeof(uint);

    internal static bool Supports(RenderPreparationContext2D context, FillPathCommand2D fill)
    {
        if (!fill.State.PathAntialias || fill.Paint.Root is not SolidPaintNode2D)
        {
            return false;
        }

        return SupportsClip(context, fill.State.Clip);
    }

    internal static bool SupportsClip(RenderPreparationContext2D context, ClipStack2D clip)
    {
        NormalizedClip2D normalized = context.Clips.Get(clip, Matrix3x2.Identity, clip.Elements);
        return normalized.Kind is NormalizedClipKind2D.None or NormalizedClipKind2D.Analytic
            || (normalized.Kind == NormalizedClipKind2D.Scissor && normalized.Samples != Vector4.Zero);
    }

    internal static async ValueTask<IPreparedCommandBatch2D> PrepareAsync(RenderPreparationContext2D context, DrawingCommand2D[] commands, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        PreparedScanlineBatch2D? batch = null;
        try
        {
            batch = new(context);
            await batch._renderer.PrepareSceneAsync(new DrawList2D(commands)).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            context.ScanlineBatches++;
            return batch;
        }
        catch (NotSupportedException)
        {
            batch?.Dispose();
            return await PreparedRecordBatch2D.PrepareAsync<DrawingCommand2D>(context, commands, token).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            if (batch is not null)
            {
                context.CleanupAfterFailure(batch, error);
            }

            throw;
        }
    }
}
