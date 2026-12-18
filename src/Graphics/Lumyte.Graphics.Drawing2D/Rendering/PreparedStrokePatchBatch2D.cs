using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Drawing2D;

// The atlas is shared across runs in one recording, never across independent
// frames. Deliberately omit IRetainedCommandBatch2D so a single cached run
// cannot take the atlas into a different in-flight frame.
internal sealed class PreparedStrokePatchBatch2D : IPreparedCommandBatch2D, IRetainedMemory2D
{
    private readonly RenderPreparationContext2D _context;
    private readonly IDisposable _lease;
    private readonly StrokeMethodRenderer2D _renderer;
    private bool _released;

    private PreparedStrokePatchBatch2D(RenderPreparationContext2D context)
    {
        _context = context;
        _lease = context.RetainResources();
        try
        {
            context.PatchResources ??= new(context.Device, context.Target, StrokeRenderingMethod2D.GpuPatches, retainGeometry: false);
            _renderer = new(context.Device, context.Target, StrokeRenderingMethod2D.GpuPatches, retainGeometry: false, shared: context.PatchResources);
            context.PatchBatches++;
        }
        catch
        {
            if (context.PatchBatches == 0)
            {
                context.PatchResources?.Dispose();
                context.PatchResources = null;
            }

            _lease.Dispose();
            throw;
        }
    }

    public void AccountMemory(Dictionary<object, long> owners)
    {
        StrokeMethodRenderer2D shared = _context.PatchResources!;
        owners.TryAdd(shared, shared.ResidentBytes + shared.PreparedCpuBytes);
        owners.TryAdd(this, _renderer.ResidentBytes + _renderer.PreparedCpuBytes);
    }

    public void Record(IGraphicsCommandBuffer commands, IGraphicsTextureView target)
    {
        _context.ValidateResources();
        _renderer.RecordPatches(commands, target);
    }

    public void DeclareResources(IDrawingResourceDeclarations2D resources)
    {
        // Only private geometry, masks and solid colors are used.
    }

    public void Dispose()
    {
        if (!_released)
        {
            _renderer.Dispose();
            if (_context.PatchBatches == 1)
            {
                _context.PatchResources!.Dispose();
                _context.PatchResources = null;
            }

            _context.PatchBatches--;
            _released = true;
        }

        _lease.Dispose();
    }

    internal static bool Supports(RenderPreparationContext2D context)
        => context.Tiling is null && !context.Target.RetainVectorClips
            && context.Target.Description is { Width: <= 2048, Height: <= 2048 }
            && context.Device.Caps is { MaxTextureDimension2D: >= 8192, MaxStorageBuffersPerStage: >= 2, MaxSampledTexturesPerStage: > 0, MaxSamplersPerStage: > 0 };

    internal static async ValueTask<IPreparedCommandBatch2D> PrepareAsync(RenderPreparationContext2D context, DrawingCommand2D[] commands, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        PreparedStrokePatchBatch2D? batch = null;
        try
        {
            batch = new(context);
            await batch._renderer.PrepareAsync(new DrawList2D(commands), token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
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
