using System.Collections;
using System.Numerics;
using System.Text.Json;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;

namespace Lumyte.Tests;

/// <summary>Records the upper-layer 2D contract without creating a device, preparing shaders or submitting work.</summary>
/// <remarks>This is a command spy, not a rasterizer: pixel conformance belongs to the Drawing2D GPU suite.</remarks>
public sealed class Fake2D : DrawingCanvas2D, IBlendLayerCanvas2D
{
    private readonly Stack<LayerFrame> _layers = [];

    /// <inheritdoc/>
    protected override int SaveBoundary => _layers.TryPeek(out LayerFrame? layer) ? layer.SaveDepth : 0;

    /// <summary>Captures borrowed scene observations without exposing Drawing2D internal entry types.</summary>
    /// <param name="scene">The active scene read lease; retain it while using the observations.</param>
    /// <returns>Immutable observations of the lease's entries.</returns>
    public static IReadOnlyList<SceneEntry> Inspect(DrawingSceneReadLease2D scene)
        => ((IDrawingSceneSource2D)scene).Entries.Select(entry => new SceneEntry(entry)).ToArray();

    /// <summary>Captures borrowed observations of an immutable scene snapshot.</summary>
    /// <param name="scene">The active snapshot; retain it while using the observations.</param>
    /// <returns>The snapshot entry observations.</returns>
    public static IReadOnlyList<SceneEntry> Inspect(DrawingSnapshot2D scene)
        => ((IDrawingSceneSource2D)scene).Entries.Select(entry => new SceneEntry(entry)).ToArray();

    /// <summary>Gets instance count from an actual content-reference command, rejecting other command types.</summary>
    /// <param name="command">The command to observe.</param>
    /// <returns>The referenced instance count.</returns>
    public static int ContentInstanceCount(DrawingCommand2D command)
        => command is ContentReferenceCommand2D reference ? reference.Instances.Count : throw new ArgumentException("Expected a content reference.", nameof(command));

    /// <summary>Checks an explicit deferred content marker rather than an omitted drawing.</summary>
    /// <param name="command">The recorded command.</param>
    /// <returns>Whether this is an empty content reference with a preparation identity.</returns>
    public static bool IsDeferred(DrawingCommand2D command)
        => command is ContentReferenceCommand2D { Instances.Count: 0 } && command.State.PreparationGroup is not null;

    /// <summary>Describes drawing values, excluding preparation identities and redundant axis-aligned clips.</summary>
    /// <param name="command">The command to compare.</param>
    /// <returns>A structural value snapshot, not a rasterized image.</returns>
    public static string Describe(DrawingCommand2D command) => Describe(command, false);

    /// <summary>Describes commands with an optional normalization of redundant rectangular intersections.</summary>
    /// <param name="command">The drawing command.</param>
    /// <param name="normalizeClips">Whether to compare rectangular clips by their effective intersection.</param>
    /// <returns>The structural drawing contract.</returns>
    public static string Describe(DrawingCommand2D command, bool normalizeClips)
    {
        return JsonSerializer.Serialize(Value(command));

        object? Value(object? value)
        {
            if (value is float coordinate)
            {
                // Contract snapshots are not shader bit-ABI oracles; subpixel noise must not vary with host floating-point lowering.
                float rounded = normalizeClips ? MathF.Round(coordinate, 5) : coordinate;
                return rounded == 0 ? 0f : rounded;
            }

            if (value is null || value is string || value.GetType().IsPrimitive || value is decimal)
            {
                return value;
            }

            if (value is Enum)
            {
                return value.ToString();
            }

            if (value is float number && number == 0)
            {
                return 0f;
            }

            if (normalizeClips && value is DrawingCommand2D drawing)
            {
                var drawingMembers = new SortedDictionary<string, object?> { ["Type"] = drawing.GetType().Name };
                Matrix3x2 placement = drawing.State.Transform;
                foreach (System.Reflection.PropertyInfo property in drawing.GetType().GetProperties())
                {
                    object? member = property.GetValue(drawing);
                    if (member is Path2D geometry && property.Name == "Path")
                    {
                        member = geometry.Segments.Select(segment => segment with
                        {
                            P0 = segment.Verb == PathVerb2D.Close ? default : Vector2.Transform(segment.P0, placement),
                            P1 = segment.Verb is PathVerb2D.Quadratic or PathVerb2D.Cubic ? Vector2.Transform(segment.P1, placement) : default,
                            P2 = segment.Verb == PathVerb2D.Cubic ? Vector2.Transform(segment.P2, placement) : default,
                        }).ToArray();
                    }
                    else if (member is Rect2D rectangle && property.Name is "Rect" or "Destination")
                    {
                        member = new Vector2[]
                        {
                            Vector2.Transform(new(rectangle.X, rectangle.Y), placement),
                            Vector2.Transform(new(rectangle.X + rectangle.Width, rectangle.Y), placement),
                            Vector2.Transform(new(rectangle.X + rectangle.Width, rectangle.Y + rectangle.Height), placement),
                            Vector2.Transform(new(rectangle.X, rectangle.Y + rectangle.Height), placement),
                        };
                    }
                    else if (member is Vector2 point && property.Name is "Start" or "End" or "Center")
                    {
                        member = Vector2.Transform(point, placement);
                    }

                    drawingMembers[property.Name] = Value(member);
                }

                return drawingMembers;
            }

            if (value is DrawingState2D state)
            {
                if (!normalizeClips)
                {
                    return new
                    {
                        Transform = Value(state.Transform),
                        Clip = state.Clip.Elements.Select(clip => new
                        {
                            Path = Value(clip.Path),
                            Transform = Value(clip.Transform),
                            clip.Rule,
                            clip.UnionWithPrevious,
                            clip.IsOwnership,
                        }),
                        state.PathAntialias,
                    };
                }

                float left = float.NegativeInfinity, top = float.NegativeInfinity;
                float right = float.PositiveInfinity, bottom = float.PositiveInfinity;
                foreach (ClipElement2D clip in state.Clip.Elements)
                {
                    if (clip.Transform.M12 != 0 || clip.Transform.M21 != 0 || clip.UnionWithPrevious || clip.IsOwnership)
                    {
                        throw new NotSupportedException("This comparison requires ordinary axis-aligned intersected clips.");
                    }

                    Rect2D bounds = clip.Path.ControlBounds;
                    if (clip.Path.Segments.Count != 5
                        || clip.Path.Segments[0].Verb != PathVerb2D.Move
                        || clip.Path.Segments[1].Verb != PathVerb2D.Line
                        || clip.Path.Segments[2].Verb != PathVerb2D.Line
                        || clip.Path.Segments[3].Verb != PathVerb2D.Line
                        || clip.Path.Segments[4].Verb != PathVerb2D.Close)
                    {
                        throw new NotSupportedException("Clip comparison requires rectangles, not arbitrary path bounds.");
                    }

                    Vector2[] corners =
                    [
                        new(bounds.X, bounds.Y),
                        new(bounds.X + bounds.Width, bounds.Y),
                        new(bounds.X + bounds.Width, bounds.Y + bounds.Height),
                        new(bounds.X, bounds.Y + bounds.Height),
                    ];
                    for (int index = 0; index < 4; index++)
                    {
                        if (clip.Path.Segments[index].P0 != corners[index])
                        {
                            throw new NotSupportedException("Clip comparison requires canonical rectangle contours.");
                        }
                    }

                    var a = Vector2.Transform(new(bounds.X, bounds.Y), clip.Transform);
                    var b = Vector2.Transform(new(bounds.X + bounds.Width, bounds.Y + bounds.Height), clip.Transform);
                    left = Math.Max(left, Math.Min(a.X, b.X));
                    top = Math.Max(top, Math.Min(a.Y, b.Y));
                    right = Math.Min(right, Math.Max(a.X, b.X));
                    bottom = Math.Min(bottom, Math.Max(a.Y, b.Y));
                }

                return new { Transform = Value(state.Transform with { M31 = 0, M32 = 0 }), Clip = new[] { left, top, right, bottom }.Select(item => item.ToString("R", System.Globalization.CultureInfo.InvariantCulture)), state.PathAntialias };
            }

            if (value is IGraphicsTexture texture)
            {
                return new { Type = "Texture", texture.Width, texture.Height, texture.Format, texture.MipLevels, texture.ArrayLayers, texture.Usage };
            }

            if (value is IGraphicsTextureView view)
            {
                return new { Type = "TextureView", Texture = Value(view.Texture), Info = Value(view.Info) };
            }

            if (value is IGraphicsSampler sampler)
            {
                return Value(sampler.Desc);
            }

            if (value is Path2D path)
            {
                return Value(path.Segments);
            }

            if (value is IEnumerable items)
            {
                return items.Cast<object?>().Select(Value).ToArray();
            }

            var members = new SortedDictionary<string, object?> { ["Type"] = value.GetType().Name };
            foreach (System.Reflection.PropertyInfo property in value.GetType().GetProperties())
            {
                if (property.GetIndexParameters().Length == 0 && property.GetMethod?.IsStatic == false)
                {
                    members[property.Name] = Value(property.GetValue(value));
                }
            }

            foreach (System.Reflection.FieldInfo field in value.GetType().GetFields())
            {
                if (!field.IsStatic)
                {
                    members[field.Name] = Value(field.GetValue(value));
                }
            }

            return members;
        }
    }

    /// <inheritdoc/>
    public void BeginOpacityLayer(Rect2D bounds, float opacity) => BeginBlendLayer(bounds, opacity, CompositeMode2D.SrcOver);

    /// <inheritdoc/>
    public void BeginBlendLayer(Rect2D bounds, float opacity, CompositeMode2D mode)
    {
        RequireRecording();
        if (!float.IsFinite(opacity) || opacity < 0 || opacity > 1 || !Enum.IsDefined(mode))
        {
            throw new ArgumentOutOfRangeException(nameof(opacity));
        }

        var rectangle = new PathBuilder2D();
        rectangle.MoveTo(new(bounds.X, bounds.Y));
        rectangle.LineTo(new(bounds.X + bounds.Width, bounds.Y));
        rectangle.LineTo(new(bounds.X + bounds.Width, bounds.Y + bounds.Height));
        rectangle.LineTo(new(bounds.X, bounds.Y + bounds.Height));
        rectangle.Close();
        AddCommand(new BeginLayer(bounds, opacity, mode, State));
        _layers.Push(new(State, SaveDepth));
        State = new(State.Transform, new ClipStack2D([new(rectangle.Build(), State.Transform, FillRule2D.NonZero)]));
    }

    /// <inheritdoc/>
    public void EndOpacityLayer()
    {
        RequireRecording();
        if (!_layers.TryPeek(out LayerFrame? layer) || SaveDepth != layer.SaveDepth)
        {
            throw new InvalidOperationException("Layer scopes and their inner saves must be balanced.");
        }

        _layers.Pop();
        AddCommand(new EndLayer(layer.State));
        State = layer.State;
    }

    /// <summary>Applies a retained clip under the recorder's current placement without rasterization.</summary>
    /// <param name="path">The immutable clip path.</param>
    /// <param name="rule">The fill rule.</param>
    /// <param name="transform">The retained clip placement.</param>
    public void ApplyClip(Path2D path, FillRule2D rule, Matrix3x2 transform)
    {
        RequireRecording();
        State = State with { Clip = State.Clip.Add(new(path, transform * State.Transform, rule)) };
    }

    /// <summary>Completes an immutable snapshot for assertions on painter order, geometry, paint, transforms and clips.</summary>
    /// <returns>The commands emitted by the subject under test.</returns>
    public DrawList2D End() => CompleteRecording();

    /// <inheritdoc/>
    protected override void ValidateComplete()
    {
        if (_layers.Count != 0)
        {
            throw new InvalidOperationException("All layer scopes must be closed.");
        }
    }

    /// <inheritdoc/>
    protected override void ResetAdditionalState() => _layers.Clear();

    /// <summary>An isolated group begins at this exact painter-order position.</summary>
    /// <param name="Bounds">The logical content bounds.</param>
    /// <param name="Opacity">Opacity applied once to the completed group.</param>
    /// <param name="Mode">The operation against the completed backdrop.</param>
    /// <param name="State">The caller's transform and clip.</param>
    public sealed record BeginLayer(Rect2D Bounds, float Opacity, CompositeMode2D Mode, DrawingState2D State) : DrawingCommand2D(State);

    /// <summary>The isolated group completes before subsequent ordinary commands.</summary>
    /// <param name="State">The restored caller state.</param>
    public sealed record EndLayer(DrawingState2D State) : DrawingCommand2D(State);

    /// <summary>Borrowed scene-entry observation for upper-layer contract tests.</summary>
    public sealed record SceneEntry
    {
        private readonly DrawingSceneEntry2D _entry;

        internal SceneEntry(DrawingSceneEntry2D entry)
        {
            _entry = entry;
        }

        /// <summary>Gets the stable scene node.</summary>
        public DrawingNodeId2D Node => _entry.Node;

        /// <summary>Gets the borrowed recorded content.</summary>
        public DrawList2D Content => _entry.Content;

        /// <summary>Gets the placement transform.</summary>
        public Matrix3x2 Transform => _entry.Transform;

        /// <summary>Gets the inherited clip observations.</summary>
        public IReadOnlyList<SceneClip> Clips => _entry.Clips.Select(clip => new SceneClip(clip.Path, clip.Rule, clip.Transform, clip.DeviceSpace)).ToArray();

        /// <summary>Gets a value indicating whether the entry is visible.</summary>
        public bool Visible => _entry.Visible;

        /// <summary>Gets optional geometry bounds.</summary>
        public Rect2D? LocalGeometryBounds => _entry.LocalGeometryBounds;

        /// <summary>Gets an optional camera transform.</summary>
        public Matrix3x2? CameraTransform => _entry.CameraTransform;

        /// <summary>Gets optional geometry clipping.</summary>
        public Path2D? GeometryClip => _entry.GeometryClip;
    }

    /// <summary>Immutable clip observation with no renderer implementation types.</summary>
    /// <param name="Path">Borrowed clip geometry.</param>
    /// <param name="Rule">The clip fill rule.</param>
    /// <param name="Transform">The clip transform.</param>
    /// <param name="DeviceSpace">Whether the clip uses device coordinates.</param>
    public sealed record SceneClip(Path2D Path, FillRule2D Rule, Matrix3x2 Transform, bool DeviceSpace);

    private sealed record LayerFrame(DrawingState2D State, int SaveDepth);
}
