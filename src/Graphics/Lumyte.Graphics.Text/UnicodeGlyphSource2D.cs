namespace Lumyte.Graphics.Text;

/// <summary>Owns a font snapshot capable of resolving complete contiguous Unicode ranges.</summary>
/// <remarks>Implementations must support background calls without borrowing a disposed shaping engine.</remarks>
public abstract class UnicodeGlyphSource2D
{
    private static long _nextCacheId;

    internal ulong CacheId { get; } = CreateCacheId();

    /// <summary>Loads canonical isolated glyph shapes for every scalar in a contiguous range.</summary>
    /// <param name="firstScalar">The first Unicode scalar value.</param>
    /// <param name="count">The positive number of scalar slots, including unsupported slots.</param>
    /// <returns>An immutable snapshot of exactly count entries; null means path-only or unsupported.</returns>
    public abstract IReadOnlyList<GlyphShape2D?> LoadRange(int firstScalar, int count);

    private static ulong CreateCacheId()
    {
        while (true)
        {
            long previous = Volatile.Read(ref _nextCacheId);
            if (previous == long.MaxValue)
            {
                throw new InvalidOperationException("Unicode outline source identities are exhausted.");
            }

            if (Interlocked.CompareExchange(ref _nextCacheId, previous + 1, previous) == previous)
            {
                return (ulong)(previous + 1);
            }
        }
    }
}
