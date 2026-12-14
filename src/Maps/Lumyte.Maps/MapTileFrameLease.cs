using System.Buffers;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;

namespace Lumyte.Maps;

/// <summary>Keeps a frame's image placements and textures valid across later viewport updates.</summary>
/// <remarks>Complete after the last GPU read and replacement of the previous bindings. Dispose
/// an unsubmitted frame to leave any pending retirements for the next completed frame.</remarks>
public sealed class MapTileFrameLease : IDisposable
{
    private readonly MapTileViewport _owner;
    private readonly DrawingImagePlacement2D[]? _buffer;
    private MapTileFrame? _frame;

    internal MapTileFrameLease(MapTileViewport owner, MapTileFrame source, float verticalFactor)
    {
        _owner = owner;
        if (source.Images.IsEmpty)
        {
            _frame = source;
        }
        else
        {
            _buffer = ArrayPool<DrawingImagePlacement2D>.Shared.Rent(source.Images.Length);
            source.Images.Span.CopyTo(_buffer);
            if (verticalFactor != 1)
            {
                for (int index = 0; index < source.Images.Length; index++)
                {
                    DrawingImagePlacement2D placement = _buffer[index];
                    _buffer[index] = placement with { Destination = Scale(placement.Destination), Clip = Scale(placement.Clip) };
                }
            }

            _frame = source.WithImages(_buffer.AsMemory(0, source.Images.Length));
        }

        Rect2D Scale(Rect2D bounds) => bounds with { Y = bounds.Y * verticalFactor, Height = bounds.Height * verticalFactor };
    }

    /// <summary>Gets the placement snapshot until this borrow ends.</summary>
    public MapTileFrame Frame => _frame ?? throw new ObjectDisposedException(nameof(MapTileFrameLease));

    internal List<IGraphicsTexture>? Retirements { get; set; }

    internal bool Returned { get; set; }

    internal bool Replaced { get; set; }

    /// <summary>Ends a successful read after the binding and GPU completion boundaries.</summary>
    public void Complete() => Return(true);

    /// <summary>Abandons a frame before submission. Submitted frames must first drain all reads.</summary>
    public void Dispose() => Return(false);

    private void Return(bool replaced)
    {
        if (Interlocked.Exchange(ref _frame, null) is null)
        {
            return;
        }

        if (_buffer is not null)
        {
            ArrayPool<DrawingImagePlacement2D>.Shared.Return(_buffer, clearArray: true);
        }

        _owner.EndRead(this, replaced);
    }
}
