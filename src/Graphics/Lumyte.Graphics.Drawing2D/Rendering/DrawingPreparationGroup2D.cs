using System.Numerics;
using Lumyte.Mathematics.Colors;

namespace Lumyte.Graphics.Drawing2D;

// A group is a logical publication slot. Its requested view can change while an older job finishes.
internal sealed class DrawingPreparationGroup2D
{
    private static readonly PaintGraph2D _identityPaint = PaintGraph2D.Solid(new SRgba<float>(0, 0, 0, 0));

    internal DrawingPreparationGroup2D(Identity key, DrawingCommand2D[] commands)
    {
        Key = key;
        Commands = commands;
        Drawing = new(commands);
        DrawingCommand2D first = commands[0];
        Placement = first.State.PreparationGroup is not null ? first.State.PreparationTransform
            : first is ContentReferenceCommand2D reference && reference.Instances.Count != 0
                ? reference.Instances[0].Transform * first.State.Transform : first.State.Transform;
        CanReproject = Projectable(Drawing);
    }

    internal Identity Key { get; }

    internal DrawingCommand2D[] Commands { get; }

    internal DrawList2D Drawing { get; }

    internal Matrix3x2 Placement { get; }

    internal bool CanReproject { get; }

    internal bool Deferred => Commands.All(command => command is ContentReferenceCommand2D { Instances.Count: 0 });

    internal Matrix3x2 ContentPlacement => Commands[0] is ContentReferenceCommand2D { Instances.Count: 1 } reference
        ? reference.Instances[0].Transform * reference.State.Transform : Placement;

    internal static IReadOnlyList<DrawingPreparationGroup2D> Capture(DrawList2D drawing)
    {
        var result = new List<DrawingPreparationGroup2D>();
        var pending = new List<DrawingCommand2D>();
        var occurrences = new Dictionary<Identity, int>();
        object? hint = null;
        foreach (DrawingCommand2D command in drawing.DirectCommands)
        {
            object? next = command.State.PreparationGroup;
            if (pending.Count != 0 && (!Equals(hint, next) || (next is null && (command is ContentReferenceCommand2D || pending.Count >= 64))))
            {
                Flush();
            }

            hint = next;
            pending.Add(command);
            if (hint is null && command is ContentReferenceCommand2D)
            {
                Flush();
            }
        }

        Flush();
        return result;

        void Flush()
        {
            if (pending.Count == 0)
            {
                return;
            }

            DrawingCommand2D[] commands = pending.ToArray();
            var identity = new Identity(hint, commands, 0);
            occurrences.TryGetValue(identity, out int occurrence);
            occurrences[identity] = occurrence + 1;
            result.Add(new(new(hint, commands, occurrence), commands));
            pending.Clear();
        }
    }

    internal bool SharesContent(DrawingPreparationGroup2D other)
        => Commands.Length == 1 && other.Commands.Length == 1
            && Commands[0] is ContentReferenceCommand2D { Instances.Count: 1 } a
            && other.Commands[0] is ContentReferenceCommand2D { Instances.Count: 1 } b
            && ReferenceEquals(a.Instances[0].Content, b.Instances[0].Content);

    internal bool Matches(DrawingPreparationGroup2D other)
    {
        if (ReferenceEquals(this, other))
        {
            return true;
        }

        if (Placement != other.Placement || Commands.Length != other.Commands.Length)
        {
            return false;
        }

        for (int index = 0; index < Commands.Length; index++)
        {
            DrawingCommand2D a = Commands[index], b = other.Commands[index];
            if (!StateEquals(a.State, b.State))
            {
                return false;
            }

            if (a is ContentReferenceCommand2D ar && b is ContentReferenceCommand2D br)
            {
                if (ar.Instances.Count != br.Instances.Count)
                {
                    return false;
                }

                for (int item = 0; item < ar.Instances.Count; item++)
                {
                    ContentReferenceCommand2D.Instance ai = ar.Instances[item], bi = br.Instances[item];
                    if (!ReferenceEquals(ai.Content, bi.Content) || !ReferenceEquals(ai.Prepared, bi.Prepared) || ai.Transform != bi.Transform)
                    {
                        return false;
                    }
                }
            }
            else if (!Equals(Normalize(a), Normalize(b)))
            {
                return false;
            }
        }

        return true;
    }

    internal bool MatchesVisual(DrawingPreparationGroup2D other)
    {
        if (Matches(other))
        {
            return true;
        }

        if (Deferred || other.Deferred || Placement != other.Placement)
        {
            return false;
        }

        // CPU source caches may re-record equivalent paths or replace a direct
        // command with a prepared-content reference. Compare the actual drawing,
        // rather than treating optimization metadata as a content revision.
        IReadOnlyList<DrawingCommand2D> left = Drawing.Commands, right = other.Drawing.Commands;
        if (left.Count != right.Count)
        {
            return false;
        }

        using IEnumerator<DrawingCommand2D> a = left.GetEnumerator();
        using IEnumerator<DrawingCommand2D> b = right.GetEnumerator();
        while (a.MoveNext() && b.MoveNext())
        {
            if (!StateEquals(a.Current.State, b.Current.State, false))
            {
                return false;
            }

            bool equal = (a.Current, b.Current) switch
            {
                (FillPathCommand2D x, FillPathCommand2D y) => x.Rule == y.Rule && SamePaint(x.Paint, y.Paint)
                    && (ReferenceEquals(x.Path, y.Path) || x.Path.Segments.SequenceEqual(y.Path.Segments)),
                (StrokePathCommand2D x, StrokePathCommand2D y) => Equals(x.Style, y.Style) && SamePaint(x.Paint, y.Paint)
                    && (ReferenceEquals(x.Path, y.Path) || x.Path.Segments.SequenceEqual(y.Path.Segments)),
                _ => Equals(Normalize(a.Current), Normalize(b.Current)),
            };
            if (!equal)
            {
                return false;
            }
        }

        return true;
    }

    private static bool SamePaint(PaintGraph2D a, PaintGraph2D b)
        => ReferenceEquals(a, b) || (a.Root is SolidPaintNode2D x && b.Root is SolidPaintNode2D y ? x.Color.Equals(y.Color) : Equals(a.Root, b.Root));

    private static bool Projectable(DrawList2D drawing)
    {
        foreach (DrawingCommand2D command in drawing.DirectCommands)
        {
            if (command is ContentReferenceCommand2D reference)
            {
                if (!reference.Instances.All(instance => Projectable(instance.Content)))
                {
                    return false;
                }
            }
            else if (command is not FillPathCommand2D and not StrokePathCommand2D)
            {
                return false;
            }
        }

        return true;
    }

    private static bool StateEquals(DrawingState2D a, DrawingState2D b, bool comparePrecomputation = true)
    {
        if (a.Transform != b.Transform || (comparePrecomputation && !ReferenceEquals(a.Precomputation, b.Precomputation)) || a.Clip.Elements.Count != b.Clip.Elements.Count)
        {
            return false;
        }

        for (int index = 0; index < a.Clip.Elements.Count; index++)
        {
            ClipElement2D x = a.Clip.Elements[index], y = b.Clip.Elements[index];
            if (x.Transform != y.Transform || x.Rule != y.Rule || x.IsOwnership != y.IsOwnership || x.UnionWithPrevious != y.UnionWithPrevious || !x.Path.Segments.SequenceEqual(y.Path.Segments))
            {
                return false;
            }
        }

        return true;
    }

    private static object Normalize(DrawingCommand2D command)
    {
        var state = new DrawingState2D(Matrix3x2.Identity, ClipStack2D.Empty);
        return command switch
        {
            FillPathCommand2D fill => new PaintIdentity(fill with { State = state, Paint = _identityPaint }, PaintKey(fill.Paint)),
            StrokePathCommand2D stroke => new PaintIdentity(stroke with { State = state, Paint = _identityPaint }, PaintKey(stroke.Paint)),
            FillRectCommand2D rect => new PaintIdentity(rect with { State = state, Paint = _identityPaint }, PaintKey(rect.Paint)),
            FillCircleCommand2D circle => new PaintIdentity(circle with { State = state, Paint = _identityPaint }, PaintKey(circle.Paint)),
            DrawLineCommand2D line => new PaintIdentity(line with { State = state, Paint = _identityPaint }, PaintKey(line.Paint)),
            _ => command with { State = state },
        };
    }

    private static object PaintKey(PaintGraph2D paint) => paint.Root is SolidPaintNode2D solid ? solid.Color : paint.Root;

    private readonly record struct PaintIdentity(DrawingCommand2D Command, object Paint);

    internal sealed class Identity : IEquatable<Identity>
    {
        private readonly object? _hint;
        private readonly object[] _body;
        private readonly int _occurrence;
        private readonly int _hash;

        internal Identity(object? hint, DrawingCommand2D[] commands, int occurrence)
        {
            _hint = hint;
            _occurrence = occurrence;
            _body = hint is not null ? [] : commands.SelectMany(command => command is ContentReferenceCommand2D reference
                ? reference.Instances.Select(instance => (object)instance.Content) : [(object)Normalize(command)]).ToArray();
            HashCode hash = default;
            hash.Add(hint);
            hash.Add(occurrence);
            foreach (object item in _body)
            {
                hash.Add(item);
            }

            _hash = hash.ToHashCode();
        }

        public bool Equals(Identity? other)
            => other is not null && _hash == other._hash && _occurrence == other._occurrence && Equals(_hint, other._hint) && _body.SequenceEqual(other._body);

        public override bool Equals(object? obj) => obj is Identity other && Equals(other);

        public override int GetHashCode() => _hash;
    }
}
