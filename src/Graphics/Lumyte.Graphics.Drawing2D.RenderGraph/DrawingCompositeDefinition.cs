using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.ImageEffects;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

internal sealed record DrawingCompositeDefinition(DrawingInstruction[] Instructions, Vector4[] Numeric, uint ClipRoot, ScissorRect Scissor, EffectPixelRect SourceBounds, EffectPixelRect OriginalBounds, bool HasOriginal, bool Replace, CompositeMode2D? BlendMode = null);
