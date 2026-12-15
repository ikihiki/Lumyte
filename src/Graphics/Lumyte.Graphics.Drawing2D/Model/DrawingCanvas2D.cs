using System.Numerics;
using Lumyte.Mathematics.Colors;

namespace Lumyte.Graphics.Drawing2D;

/// <summary>Records ordered immutable drawing commands without submitting GPU work.</summary>
public abstract partial class DrawingCanvas2D
{
    private readonly List<DrawingCommand2D> _commands = [];
    private readonly Stack<DrawingState2D> _savedStates = [];
    private DrawingState2D _state = new(Matrix3x2.Identity, ClipStack2D.Empty);
    private bool _recording;

    /// <summary>Gets or sets the current immutable state for a specialized recorder.</summary>
    protected DrawingState2D State { get => _state; set => _state = value; }

    /// <summary>Gets the save stack depth.</summary>
    protected int SaveDepth => _savedStates.Count;

    /// <summary>Gets the lower save boundary of the current recording scope.</summary>
    protected virtual int SaveBoundary => 0;

    /// <summary>Begins a fresh recording; nested recordings are rejected.</summary>
    public void Begin()
    {
        if (_recording)
        {
            throw new InvalidOperationException("The Canvas is already recording.");
        }

        Reset();
        _recording = true;
    }

    /// <summary>Selects FillPath shape antialiasing without changing paint filtering or geometric clip sampling.</summary>
    /// <param name="enabled">True integrates the path mask; false tests the physical pixel center.</param>
    public void SetPathAntialias(bool enabled)
    {
        RequireRecording();
        _state = _state with { PathAntialias = enabled };
    }

    /// <summary>Saves the current transform and clip within the current recording scope.</summary>
    public void Save()
    {
        RequireRecording();
        _savedStates.Push(_state);
    }

    /// <summary>Restores the most recent save in the current recording scope.</summary>
    public void Restore()
    {
        RequireRecording();
        int boundary = SaveBoundary;
        if (_savedStates.Count <= boundary)
        {
            throw new InvalidOperationException("There is no unmatched Save in the current recording scope.");
        }

        _state = _savedStates.Pop();
    }

    /// <summary>Associates subsequent commands with a stable progressive preparation unit without changing their geometry.</summary>
    /// <param name="identity">A stable equality/hash identity for a tile, layer or other logical unit; null clears the hint.</param>
    /// <param name="logicalToView">An invertible finite local mapping, composed with the current canvas transform, used to reproject an older prepared version; defaults to identity.</param>
    /// <remarks>Save and Restore preserve this metadata. The recorder borrows the identity through the immutable recording's lifetime. Renderers may ignore the hint.</remarks>
    public void SetPreparationGroup(object? identity, Matrix3x2? logicalToView = null)
    {
        RequireRecording();
        Matrix3x2 transform = logicalToView ?? Matrix3x2.Identity;
        ModelValidation2D.Matrix(transform, nameof(logicalToView));
        if (identity is not null && !Matrix3x2.Invert(transform, out _))
        {
            throw new ArgumentException("Preparation placement must be invertible.", nameof(logicalToView));
        }

        _state = _state with { PreparationGroup = identity, PreparationTransform = transform * _state.Transform };
    }

    /// <summary>Records a pending logical group without synchronously constructing its commands.</summary>
    /// <remarks>A progressive renderer may keep an older prepared version of this group. Other renderers draw nothing for the marker. SetPreparationGroup must supply a non-null identity first.</remarks>
    public void DeferPreparationGroup()
    {
        RequireRecording();
        if (_state.PreparationGroup is null)
        {
            throw new InvalidOperationException("Select a preparation group before deferring it.");
        }

        _commands.Add(new ContentReferenceCommand2D([], _state));
    }

    /// <summary>Applies a local transform before the existing transform.</summary>
    /// <param name="transform">The finite affine transform.</param>
    public void ConcatTransform(Matrix3x2 transform)
    {
        RequireRecording();
        ModelValidation2D.Matrix(transform, nameof(transform));
        Matrix3x2 combined = transform * _state.Transform;
        ModelValidation2D.Matrix(combined, nameof(transform));
        _state = _state with { Transform = combined };
    }

    /// <summary>Applies a local translation before the existing transform.</summary>
    /// <param name="offset">The finite logical translation.</param>
    public void Translate(Vector2 offset)
    {
        RequireRecording();
        ModelValidation2D.Vector(offset, nameof(offset));
        ConcatTransform(Matrix3x2.CreateTranslation(offset));
    }

    /// <summary>Applies a clockwise local rotation in the Y-down coordinate system.</summary>
    /// <param name="radians">The finite angle in radians.</param>
    public void Rotate(float radians)
    {
        RequireRecording();
        ModelValidation2D.Finite(radians, nameof(radians));
        ConcatTransform(Matrix3x2.CreateRotation(radians));
    }

    /// <summary>Applies a local scale before the existing transform.</summary>
    /// <param name="scale">The finite per-axis scale, including reflection or zero.</param>
    public void Scale(Vector2 scale)
    {
        RequireRecording();
        ModelValidation2D.Vector(scale, nameof(scale));
        ConcatTransform(Matrix3x2.CreateScale(scale));
    }

    /// <summary>Intersects the clip with a rectangle fixed in the current transform.</summary>
    /// <param name="rect">The finite logical rectangle with nonnegative dimensions.</param>
    public void ClipRect(Rect2D rect)
    {
        RequireRecording();
        ModelValidation2D.Rectangle(rect, nameof(rect));
        ClipPath(ModelValidation2D.RectanglePath(rect));
    }

    /// <summary>Intersects the clip with a hard, half-open device-space pixel ownership rectangle.</summary>
    /// <remarks>Pixel centers inside the transformed [minimum, maximum) rectangle own all shape samples.
    /// Target pixel scale is applied during preparation; geometry is not snapped. Axis-aligned scales,
    /// translations and reflections use the rectangle fast path. Rotation and shear, including replay
    /// and retained transforms, use bounded pixel-center ownership masks with shared-edge tie handling.
    /// Ownership cannot participate in clip unions. Use ClipRect for an antialiased UI boundary.</remarks>
    /// <param name="rect">The finite logical rectangle with nonnegative dimensions.</param>
    public void ClipOwnershipRect(Rect2D rect)
    {
        RequireRecording();
        ModelValidation2D.Rectangle(rect, nameof(rect));
        ClipOwnershipRect(new Vector2(rect.X, rect.Y), new Vector2(rect.X + rect.Width, rect.Y + rect.Height));
    }

    /// <summary>Intersects ownership with explicit shared endpoints, without reconstructing maximum from width.</summary>
    /// <param name="minimum">Finite minimum corner.</param>
    /// <param name="maximum">Finite maximum corner, not less than minimum.</param>
    /// <remarks>Preserves endpoints in the path; the rectangle overload's device-center and transform contract applies.</remarks>
    public void ClipOwnershipRect(Vector2 minimum, Vector2 maximum)
    {
        RequireRecording();
        ModelValidation2D.Vector(minimum, nameof(minimum));
        ModelValidation2D.Vector(maximum, nameof(maximum));
        if (maximum.X < minimum.X || maximum.Y < minimum.Y)
        {
            throw new ArgumentOutOfRangeException(nameof(maximum));
        }

        var builder = new PathBuilder2D();
        builder.MoveTo(minimum);
        builder.LineTo(new(maximum.X, minimum.Y));
        builder.LineTo(maximum);
        builder.LineTo(new(minimum.X, maximum.Y));
        builder.Close();
        _state = _state with { Clip = _state.Clip.Add(new ClipElement2D(builder.Build(), _state.Transform, FillRule2D.NonZero) { IsOwnership = true }) };
    }

    /// <summary>Intersects the clip with a path fixed in the current transform.</summary>
    /// <param name="path">The immutable logical path.</param>
    /// <param name="rule">The contour fill rule.</param>
    public void ClipPath(Path2D path, FillRule2D rule = FillRule2D.NonZero)
    {
        RequireRecording();
        ArgumentNullException.ThrowIfNull(path);
        ModelValidation2D.EnumValue(rule, nameof(rule));
        _state = _state with { Clip = _state.Clip.Add(new ClipElement2D(path, _state.Transform, rule)) };
    }

    /// <summary>Intersects the clip with the union of independently filled paths in the current transform.</summary>
    /// <param name="paths">The nonempty contours and their individual fill rules, copied before recording.</param>
    public void ClipPathUnion(IEnumerable<(Path2D Path, FillRule2D Rule)> paths)
    {
        RequireRecording();
        ArgumentNullException.ThrowIfNull(paths);
        (Path2D Path, FillRule2D Rule)[] snapshot = paths.ToArray();
        if (snapshot.Length == 0 || snapshot.Length > 4096)
        {
            throw new ArgumentException("Clip unions require between 1 and 4096 paths.", nameof(paths));
        }

        foreach ((Path2D path, FillRule2D rule) in snapshot)
        {
            ArgumentNullException.ThrowIfNull(path);
            ModelValidation2D.EnumValue(rule, nameof(paths));
        }

        for (int i = 0; i < snapshot.Length; i++)
        {
            _state = _state with { Clip = _state.Clip.Add(new ClipElement2D(snapshot[i].Path, _state.Transform, snapshot[i].Rule) { UnionWithPrevious = i != 0 }) };
        }
    }

    /// <summary>Replays retained commands under the current transform and clip without changing the recording state.</summary>
    /// <param name="drawing">The immutable retained drawing; borrowed resources must remain alive through GPU use.</param>
    public void Replay(DrawList2D drawing)
    {
        RequireRecording();
        ArgumentNullException.ThrowIfNull(drawing);
        foreach (DrawingCommand2D command in drawing.Commands)
        {
            ClipStack2D clip = _state.Clip;
            foreach (ClipElement2D element in command.State.Clip.Elements)
            {
                clip = clip.Add(element with { Transform = element.Transform * _state.Transform });
            }

            _commands.Add(command with { State = command.State with { Transform = command.State.Transform * _state.Transform, Clip = clip } });
        }
    }

    /// <summary>Records FillRect using a solid color.</summary>
    /// <param name="rect">The finite logical rectangle with nonnegative dimensions.</param>
    /// <param name="color">The finite unit straight-alpha sRGB color, validated before recording.</param>
    public void FillRect(Rect2D rect, SRgba<float> color) => FillRect(rect, PaintGraph2D.Solid(color));

    /// <summary>Records FillRect using an immutable paint graph.</summary>
    /// <param name="rect">The finite logical rectangle with nonnegative dimensions.</param>
    /// <param name="paint">The immutable paint evaluated in logical coordinates.</param>
    public void FillRect(Rect2D rect, PaintGraph2D paint)
    {
        RequireRecording();
        ModelValidation2D.Rectangle(rect, nameof(rect));
        ArgumentNullException.ThrowIfNull(paint);
        _commands.Add(new FillRectCommand2D(rect, paint, _state));
    }

    /// <summary>Records FillRoundedRect using a solid color.</summary>
    /// <param name="rect">The finite logical rectangle with nonnegative dimensions.</param>
    /// <param name="radius">The finite nonnegative logical radius.</param>
    /// <param name="color">The finite unit straight-alpha sRGB color, validated before recording.</param>
    public void FillRoundedRect(Rect2D rect, float radius, SRgba<float> color) => FillRoundedRect(rect, radius, PaintGraph2D.Solid(color));

    /// <summary>Records FillRoundedRect using an immutable paint graph.</summary>
    /// <param name="rect">The finite logical rectangle with nonnegative dimensions.</param>
    /// <param name="radius">The finite nonnegative logical radius.</param>
    /// <param name="paint">The immutable paint evaluated in logical coordinates.</param>
    public void FillRoundedRect(Rect2D rect, float radius, PaintGraph2D paint)
    {
        RequireRecording();
        ModelValidation2D.Rectangle(rect, nameof(rect));
        ModelValidation2D.Nonnegative(radius, nameof(radius));
        ArgumentNullException.ThrowIfNull(paint);
        _commands.Add(new FillRoundedRectCommand2D(rect, radius, paint, _state));
    }

    /// <summary>Records FillCircle using a solid color.</summary>
    /// <param name="center">The finite logical center.</param>
    /// <param name="radius">The finite nonnegative logical radius.</param>
    /// <param name="color">The finite unit straight-alpha sRGB color, validated before recording.</param>
    public void FillCircle(Vector2 center, float radius, SRgba<float> color) => FillCircle(center, radius, PaintGraph2D.Solid(color));

    /// <summary>Records FillCircle using an immutable paint graph.</summary>
    /// <param name="center">The finite logical center.</param>
    /// <param name="radius">The finite nonnegative logical radius.</param>
    /// <param name="paint">The immutable paint evaluated in logical coordinates.</param>
    public void FillCircle(Vector2 center, float radius, PaintGraph2D paint)
    {
        RequireRecording();
        ModelValidation2D.Vector(center, nameof(center));
        ModelValidation2D.Nonnegative(radius, nameof(radius));
        ArgumentNullException.ThrowIfNull(paint);
        _commands.Add(new FillCircleCommand2D(center, radius, paint, _state));
    }

    /// <summary>Records DrawLine using a solid color.</summary>
    /// <param name="start">The finite logical start.</param>
    /// <param name="end">The finite logical end.</param>
    /// <param name="color">The finite unit straight-alpha sRGB color, validated before recording.</param>
    /// <param name="style">The positive stroke width and join/cap settings.</param>
    public void DrawLine(Vector2 start, Vector2 end, SRgba<float> color, StrokeStyle2D style) => DrawLine(start, end, PaintGraph2D.Solid(color), style);

    /// <summary>Records DrawLine using an immutable paint graph.</summary>
    /// <param name="start">The finite logical start.</param>
    /// <param name="end">The finite logical end.</param>
    /// <param name="paint">The immutable paint evaluated in logical coordinates.</param>
    /// <param name="style">The positive stroke width and join/cap settings.</param>
    public void DrawLine(Vector2 start, Vector2 end, PaintGraph2D paint, StrokeStyle2D style)
    {
        RequireRecording();
        ModelValidation2D.Vector(start, nameof(start));
        ModelValidation2D.Vector(end, nameof(end));
        ModelValidation2D.Stroke(style, nameof(style));
        ArgumentNullException.ThrowIfNull(paint);
        _commands.Add(new DrawLineCommand2D(start, end, paint, style, _state));
    }

    /// <summary>Records FillPath using a solid color.</summary>
    /// <param name="path">The immutable logical path.</param>
    /// <param name="color">The finite unit straight-alpha sRGB color, validated before recording.</param>
    /// <param name="rule">The contour fill rule.</param>
    public void FillPath(Path2D path, SRgba<float> color, FillRule2D rule = FillRule2D.NonZero) => FillPath(path, PaintGraph2D.Solid(color), rule);

    /// <summary>Records FillPath using an immutable paint graph.</summary>
    /// <param name="path">The immutable logical path.</param>
    /// <param name="paint">The immutable paint evaluated in logical coordinates.</param>
    /// <param name="rule">The contour fill rule.</param>
    public void FillPath(Path2D path, PaintGraph2D paint, FillRule2D rule = FillRule2D.NonZero)
    {
        RequireRecording();
        ArgumentNullException.ThrowIfNull(path);
        ModelValidation2D.EnumValue(rule, nameof(rule));
        ArgumentNullException.ThrowIfNull(paint);
        _commands.Add(new FillPathCommand2D(path, paint, rule, _state));
    }

    /// <summary>Records StrokePath using a solid color.</summary>
    /// <param name="path">The immutable logical path.</param>
    /// <param name="color">The finite unit straight-alpha sRGB color, validated before recording.</param>
    /// <param name="style">The positive stroke width and join/cap settings.</param>
    public void StrokePath(Path2D path, SRgba<float> color, StrokeStyle2D style) => StrokePath(path, PaintGraph2D.Solid(color), style);

    /// <summary>Records StrokePath using an immutable paint graph.</summary>
    /// <param name="path">The immutable logical path.</param>
    /// <param name="paint">The immutable paint evaluated in logical coordinates.</param>
    /// <param name="style">The positive stroke width and join/cap settings.</param>
    public void StrokePath(Path2D path, PaintGraph2D paint, StrokeStyle2D style)
    {
        RequireRecording();
        ArgumentNullException.ThrowIfNull(path);
        ModelValidation2D.Stroke(style, nameof(style));
        ArgumentNullException.ThrowIfNull(paint);
        _commands.Add(new StrokePathCommand2D(path, paint, style, _state));
    }

    /// <summary>Records DrawImage in the current transform and clip.</summary>
    /// <param name="image">The borrowed immutable image descriptor.</param>
    /// <param name="source">The source texel rectangle within the selected mip.</param>
    /// <param name="destination">The finite logical output rectangle.</param>
    public void DrawImage(Image2D image, Rect2D source, Rect2D destination)
    {
        RequireRecording();
        ArgumentNullException.ThrowIfNull(image);
        ModelValidation2D.Source(source, image.View, nameof(source));
        ModelValidation2D.Rectangle(destination, nameof(destination));
        _commands.Add(new DrawImageCommand2D(image, source, destination, _state));
    }

    /// <summary>Records DrawCoverageMask in the current transform and clip.</summary>
    /// <param name="mask">The borrowed immutable image descriptor.</param>
    /// <param name="source">The source texel rectangle within the selected mip.</param>
    /// <param name="destination">The finite logical output rectangle.</param>
    /// <param name="paint">The immutable paint evaluated in logical coordinates.</param>
    public void DrawCoverageMask(CoverageImage2D mask, Rect2D source, Rect2D destination, PaintGraph2D paint)
    {
        RequireRecording();
        ArgumentNullException.ThrowIfNull(mask);
        ModelValidation2D.Source(source, mask.View, nameof(source));
        ModelValidation2D.Rectangle(destination, nameof(destination));
        ArgumentNullException.ThrowIfNull(paint);
        _commands.Add(new DrawCoverageMaskCommand2D(mask, source, destination, paint, _state));
    }

    /// <summary>Records DrawDistanceField in the current transform and clip.</summary>
    /// <param name="field">The borrowed immutable image descriptor.</param>
    /// <param name="source">The source texel rectangle within the selected mip.</param>
    /// <param name="destination">The finite logical output rectangle.</param>
    /// <param name="paint">The immutable paint evaluated in logical coordinates.</param>
    public void DrawDistanceField(DistanceField2D field, Rect2D source, Rect2D destination, PaintGraph2D paint)
    {
        RequireRecording();
        ArgumentNullException.ThrowIfNull(field);
        ModelValidation2D.Source(source, field.View, nameof(source));
        ModelValidation2D.Rectangle(destination, nameof(destination));
        ArgumentNullException.ThrowIfNull(paint);
        _commands.Add(new DrawDistanceFieldCommand2D(field, source, destination, paint, _state));
    }

    /// <summary>Records a paint graph within the current clip and finite drawing target.</summary>
    /// <param name="graph">The immutable paint DAG.</param>
    public void DrawPaintGraph(PaintGraph2D graph)
    {
        RequireRecording();
        ArgumentNullException.ThrowIfNull(graph);
        _commands.Add(new DrawPaintGraphCommand2D(graph, _state));
    }

    /// <summary>Records a triangle mesh using its caller-provided coverage.</summary>
    /// <param name="mesh">The immutable triangle mesh with explicit coverage.</param>
    /// <param name="paint">The immutable paint evaluated in logical coordinates.</param>
    public void DrawMesh(Mesh2D mesh, PaintGraph2D paint)
    {
        RequireRecording();
        ArgumentNullException.ThrowIfNull(mesh);
        ArgumentNullException.ThrowIfNull(paint);
        _commands.Add(new DrawMeshCommand2D(mesh, paint, _state));
    }

    /// <summary>Discards all commands and state from the active recording.</summary>
    public void Cancel()
    {
        RequireRecording();
        Reset();
    }

    /// <summary>Validates scopes and completes an immutable recording.</summary>
    /// <returns>The reusable CPU command snapshot.</returns>
    protected DrawList2D CompleteRecording()
    {
        RequireRecording();
        ValidateComplete();
        if (_savedStates.Count != 0)
        {
            throw new InvalidOperationException("All Save calls must be matched before End.");
        }

        var result = new DrawList2D(_commands);
        Reset();
        return result;
    }

    /// <summary>Requires an active recording.</summary>
    protected void RequireRecording()
    {
        if (!_recording)
        {
            throw new InvalidOperationException("Begin must be called before recording operations.");
        }
    }

    /// <summary>Adds a specialized immutable command.</summary>
    /// <param name="command">The captured command.</param>
    protected void AddCommand(DrawingCommand2D command) => _commands.Add(command);

    /// <summary>Validates specialized scopes before completing a recording.</summary>
    protected virtual void ValidateComplete()
    {
    }

    /// <summary>Resets specialized recording state.</summary>
    protected virtual void ResetAdditionalState()
    {
    }

    private void Reset()
    {
        _commands.Clear();
        _referencePrefixCount = 0;
        _referencePrefixWork = 0;
        _savedStates.Clear();
        ResetAdditionalState();
        _state = new DrawingState2D(Matrix3x2.Identity, ClipStack2D.Empty);
        _recording = false;
    }
}
