using System.Collections;
using Lumyte.Core.Time;
using static Lumyte.Animation.ComposeAnimation;

namespace Lumyte.Animation.Tests;

/// <summary>Checks source graph snapshots preserve sharing and reject cycles.</summary>
public sealed partial class SourceCompilationTests
{
    private static Duration Ticks(long value) => Duration.FromTicks(value);

    private sealed class CountingList<T>(T[] values) : IReadOnlyList<T>
    {
        /// <summary>Gets the number of key snapshot enumerations.</summary>
        public int EnumerationCount { get; private set; }

        /// <inheritdoc />
        public int Count => values.Length;

        /// <inheritdoc />
        public T this[int index] => values[index];

        /// <inheritdoc />
        public IEnumerator<T> GetEnumerator()
        {
            EnumerationCount++;
            return ((IEnumerable<T>)values).GetEnumerator();
        }

        /// <inheritdoc />
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private sealed class EqualCurve : Definitions.Curve<float>
    {
        /// <inheritdoc />
        public override bool Equals(object? obj) => obj is EqualCurve;

        /// <inheritdoc />
        public override int GetHashCode() => 0;
    }
}
