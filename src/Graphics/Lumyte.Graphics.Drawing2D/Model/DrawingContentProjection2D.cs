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
        => local.Elements.Count == 0 ? inherited : new(inherited.Elements.Concat(local.Elements.Select(element => element with { Transform = element.Transform * transform })));

    private void Add(DrawList2D source, Matrix3x2 world, Matrix3x2 placement, Matrix3x2 parent, ClipStack2D inherited, PrecomputedDrawingContent2D? prepared)
    {
        int first = 0;
        for (int index = 0; index <= source.DirectCommands.Count; index++)
        {
            if (index < source.DirectCommands.Count && source.DirectCommands[index] is not ContentReferenceCommand2D)
            {
                continue;
            }

            if (index > first)
            {
                _runs.Add(new(source, first, index - first, Count, world, placement, parent, inherited, prepared));
                Count = checked(Count + index - first);
            }

            if (index < source.DirectCommands.Count)
            {
                var reference = (ContentReferenceCommand2D)source.DirectCommands[index];
                Matrix3x2 outside = reference.State.Transform * world;
                ClipStack2D clip = Merge(inherited, reference.State.Clip, world);
                foreach (ContentReferenceCommand2D.Instance instance in reference.Instances)
                {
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
        private readonly Dictionary<DrawingState2D, DrawingState2D> _states = new(ReferenceEqualityComparer.Instance);

        internal int Count => count;

        internal int Offset => offset;

        internal DrawingCommandPlacement2D Place(int index)
        {
            DrawingCommand2D command = source.DirectCommands[first + index];
            DrawingState2D state;
            lock (_states)
            {
                if (!_states.TryGetValue(command.State, out DrawingState2D? cached))
                {
                    Matrix3x2 transform = command.State.Transform * world;
                    ModelValidation2D.Matrix(transform, nameof(source));
                    cached = world == Matrix3x2.Identity && inherited.Elements.Count == 0 && prepared is null
                        ? command.State
                        : command.State with { Transform = transform, Clip = Merge(inherited, command.State.Clip, world), Precomputation = prepared ?? command.State.Precomputation, PreparationTransform = command.State.PreparationTransform * world };
                    _states.Add(command.State, cached);
                }

                state = cached;
            }

            return new(command, state, placement, parent);
        }
    }
}
