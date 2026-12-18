using System.Numerics;
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Maps;

/// <summary>Tracks overlapping presentation reads in capture order.</summary>
public sealed partial class MapTileViewport
{
    private readonly Queue<MapTileFrameLease> _reads = new();

    /// <summary>Advances on the map owner and borrows a stable frame for asynchronous presentation.</summary>
    /// <param name="offset">Logical placement origin.</param>
    /// <param name="scale">Pixels per logical unit.</param>
    /// <param name="format">Sampleable image format.</param>
    /// <returns>A caller-owned frame. Finish all reads before disposing this viewport.</returns>
    public MapTileFrameLease AcquireFrame(Vector2 offset, float scale, TextureFormat format)
        => AcquireFrame(offset, new Vector2(scale), format);

    /// <summary>Captures placements for independent horizontal and vertical pixel scales.</summary>
    /// <param name="offset">Logical placement origin.</param>
    /// <param name="scale">Positive scales in target pixels per logical unit.</param>
    /// <param name="format">Sampleable image format.</param>
    /// <returns>A caller-owned frame. Only the placements are stretched, tile content remains square.</returns>
    public MapTileFrameLease AcquireFrame(Vector2 offset, Vector2 scale, TextureFormat format)
    {
        if (!(scale.X > 0 && scale.Y > 0 && float.IsFinite(scale.Y / scale.X) && float.IsFinite(scale.X)))
        {
            throw new ArgumentOutOfRangeException(nameof(scale));
        }

        lock (_reads)
        {
            var read = new MapTileFrameLease(this, AdvanceCore(offset, scale.X, format), scale.Y / scale.X);
            while (_retired.TryDequeue(out IDisposable? image))
            {
                (read.Retirements ??= []).Add(image);
            }

            _reads.Enqueue(read);
            return read;
        }
    }

    internal void EndRead(MapTileFrameLease read, bool replaced)
    {
        lock (_reads)
        {
            if (!read.Returned)
            {
                read.Returned = true;
                read.Replaced = replaced;
            }

            while (_reads.TryPeek(out MapTileFrameLease? first) && first.Returned)
            {
                if (first.Replaced && first.Retirements is { } pending)
                {
                    while (pending.Count != 0)
                    {
                        pending[^1].Dispose();
                        pending.RemoveAt(pending.Count - 1);
                    }
                }

                _reads.Dequeue();
                if (first.Retirements is not { } images)
                {
                    continue;
                }

                if (!first.Replaced && _reads.TryPeek(out MapTileFrameLease? next))
                {
                    (next.Retirements ??= []).AddRange(images);
                }
                else if (!first.Replaced)
                {
                    foreach (IDisposable image in images)
                    {
                        _retired.Enqueue(image);
                    }
                }

                first.Retirements = null;
            }
        }
    }

    private void EnsureNoBorrow()
    {
        lock (_reads)
        {
            if (_reads.Count != 0)
            {
                throw new InvalidOperationException("Finish all acquired frames before manual advancement, retirement or disposal.");
            }
        }
    }
}
