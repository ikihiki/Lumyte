using System.Numerics;

namespace Lumyte.Graphics.Drawing2D;

// Empty own-content entries carry no drawing. Their effects on descendants are
// already present in each descendant's resolved transform and clips.
internal sealed class DrawingScenePlacementCache2D
{
    private DrawingSceneEntry2D[] _entries = [];
    private DrawList2D? _drawing;

    internal bool Changed { get; private set; }

    internal string ChangeReason { get; private set; } = "initial";

    internal DrawList2D Get(IReadOnlyList<DrawingSceneEntry2D> entries)
    {
        Changed = _drawing is null || !Matches(entries);
        if (Changed)
        {
            _drawing = Place(entries);
            _entries = entries.Where(entry => entry.Content.Count != 0).ToArray();
        }

        return _drawing!;
    }

    private static DrawList2D Place(IReadOnlyList<DrawingSceneEntry2D> entries)
    {
        var commands = new List<DrawingCommand2D>();
        foreach (DrawingSceneEntry2D entry in entries)
        {
            var clips = new Dictionary<ClipStack2D, ClipStack2D>(ReferenceEqualityComparer.Instance);
            foreach (DrawingCommand2D command in entry.Content.DirectCommands)
            {
                if (entry.Transform == Matrix3x2.Identity && entry.Clips.Count == 0)
                {
                    commands.Add(command);
                    continue;
                }

                if (!clips.TryGetValue(command.State.Clip, out ClipStack2D? clip))
                {
                    var elements = entry.Clips.Select(parent => new ClipElement2D(parent.Path, parent.Transform, parent.Rule)).ToList();
                    elements.AddRange(command.State.Clip.Elements.Select(element => element with { Transform = element.Transform * entry.Transform }));
                    clip = new(elements);
                    clips.Add(command.State.Clip, clip);
                }

                commands.Add(command with { State = command.State with { Transform = command.State.Transform * entry.Transform, Clip = clip, PreparationTransform = command.State.PreparationTransform * entry.Transform } });
            }
        }

        return new(commands);
    }

    private bool Matches(IReadOnlyList<DrawingSceneEntry2D> entries)
    {
        int stored = 0;
        for (int index = 0; index < entries.Count; index++)
        {
            DrawingSceneEntry2D current = entries[index];
            if (current.Content.Count == 0)
            {
                continue;
            }

            if (stored >= _entries.Length)
            {
                ChangeReason = "entry-added";
                return false;
            }

            DrawingSceneEntry2D previous = _entries[stored++];
            string? reason = previous.Node != current.Node ? "node" : !ReferenceEquals(previous.Content, current.Content) ? "content" : previous.Transform != current.Transform ? "transform" : !previous.Clips.SequenceEqual(current.Clips) ? "clip" : null;
            if (reason is not null)
            {
                ChangeReason = $"{index}:{reason}:{previous.Content.Count}->{current.Content.Count}";
                return false;
            }
        }

        ChangeReason = stored == _entries.Length ? "unchanged" : "entry-removed";
        return stored == _entries.Length;
    }
}
