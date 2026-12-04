using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.ImageEffects;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

internal sealed record GraphImageSource2D(GraphicsPipelineTexture Texture, TextureDesc Description, EffectPixelRect Bounds);
