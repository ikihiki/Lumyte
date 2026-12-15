using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.UI.Windowing;

namespace Lumyte.UI.Application;

/// <summary>Captures placement values while sharing retained surface content.</summary>
internal sealed partial class UiHostedDrawingSource
{
    private ulong? _retainedGeneration;

    internal DrawingSnapshot2D RecordRetainedFrame(ulong graphicsGeneration, bool imageLayers = true)
    {
        BeginFrame();
        try
        {
            if (_retainedGeneration != graphicsGeneration)
            {
                foreach (Presentation presentation in _presentations)
                {
                    presentation.Drawing?.Dispose();
                    presentation.Drawing = null;
                }

                _retainedGeneration = graphicsGeneration;
            }

            FrameItem[] items = PrepareFrame();
            var entries = new List<DrawingSceneEntry2D>();
            foreach (FrameItem item in items)
            {
                Presentation presentation = item.Presentation;
                UiWindowPresentationView view = item.View;
                if (!view.IsVisible)
                {
                    _current.Views.Add(presentation, new(view));
                    continue;
                }

                (presentation.Surface.VisualHost as UiVisualCoordinator)?.BeginRecord();
                presentation.Drawing ??= presentation.Surface.CreateDrawingScene();
                presentation.Drawing.UpdatePrepared(imageLayers);
                using DrawingSceneReadLease2D source = presentation.Drawing.Scene.Borrow();
                var scale = Matrix3x2.CreateScale(view.Scale);
                Matrix3x2 placement = Matrix3x2.CreateTranslation(view.BoundsInPresentation.X, view.BoundsInPresentation.Y) * scale;
                if (presentation.DrawingClip != view.ClipInPresentation)
                {
                    Rect2D clip = view.ClipInPresentation;
                    var path = new PathBuilder2D();
                    path.MoveTo(new(clip.X, clip.Y));
                    path.LineTo(new(clip.X + clip.Width, clip.Y));
                    path.LineTo(new(clip.X + clip.Width, clip.Y + clip.Height));
                    path.LineTo(new(clip.X, clip.Y + clip.Height));
                    path.Close();
                    presentation.DrawingClipPath = path.Build();
                    presentation.DrawingClip = clip;
                }

                foreach (DrawingSceneEntry2D entry in ((IDrawingSceneSource2D)source).Entries)
                {
                    DrawingSceneClip2D[] clips = [new(presentation.DrawingClipPath!, FillRule2D.NonZero, scale),
                        .. entry.Clips.Select(clip => clip with { Transform = clip.Transform * placement })];
                    Matrix3x2 transform = entry.Transform * placement;
                    entries.Add(entry with
                    {
                        Transform = transform,
                        Clips = clips,
                        CameraTransform = entry.CameraTransform is { } camera ? camera * placement : null,
                        ViewportTransform = entry.ViewportTransform is { } viewport ? viewport * placement : null,
                        FixedGeometryClips = entry.FixedGeometryClips is { } fixedClips
                            ? [new(presentation.DrawingClipPath!, FillRule2D.NonZero, scale), .. fixedClips.Select(clip => clip with { Transform = clip.Transform * placement })]
                            : null,
                    });
                    if (entry.Visible && presentation.Drawing.ImageLayers.TryGetValue(entry.Node, out IUiImageLayerSource? layer))
                    {
                        _current.Layers.Add(new(layer, entries.Count, transform, LayerClip(clips)));
                    }
                }

                CapturePresentation(presentation, view);
            }

            // No mutable scene or UI reference crosses the asynchronous driver boundary.
            // Only placement metadata is copied; commands and normalized pages remain shared.
            return new DrawingSnapshot2D(0, entries.ToArray());
        }
        catch
        {
            CompleteFrame(false);
            throw;
        }
    }

    // Retained UI placement clips and window clips are axis-aligned rectangles.
    private static Rect2D LayerClip(DrawingSceneClip2D[] clips)
    {
        float left = 0, top = 0, right = float.MaxValue, bottom = float.MaxValue;
        foreach (DrawingSceneClip2D clip in clips)
        {
            Rect2D bounds = clip.Path.ControlBounds;
            var start = Vector2.Transform(new(bounds.X, bounds.Y), clip.Transform);
            var end = Vector2.Transform(new(bounds.X + bounds.Width, bounds.Y + bounds.Height), clip.Transform);
            left = Math.Max(left, start.X);
            top = Math.Max(top, start.Y);
            right = Math.Min(right, end.X);
            bottom = Math.Min(bottom, end.Y);
        }

        return new(left, top, Math.Max(0, right - left), Math.Max(0, bottom - top));
    }

    internal readonly record struct LayerPlacement(IUiImageLayerSource Source, int Index, Matrix3x2 Transform, Rect2D Clip);
}
