using System.Numerics;
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Drawing2D;

internal sealed partial class FillMethodRenderer2D
{
    private readonly DrawingTilingOptions2D? _tiling;
    private Vector4[] _tileBounds = [];
    private DrawingScreenTilePlan2D? _tilePlan;
    private Matrix3x2 _tilePresentation;
    private ScissorRect? _tileClip;
    private bool _tilePlanValid;

    // Bound retained storage before the scene reserves this asset. A record
    // references at most 64 local tiles, or one shared range for larger bounds.
    private long TilePlanBudgetBytes
    {
        get
        {
            if (_tiling is null)
            {
                return 0;
            }

            long edge = _tiling.TileSizePixels;
            long screenTiles = ((_target.Description.Width + edge - 1) / edge) * ((_target.Description.Height + edge - 1) / edge);
            long references = _tileBounds.Length * 64L;
            return (_tileBounds.Length * 16L) + Math.Min(_tiling.MaxPlanBytes, 128 + (references * 32) + (Math.Min(screenTiles, references) * 128));
        }
    }

    private void ResetTilePlan(int shapes)
    {
        _tilePlan = null;
        _tilePlanValid = false;
        if (_tiling is not null && _tileBounds.Length != shapes)
        {
            _tileBounds = new Vector4[shapes];
        }
    }

    private void DrawCoverageResolve(IRenderEncoder render, uint first, uint count, CachedCoverage? cached = null)
    {
        EnsureTilePlan();
        ScissorRect clip = _presentationClip ?? new(0, 0, _target.Description.Width, _target.Description.Height);
        if (_tilePlan is null)
        {
            Emit(first, count);
            return;
        }

        foreach (DrawingScreenTilePlan2D.Span span in _tilePlan.Spans(first, count))
        {
            uint left = Math.Max(clip.X, span.Scissor.X), top = Math.Max(clip.Y, span.Scissor.Y);
            uint right = Math.Min(clip.X + clip.Width, span.Scissor.X + span.Scissor.Width);
            uint bottom = Math.Min(clip.Y + clip.Height, span.Scissor.Y + span.Scissor.Height);
            if (right > left && bottom > top)
            {
                render.SetScissor(new(left, top, right - left, bottom - top));
                Emit(span.First, span.Count);
            }
        }

        render.SetScissor(clip);
        void Emit(uint selectedFirst, uint selectedCount)
        {
            var args = new StrokeComputeResolveArguments2D(cached?.FrameRead ?? _resolveRef!, cached?.Read ?? _coverageReadRef!, new(_target.Description.Width, _target.Description.Height), selectedFirst, _presentation, cached is null ? 2048u : 0u);
            (cached?.Resolve ?? _resolveResources!).Draw(render, in args, 6, selectedCount);
        }
    }

    private void EnsureTilePlan()
    {
        if (_tiling is null || (_tilePlanValid && _tilePresentation == _presentation && _tileClip == _presentationClip))
        {
            return;
        }

        Vector2 clipLow = _presentationClip is { } clip ? new(clip.X, clip.Y) : Vector2.Zero;
        Vector2 clipHigh = _presentationClip is { } end ? new(end.X + end.Width, end.Y + end.Height) : new(_target.Description.Width, _target.Description.Height);
        for (int shape = 0; shape < _tileBounds.Length; shape++)
        {
            Vector4 box = _frameData[(shape * 7) + 2];
            if (box.Z <= 0 || box.W <= 0)
            {
                _tileBounds[shape] = default;
                continue;
            }

            var a = Vector2.Transform(new(box.X, box.Y), _presentation);
            var b = Vector2.Transform(new(box.X + box.Z, box.Y), _presentation);
            var c = Vector2.Transform(new(box.X, box.Y + box.W), _presentation);
            var d = Vector2.Transform(new(box.X + box.Z, box.Y + box.W), _presentation);
            var low = Vector2.Max(clipLow, Vector2.Min(Vector2.Min(a, b), Vector2.Min(c, d)));
            var high = Vector2.Min(clipHigh, Vector2.Max(Vector2.Max(a, b), Vector2.Max(c, d)));
            _tileBounds[shape] = high.X > low.X && high.Y > low.Y ? new(low.X, low.Y, high.X, high.Y) : default;
        }

        _tilePlan = _tiling.MaxPlanBytes < 128 ? null : DrawingScreenTilePlan2D.Build(_tileBounds, _target.Description.Width, _target.Description.Height, _tiling);
        _tilePresentation = _presentation;
        _tileClip = _presentationClip;
        _tilePlanValid = true;
    }
}
