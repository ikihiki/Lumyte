using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Direct3D12;

// Formats use four-bit enum values, with count and optional depth presence in separate lanes.
internal readonly record struct PipelineVariantKey(RenderStateKey State, ulong Formats)
{
    internal static PipelineVariantKey Create(in RenderStateKey state, ReadOnlySpan<TextureFormat> formats, TextureFormat? depth)
    {
        if (formats.Length > RenderStateKey.MaxColorTargets)
        {
            throw new NotSupportedException("Direct3D 12 supports at most eight color attachments.");
        }

        ulong packed = (ulong)formats.Length << 32;
        for (int i = 0; i < formats.Length; i++)
        {
            packed |= (ulong)RenderStateKey.Pack((uint)formats[i], 4) << (i * 4);
        }

        if (depth is { } value)
        {
            packed |= ((ulong)RenderStateKey.Pack((uint)value, 4) | 16ul) << 36;
        }

        return new(state, packed);
    }
}
