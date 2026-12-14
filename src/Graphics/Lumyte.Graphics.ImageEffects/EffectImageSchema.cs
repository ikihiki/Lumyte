using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.ImageEffects;

/// <summary>Describes host-ready effect input metadata without an execution resource identity.</summary>
/// <param name="Bounds">The positive image rectangle.</param>
/// <param name="ColorSemantic">The linear interpretation.</param>
/// <param name="Description">The exact static texture contract.</param>
public readonly record struct EffectImageSchema(EffectPixelRect Bounds, EffectColorSemantic ColorSemantic, TextureDesc Description);
