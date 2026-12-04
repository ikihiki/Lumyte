using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.ImageEffects;

/// <summary>A definition-local image schema, containing no native or graph-local execution handle.</summary>
/// <param name="Texture">The immutable texture symbol.</param>
/// <param name="Bounds">The specialized image bounds.</param>
/// <param name="ColorSemantic">The specialized linear interpretation.</param>
public readonly record struct EffectTemplateImage(GraphicsTemplateTexture Texture, EffectPixelRect Bounds, EffectColorSemantic ColorSemantic);
