using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Mathematics.Colors;

namespace Lumyte.Graphics.Drawing2D;

/// <summary>Stores detached builtin geometry, clip and paint streams and symbolic external resource schemas.</summary>
/// <remarks>Contains no source draw list, native resource, device, argument owner or preparation context.</remarks>
public sealed class DrawingPipelineAnalysis2D
{
    private DrawingPipelineAnalysis2D(DrawingTargetInfo2D target, DrawingPageAnalysis2D[] pages, DrawingTextureSchema2D[] textures, SamplerDesc[] samplers)
    {
        Target = target with { Description = target.Description with { } };
        Pages = pages;
        Textures = Array.AsReadOnly(textures);
        Samplers = Array.AsReadOnly(samplers);
    }

    /// <summary>Gets the immutable target geometry and initial attachment contract.</summary>
    public DrawingTargetInfo2D Target { get; }

    /// <summary>Gets the exact sampled slots in first-use order, bound explicitly for every invocation.</summary>
    public IReadOnlyList<DrawingTextureSchema2D> Textures { get; }

    /// <summary>Gets the immutable sampler recipes in first-use order.</summary>
    public IReadOnlyList<SamplerDesc> Samplers { get; }

    /// <summary>Gets the analyzed painter-ordered page count.</summary>
    public int PageCount => Pages.Length;

    internal DrawingPageAnalysis2D[] Pages { get; }

    /// <summary>Runs the builtin CPU algorithms without allocating or retaining native resources.</summary>
    /// <param name="list">The source CPU recording, borrowed only during analysis.</param>
    /// <param name="target">The fixed geometry and attachment contract.</param>
    /// <param name="capabilities">The immutable binding and buffer limits to specialize against.</param>
    /// <param name="cancellationToken">Cancels analysis before any graph is mutated.</param>
    /// <param name="inputDiscovered">Visits a borrowed source view at first symbolic use; never retained by the result.</param>
    /// <returns>The detached reusable stream and resource schemas.</returns>
    public static DrawingPipelineAnalysis2D Analyze(DrawList2D list, DrawingTargetInfo2D target, DeviceCaps capabilities, CancellationToken cancellationToken = default, Action<int, IGraphicsTextureView>? inputDiscovered = null)
    {
        ArgumentNullException.ThrowIfNull(list);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(capabilities);
        ValidateTarget(target);

        var textureIndices = new Dictionary<IGraphicsTextureView, int>(ReferenceEqualityComparer.Instance);
        var samplerIndices = new Dictionary<IGraphicsSampler, int>(ReferenceEqualityComparer.Instance);
        var textures = new List<DrawingTextureSchema2D>();
        var samplers = new List<SamplerDesc>();
        int Texture(IGraphicsTextureView view)
        {
            if (textureIndices.TryGetValue(view, out int existing))
            {
                return existing;
            }

            IGraphicsTexture source = view.Texture;
            TextureViewInfo info = view.Info;
            int index = textures.Count;
            textures.Add(new(
                new() { Width = source.Width, Height = source.Height, MipLevels = source.MipLevels, ArrayLayers = source.ArrayLayers, Format = source.Format, Usage = source.Usage },
                new() { Dimension = info.Dimension, BaseMipLevel = info.BaseMipLevel, MipLevelCount = info.MipLevelCount, BaseArrayLayer = info.BaseArrayLayer, ArrayLayerCount = info.ArrayLayerCount }));
            textureIndices.Add(view, index);
            inputDiscovered?.Invoke(index, view);
            return index;
        }

        int Sampler(IGraphicsSampler sampler)
        {
            if (samplerIndices.TryGetValue(sampler, out int existing))
            {
                return existing;
            }

            int index = samplers.Count;
            samplers.Add(sampler.Desc with { });
            samplerIndices.Add(sampler, index);
            return index;
        }

        var clips = new ClipNormalizationCache2D(target);
        var pages = new List<DrawingPageAnalysis2D>();
        var page = new DrawRecordPage2D();
        var views = new HashSet<IGraphicsTextureView>(ReferenceEqualityComparer.Instance);
        var selectedSamplers = new HashSet<IGraphicsSampler>(ReferenceEqualityComparer.Instance);
        ArgumentTableBindingLimits limits = capabilities.ArgumentTableBindingLimits;
        ulong maximum = capabilities.MaxStorageBufferBindingSize == 0 ? capabilities.MaxBufferSize : Math.Min(capabilities.MaxBufferSize, capabilities.MaxStorageBufferBindingSize);
        maximum = Math.Min(Math.Min(maximum, limits.MaximumBufferRangeBytes), int.MaxValue);
        bool Fits(DrawingProgram2D? program, uint root, NormalizedClip2D clip, SRgba<float> color)
        {
            if (!page.FitsAddition(program, root, clip, color, maximum, out uint buffers, out bool nearest))
            {
                return false;
            }

            uint viewCount = checked((uint)(program is null ? views.Count : views.Union(program.Views, ReferenceEqualityComparer.Instance).Count()));
            uint samplerCount = checked((uint)(program is null ? selectedSamplers.Count : selectedSamplers.Union(program.Samplers, ReferenceEqualityComparer.Instance).Count()) + (nearest ? 1u : 0u));
            uint textureBindings = Math.Max(viewCount, limits.MinimumTextureBindings);
            uint samplerBindings = Math.Max(samplerCount, limits.MinimumSamplerBindings);
            ulong combined = limits.ReservedBindings + limits.ColorAttachmentBindingWeight + ((ulong)textureBindings * limits.TextureBindingWeight) + ((ulong)samplerBindings * limits.SamplerBindingWeight) + ((ulong)buffers * limits.BufferBindingWeight);
            return viewCount <= limits.TextureSlots && textureBindings <= limits.TexturesPerDraw && samplerCount <= limits.SamplerSlots && samplerBindings <= limits.SamplersPerDraw
                && Math.Min(limits.BufferSlots, limits.BuffersPerDraw) >= buffers && combined <= limits.CombinedBindings;
        }

        void Flush()
        {
            if (page.Records.Count != 0)
            {
                pages.Add(page.Snapshot(Texture, Sampler));
            }

            page = new();
            views.Clear();
            selectedSamplers.Clear();
        }

        foreach (DrawingCommand2D command in list.Commands)
        {
            cancellationToken.ThrowIfCancellationRequested();
            NormalizedClip2D clip = clips.Get(command.State.Clip, Matrix3x2.Identity, command.State.Clip.Elements);
            if (clip.Kind == NormalizedClipKind2D.Empty)
            {
                continue;
            }

            if (DrawRecordPage2D.TrySimple(command, target, clip, out DrawRecord2D simple, out SRgba<float> color))
            {
                if (simple.Kind == 0)
                {
                    continue;
                }

                if (!Fits(null, 0, clip, color))
                {
                    Flush();
                }

                if (!Fits(null, 0, clip, color))
                {
                    throw new NotSupportedException("A single draw exceeds the fixed-record stream and resource budget.");
                }

                page.AddSimple(simple, color, clip);
                continue;
            }

            var program = new DrawingProgram2D(null, target, clips, recordLowering: true);
            uint root = program.Compile(command);
            program.ValidateFiniteData();
            DrawingInstruction terminal = program.Instructions[(int)root];
            if (terminal.Kind is 16 or 17)
            {
                terminal = program.Instructions[(int)terminal.First];
            }

            if (terminal.Kind != 11 || (command is not DrawPaintGraphCommand2D && program.Instructions[(int)terminal.First].Kind == 0))
            {
                continue;
            }

            ScissorRect bounds = DrawingBounds2D.GetScissor(command, null, target, null, false, false, program.Clip?.Bounds);
            if (bounds.Width == 0 || bounds.Height == 0)
            {
                continue;
            }

            if (!Fits(program, root, clip, default))
            {
                Flush();
            }

            if (!Fits(program, root, clip, default))
            {
                throw new NotSupportedException("A single draw exceeds the fixed-record stream and resource budget.");
            }

            page.Add(command, program, root, bounds, clip);
            views.UnionWith(program.Views);
            selectedSamplers.UnionWith(program.Samplers);
        }

        Flush();
        cancellationToken.ThrowIfCancellationRequested();
        return new(target, pages.ToArray(), textures.ToArray(), samplers.ToArray());
    }

    internal static void ValidateTarget(DrawingTargetInfo2D target)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(target.Description);
        TextureDesc description = target.Description;
        if (description.Width == 0 || description.Height == 0 || description.MipLevels != 1 || description.ArrayLayers != 1
            || (description.Usage & TextureUsage.RenderAttachment) == 0 || description.Format is not (TextureFormat.Rgba8Srgb or TextureFormat.Rgba16Float)
            || !float.IsFinite(target.PixelScale) || target.PixelScale <= 0 || !float.IsFinite(target.PixelOrigin.X) || !float.IsFinite(target.PixelOrigin.Y)
            || MathF.Truncate(target.PixelOrigin.X) != target.PixelOrigin.X || MathF.Truncate(target.PixelOrigin.Y) != target.PixelOrigin.Y
            || target.PixelOrigin.X < int.MinValue || (double)target.PixelOrigin.X > int.MaxValue || target.PixelOrigin.Y < int.MinValue || (double)target.PixelOrigin.Y > int.MaxValue
            || !Enum.IsDefined(target.LoadOp))
        {
            throw new ArgumentException("Drawing requires a valid finite single-layer display-linear attachment geometry.", nameof(target));
        }

        _ = checked((int)target.PixelOrigin.X + (int)description.Width);
        _ = checked((int)target.PixelOrigin.Y + (int)description.Height);
    }
}
