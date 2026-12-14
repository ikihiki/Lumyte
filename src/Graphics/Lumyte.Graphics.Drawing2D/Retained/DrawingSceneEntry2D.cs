using System.Numerics;

namespace Lumyte.Graphics.Drawing2D;

internal readonly record struct DrawingSceneEntry2D(
    DrawingNodeId2D Node,
    DrawList2D Content,
    Matrix3x2 Transform,
    IReadOnlyList<DrawingSceneClip2D> Clips,
    ulong ContentRevision,
    ulong PropertyRevision,
    bool Visible = true,
    Rect2D? LocalGeometryBounds = null,
    Rect2D? ViewportBounds = null,
    Matrix3x2? LocalGeometryTransform = null,
    Matrix3x2? CameraTransform = null,
    Matrix3x2? ViewportTransform = null,
    Path2D? GeometryClip = null,
    FillRule2D GeometryClipRule = FillRule2D.NonZero,
    IReadOnlyList<DrawingSceneClip2D>? FixedGeometryClips = null,
    DrawingOffset2D? WorldOffset = null,
    DrawingCamera2D? ViewportCamera = null);
