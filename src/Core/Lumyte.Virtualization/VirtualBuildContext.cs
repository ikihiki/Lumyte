namespace Lumyte.Virtualization;

/// <summary>Provides reservation growth and a cancellation-aware asynchronous checkpoint.</summary>
public sealed class VirtualBuildContext
{
    private readonly Func<long, bool> _reserve;
    private long _reservation;

    internal VirtualBuildContext(long reservation, Func<long, bool> reserve)
    {
        _reservation = reservation;
        _reserve = reserve;
    }

    /// <summary>Gets the peak CPU storage reserved for this build.</summary>
    public long ReservationBytes => Interlocked.Read(ref _reservation);

    /// <summary>Attempts to reserve additional storage before allocating it.</summary>
    /// <param name="bytes">The positive additional byte count.</param>
    /// <returns>Whether the reservation was granted.</returns>
    public bool TryReserveAdditional(long bytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(bytes);
        if (!_reserve(bytes))
        {
            return false;
        }

        Interlocked.Add(ref _reservation, bytes);
        return true;
    }

    /// <summary>Ensures the producer has reserved the requested total before allocating.</summary>
    /// <param name="bytes">The total positive CPU reservation, including any previous reservation.</param>
    /// <remarks>
    /// If growth is denied, let the exception propagate from the producer. The viewport then reports
    /// <see cref="VirtualItemState.BudgetLimited"/> and retries only when it can admit the larger request.
    /// Use <see cref="TryReserveAdditional"/> instead when a smaller result is possible.
    /// </remarks>
    public void EnsureReservation(long bytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(bytes);
        long additional = bytes - ReservationBytes;
        if (additional > 0 && !TryReserveAdditional(additional))
        {
            throw new ReservationDeniedException(bytes);
        }
    }

    /// <summary>Yields between bounded CPU operations and observes cancellation.</summary>
    /// <param name="cancellationToken">The build cancellation token.</param>
    /// <returns>The checkpoint completion.</returns>
    public async ValueTask CheckpointAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await Task.Yield();
        cancellationToken.ThrowIfCancellationRequested();
    }

    internal sealed class ReservationDeniedException(long bytes) : Exception
    {
        internal long Bytes { get; } = bytes;
    }
}
