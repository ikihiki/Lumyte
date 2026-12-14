using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Drawing2D;

/// <summary>A native-independent sampled texture slot discovered by fixed drawing analysis.</summary>
/// <param name="Texture">The exact allocation descriptor required on every invocation.</param>
/// <param name="View">The normalized immutable sampled-view recipe.</param>
internal sealed record DrawingTextureSchema2D(TextureDesc Texture, TextureViewDesc View);
