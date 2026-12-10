using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Pipelines;

internal static class GraphicsPipelineValidation
{
    internal const ResourceAccess Writes = ResourceAccess.HostWrite | ResourceAccess.CopyWrite | ResourceAccess.ShaderWrite | ResourceAccess.ColorWrite | ResourceAccess.DepthStencilWrite;

    internal static bool IsWrite(BarrierScope scope) => (scope.Access & Writes) != 0;

    internal static void Scope(BarrierScope scope, bool required)
    {
        const ResourceAccess Reads = ResourceAccess.HostRead | ResourceAccess.CopyRead | ResourceAccess.ShaderRead | ResourceAccess.ColorRead | ResourceAccess.DepthStencilRead | ResourceAccess.IndexRead | ResourceAccess.IndirectRead;
        if ((scope.Stages & ~(PipelineStage.AllCommands | PipelineStage.Host)) != 0 ||
            (scope.Access & ~(Reads | Writes)) != 0 || (required && scope.Access == ResourceAccess.None))
        {
            throw new ArgumentException("Unknown or empty resource access.");
        }

        Check(scope, ResourceAccess.HostRead | ResourceAccess.HostWrite, PipelineStage.Host);
        Check(scope, ResourceAccess.CopyRead | ResourceAccess.CopyWrite, PipelineStage.Copy);
        Check(scope, ResourceAccess.ShaderRead | ResourceAccess.ShaderWrite, PipelineStage.VertexShader | PipelineStage.FragmentShader | PipelineStage.ComputeShader);
        Check(scope, ResourceAccess.ColorRead | ResourceAccess.ColorWrite, PipelineStage.ColorOutput);
        Check(scope, ResourceAccess.DepthStencilRead | ResourceAccess.DepthStencilWrite, PipelineStage.DepthStencil);
        Check(scope, ResourceAccess.IndexRead, PipelineStage.IndexInput);
        Check(scope, ResourceAccess.IndirectRead, PipelineStage.DrawIndirect);
    }

    internal static void PassTextureState(TextureState state)
    {
        if (state is TextureState.Undefined or TextureState.Present)
        {
            throw new ArgumentException("A pass must declare a defined texture state.", nameof(state));
        }
    }

    internal static void TextureBindingState(TextureState state, BarrierScope scope)
    {
        if (state != TextureState.Sampled || (scope.Access & ResourceAccess.ShaderRead) == 0)
        {
            throw new ArgumentException("Exact argument views require sampled shader-read access.");
        }
    }

    internal static void TexturePass(TextureDesc description, TextureState state, BarrierScope scope, bool discard)
    {
        PassTextureState(state);

        Scope(scope, required: true);
        ValidateTextureState(description.Format, description.Usage, true, state, scope);
        Discard(scope, discard);
    }

    internal static void TextureViewPass(TextureDesc description, BarrierScope scope)
    {
        TextureBindingState(TextureState.Sampled, scope);

        Scope(scope, required: true);
        ValidateTextureState(description.Format, description.Usage, true, Lumyte.Graphics.Abstractions.TextureState.Sampled, scope);
    }

    internal static void Discard(BarrierScope scope, bool discard)
    {
        if (discard && (!IsWrite(scope) || (scope.Access & ~Writes) != 0))
        {
            throw new ArgumentException("Discard requires write-only access and overwrites the entire allocation.", nameof(discard));
        }
    }

    internal static void ValidateTextureState(TextureFormat format, TextureUsage permittedUsage, bool transient, TextureState state, BarrierScope scope)
    {
        bool depth = format is TextureFormat.Depth32Float or TextureFormat.Depth24Stencil8;
        (TextureUsage usage, ResourceAccess access) = state switch
        {
            TextureState.Undefined => ((TextureUsage)0, ResourceAccess.None),
            TextureState.CopySource => (TextureUsage.CopySource, ResourceAccess.CopyRead),
            TextureState.CopyDestination => (TextureUsage.CopyDestination, ResourceAccess.CopyWrite),
            TextureState.Sampled => (TextureUsage.Sampled, ResourceAccess.ShaderRead),
            TextureState.ColorAttachment when !depth => (TextureUsage.RenderAttachment, ResourceAccess.ColorRead | ResourceAccess.ColorWrite),
            TextureState.DepthStencilAttachment when depth => (TextureUsage.RenderAttachment, ResourceAccess.DepthStencilRead | ResourceAccess.DepthStencilWrite),
            TextureState.Present when !transient => ((TextureUsage)0, ResourceAccess.None),
            _ => throw new ArgumentException("Invalid texture state or format."),
        };
        if ((permittedUsage & usage) != usage || (scope.Access & ~access) != 0)
        {
            throw new ArgumentException("Texture usage or access conflicts with its state.");
        }
    }

    internal static void BufferRange(ulong offset, ulong count, ulong total)
    {
        if (count == 0 || offset > total || count > total - offset)
        {
            throw new ArgumentOutOfRangeException(nameof(count));
        }
    }

    internal static void WholeDiscard(ulong offset, ulong count, ulong total, bool discard)
    {
        if (discard && (offset != 0 || count != total))
        {
            throw new ArgumentException("Discard requires the entire buffer.");
        }
    }

    internal static void BufferAccess(BufferUsage usage, MemoryPreference memory, BarrierScope scope)
    {
        ResourceAccess access = scope.Access;
        if (((access & ResourceAccess.CopyRead) != 0 && (usage & BufferUsage.CopySource) == 0) ||
            ((access & ResourceAccess.CopyWrite) != 0 && (usage & BufferUsage.CopyDestination) == 0) ||
            ((access & ResourceAccess.ShaderRead) != 0 && (usage & BufferUsage.ShaderRead) == 0) ||
            ((access & ResourceAccess.ShaderWrite) != 0 && (usage & BufferUsage.ShaderWrite) == 0) ||
            ((access & ResourceAccess.IndexRead) != 0 && (usage & BufferUsage.Index) == 0) ||
            ((access & ResourceAccess.IndirectRead) != 0 && (usage & BufferUsage.Indirect) == 0) ||
            ((access & ResourceAccess.HostWrite) != 0 && memory != MemoryPreference.Upload) ||
            ((access & ResourceAccess.HostRead) != 0 && memory != MemoryPreference.Readback) ||
            (access & (ResourceAccess.ColorRead | ResourceAccess.ColorWrite | ResourceAccess.DepthStencilRead | ResourceAccess.DepthStencilWrite)) != 0)
        {
            throw new ArgumentException("Buffer usage or memory conflicts with its access.");
        }
    }

    internal static void ShaderDataAccess(MemoryPreference memory, BarrierScope scope)
    {
        ResourceAccess allowed = memory == MemoryPreference.Upload
            ? ResourceAccess.HostWrite | ResourceAccess.CopyRead
            : ResourceAccess.CopyWrite | ResourceAccess.ShaderRead;
        if ((scope.Access & ~allowed) != 0)
        {
            throw new ArgumentException("Shader data access conflicts with its memory preference.");
        }
    }

    private static void Check(BarrierScope scope, ResourceAccess access, PipelineStage stages)
    {
        if ((scope.Access & access) != 0 && (scope.Stages & stages) == 0)
        {
            throw new ArgumentException("Resource access does not match its pipeline stages.");
        }
    }
}
