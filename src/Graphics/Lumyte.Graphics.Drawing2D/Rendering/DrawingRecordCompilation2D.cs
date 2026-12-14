using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Drawing2D;

internal sealed class DrawingRecordCompilation2D(DrawingTargetInfo2D target, DrawingPageAnalysis2D[] pages, DrawingTextureSchema2D[] textures, SamplerDesc[] samplers)
{
    internal DrawingTargetInfo2D Target { get; } = DrawingRecordCompiler2D.CopyGeometry(target);

    internal DrawingPageAnalysis2D[] Pages { get; } = pages;

    internal IReadOnlyList<DrawingTextureSchema2D> Textures { get; } = Array.AsReadOnly(textures);

    internal IReadOnlyList<SamplerDesc> Samplers { get; } = Array.AsReadOnly(samplers);
}
