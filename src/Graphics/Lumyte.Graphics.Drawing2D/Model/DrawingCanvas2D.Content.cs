using System.Numerics;

namespace Lumyte.Graphics.Drawing2D;

/// <summary>Records immutable content references without replaying child payloads.</summary>
public abstract partial class DrawingCanvas2D
{
    private int _referencePrefixCount;
    private long _referencePrefixWork;

    /// <summary>References immutable content at the current transform and clip.</summary>
    /// <param name="content">The borrowed immutable content.</param>
    public void DrawContent(DrawList2D content) => DrawContent(content, Matrix3x2.Identity);

    /// <summary>References content with an explicit placement, preserving the parent clip.</summary>
    /// <param name="content">The borrowed immutable content.</param>
    /// <param name="transform">The finite content-to-parent transform.</param>
    public void DrawContent(DrawList2D content, Matrix3x2 transform)
    {
        RequireRecording();
        ArgumentNullException.ThrowIfNull(content);
        RecordReferences([new(content, null, transform)]);
    }

    /// <summary>References reusable device-independent analysis at the current transform and clip.</summary>
    /// <param name="content">The complete immutable CPU result.</param>
    public void DrawContent(PrecomputedDrawingContent2D content) => DrawContent(content, Matrix3x2.Identity);

    /// <summary>References reusable CPU analysis with an explicit placement.</summary>
    /// <param name="content">The complete immutable CPU result.</param>
    /// <param name="transform">The finite content-to-parent transform.</param>
    public void DrawContent(PrecomputedDrawingContent2D content, Matrix3x2 transform)
    {
        RequireRecording();
        ArgumentNullException.ThrowIfNull(content);
        RecordReferences([new(content.Content, content, transform)]);
    }

    /// <summary>Snapshots placements and records them in the supplied painter order.</summary>
    /// <param name="instances">Borrowed placements; their storage can be reused after return.</param>
    public void DrawContentInstances(ReadOnlySpan<DrawingContentInstance2D> instances)
    {
        RequireRecording();
        ArgumentOutOfRangeException.ThrowIfGreaterThan(instances.Length, 1_000_000);
        var snapshot = new ContentReferenceCommand2D.Instance[instances.Length];
        for (int index = 0; index < instances.Length; index++)
        {
            DrawingContentInstance2D item = instances[index];
            ArgumentNullException.ThrowIfNull(item.Content);
            snapshot[index] = new(item.Content, null, item.Transform);
        }

        RecordReferences(snapshot);
    }

    /// <summary>Snapshots precomputed placements and records them in painter order.</summary>
    /// <param name="instances">Borrowed placements; their storage can be reused after return.</param>
    public void DrawContentInstances(ReadOnlySpan<PrecomputedDrawingContentInstance2D> instances)
    {
        RequireRecording();
        ArgumentOutOfRangeException.ThrowIfGreaterThan(instances.Length, 1_000_000);
        var snapshot = new ContentReferenceCommand2D.Instance[instances.Length];
        for (int index = 0; index < instances.Length; index++)
        {
            PrecomputedDrawingContentInstance2D item = instances[index];
            ArgumentNullException.ThrowIfNull(item.Content);
            snapshot[index] = new(item.Content.Content, item.Content, item.Transform);
        }

        RecordReferences(snapshot);
    }

    private void RecordReferences(ContentReferenceCommand2D.Instance[] instances)
    {
        if (instances.Length == 0)
        {
            return;
        }

        long work = _referencePrefixWork;
        for (int index = _referencePrefixCount; index < _commands.Count; index++)
        {
            DrawingCommand2D command = _commands[index];
            work = checked(work + (command is ContentReferenceCommand2D reference ? reference.Instances.Sum(instance => instance.Content.ExpandedCount + 1) : 1));
        }

        foreach (ContentReferenceCommand2D.Instance instance in instances)
        {
            ModelValidation2D.Matrix(instance.Transform, nameof(instances));
            ModelValidation2D.Matrix(instance.Transform * _state.Transform, nameof(instances));
            work = checked(work + instance.Content.ExpandedCount + 1);
            if (instance.Content.ReferenceDepth >= 64 || work > 1_000_000)
            {
                throw new NotSupportedException("Referenced content exceeds its depth or expanded work budget.");
            }
        }

        _commands.Add(new ContentReferenceCommand2D(Array.AsReadOnly(instances), _state));
        _referencePrefixCount = _commands.Count;
        _referencePrefixWork = work;
    }
}
