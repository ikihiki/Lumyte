using System.Diagnostics;
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Drawing2D;

/// <summary>Accounts logical image charges across reservations, cache entries and outstanding frame pins.</summary>
/// <param name="maxBytes">The positive combined charge limit, not a measurement of driver-private allocation overhead.</param>
public sealed class DrawingImageBudget2D(long maxBytes)
{
    private readonly object _gate = new();
    private long _bytes;

    /// <summary>Occurs asynchronously after storage is returned; subscribers must schedule owner work.</summary>
    public event Action? Released;

    /// <summary>Gets the combined image charge limit.</summary>
    public long MaxBytes { get; } = maxBytes > 0 ? maxBytes : throw new ArgumentOutOfRangeException(nameof(maxBytes));

    /// <summary>Gets charges still owned by producers, cache entries or frame pins.</summary>
    public long ChargedBytes
    {
        get
        {
            lock (_gate)
            {
                return _bytes;
            }
        }
    }

    /// <summary>Computes the checked logical charge of a single-level, single-layer color image.</summary>
    /// <param name="width">The positive texel width.</param>
    /// <param name="height">The positive texel height.</param>
    /// <param name="format">The color storage format.</param>
    /// <returns>Logical storage bytes, excluding backend-private allocation overhead.</returns>
    public static long EstimateBytes(uint width, uint height, TextureFormat format)
    {
        ArgumentOutOfRangeException.ThrowIfZero(width);
        ArgumentOutOfRangeException.ThrowIfZero(height);
        int bytes = format switch
        {
            TextureFormat.R8Unorm => 1,
            TextureFormat.Rg8Unorm or TextureFormat.R16Float => 2,
            TextureFormat.Rgba8Unorm or TextureFormat.Rgba8Srgb or TextureFormat.Bgra8Unorm or TextureFormat.Bgra8Srgb or TextureFormat.Rg16Float or TextureFormat.Rgb10A2Unorm => 4,
            TextureFormat.Rgba16Float => 8,
            _ => throw new ArgumentOutOfRangeException(nameof(format)),
        };
        return checked((long)width * height * bytes);
    }

    /// <summary>Reserves peak additional image storage before allocating it.</summary>
    /// <param name="bytes">The positive conservative logical image charge.</param>
    /// <returns>A transferable reservation, or null when admission would exceed the budget.</returns>
    public DrawingImageReservation2D? TryReserve(long bytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(bytes);
        lock (_gate)
        {
            if (bytes > MaxBytes - _bytes)
            {
                return null;
            }

            _bytes += bytes;
            return new(this, bytes);
        }
    }

    internal void Return(long bytes)
    {
        lock (_gate)
        {
            _bytes -= bytes;
        }

        if (Released is not null)
        {
            try
            {
                ThreadPool.QueueUserWorkItem(_ => NotifyReleased());
            }
            catch (Exception)
            {
                // Notification allocation failure must never undo completed resource accounting.
            }
        }
    }

    private void NotifyReleased()
    {
        foreach (Action subscriber in Released?.GetInvocationList() ?? [])
        {
            try
            {
                subscriber();
            }
            catch (Exception error)
            {
                Trace.TraceError("Virtual image budget notification failed: {0}", error);
            }
        }
    }
}
