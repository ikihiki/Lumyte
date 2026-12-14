using System.Collections;
using System.Numerics;

namespace Lumyte.Graphics.Drawing2D;

// A placement plan references immutable ranges. It never flattens payload arrays.
internal sealed class DrawingContentProjection2D : IReadOnlyList<DrawingCommand2D>
{
    private readonly List<Run> _runs = [];

    internal DrawingContentProjection2D(DrawList2D source)
    {
        Add(source, Matrix3x2.Identity, Matrix3x2.Identity, Matrix3x2.Identity, ClipStack2D.Empty, null);
    }

    public int Count { get; private set; }

    public DrawingCommand2D this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
            int lower = 0, upper = _runs.Count - 1;
            while (lower < upper)
            {
                int middle = (lower + upper) / 2;
                if (index >= _runs[middle].Offset + _runs[middle].Count)
                {
                    lower = middle + 1;
                }
                else
                {
                    upper = middle;
                }
            }

            Run run = _runs[lower];
            return run.Place(index - run.Offset).Resolve();
        }
    }

    public IEnumerator<DrawingCommand2D> GetEnumerator()
    {
        foreach (DrawingCommandPlacement2D placement in Placements())
        {
            yield return placement.Resolve();
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    internal IEnumerable<DrawingCommandPlacement2D> Placements()
    {
        foreach (Run run in _runs)
        {
            for (int index = 0; index < run.Count; index++)
            {
                yield return run.Place(index);
            }
        }
    }

    private static ClipStack2D Merge(ClipStack2D inherited, ClipStack2D local, Matrix3x2 transform)
    {
        if (local.Elements.Count == 0)
        {
            return inherited;
        }

        if (inherited.Elements.Count == 0 && transform == Matrix3x2.Identity)
        {
            return local;
        }

        return new(Elements(inherited, local, transform));

        static IEnumerable<ClipElement2D> Elements(ClipStack2D outer, ClipStack2D inner, Matrix3x2 matrix)
        {
            for (int i = 0; i < outer.Elements.Count; i++)
            {
                yield return outer.Elements[i];
            }

            for (int i = 0; i < inner.Elements.Count; i++)
            {
                ClipElement2D element = inner.Elements[i];
                yield return element with { Transform = element.Transform * matrix };
            }
        }
    }

    private void Add(DrawList2D source, Matrix3x2 world, Matrix3x2 placement, Matrix3x2 parent, ClipStack2D inherited, PrecomputedDrawingContent2D? prepared)
    {
        IReadOnlyList<DrawingCommand2D> commands = source.DirectCommands;
        int first = 0;
        for (int index = 0; index <= commands.Count; index++)
        {
            if (index < commands.Count && commands[index] is not ContentReferenceCommand2D)
            {
                continue;
            }

            if (index > first)
            {
                _runs.Add(new(source, first, index - first, Count, world, placement, parent, inherited, prepared));
                Count = checked(Count + index - first);
            }

            if (index < commands.Count)
            {
                var reference = (ContentReferenceCommand2D)commands[index];
                Matrix3x2 outside = reference.State.Transform * world;
                ClipStack2D clip = Merge(inherited, reference.State.Clip, world);
                for (int i = 0; i < reference.Instances.Count; i++)
                {
                    ContentReferenceCommand2D.Instance instance = reference.Instances[i];
                    Matrix3x2 combined = instance.Transform * outside;
                    ModelValidation2D.Matrix(combined, nameof(source));
                    Add(instance.Content, combined, instance.Transform, outside, clip, instance.Prepared ?? prepared);
                }
            }

            first = index + 1;
        }
    }

    private sealed class Run(DrawList2D source, int first, int count, int offset, Matrix3x2 world, Matrix3x2 placement, Matrix3x2 parent, ClipStack2D inherited, PrecomputedDrawingContent2D? prepared)
    {
        private DrawingState2D? _firstProjected;
        private Dictionary<DrawingState2D, DrawingState2D>? _otherStates;

        internal int Count => count;

        internal int Offset => offset;

        internal DrawingCommandPlacement2D Place(int index)
        {
            DrawingCommand2D command = source.DirectCommands[first + index];
            DrawingState2D state = command.State;
            if (count == 1 || ReferenceEquals(state, source.DirectCommands[first].State))
            {
                // Most glyph runs share one state. Concurrent readers must observe the same snapshot.
                DrawingState2D? projected = Volatile.Read(ref _firstProjected);
                if (projected is null)
                {
                    projected = Project(state);
                    projected = Interlocked.CompareExchange(ref _firstProjected, projected, null) ?? projected;
                }

                return new(command, projected, placement, parent);
            }

            Dictionary<DrawingState2D, DrawingState2D> others = LazyInitializer.EnsureInitialized(ref _otherStates, static () => new Dictionary<DrawingState2D, DrawingState2D>(ReferenceEqualityComparer.Instance));
            lock (others)
            {
                if (!others.TryGetValue(state, out DrawingState2D? projected))
                {
                    projected = Project(state);
                    others.Add(state, projected);
                }

                return new(command, projected, placement, parent);
            }
        }

        private DrawingState2D Project(DrawingState2D state)
        {
            Matrix3x2 transform = state.Transform * world;
            ModelValidation2D.Matrix(transform, nameof(source));
            return world == Matrix3x2.Identity && inherited.Elements.Count == 0 && prepared is null
                ? state
                : state with { Transform = transform, Clip = Merge(inherited, state.Clip, world), Precomputation = prepared ?? state.Precomputation, PreparationTransform = state.PreparationTransform * world };
        }
    }
}
