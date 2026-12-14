namespace Lumyte.Graphics.Drawing2D.RenderGraph;

internal sealed record DrawingComponentScene2D(DrawingScene2D Scene, IReadOnlyList<DrawingSceneEntry2D> Entries);
