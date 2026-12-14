using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Pipelines;

// Assembly-private payload linkage. Eligibility and capacity still come from standard pass Use declarations.
internal static class PipelinePreparedPayloadExtensions
{
    internal static ShaderResources CreatePreparedPayload(this GraphicsPipelineBuilder graph) => PipelineShaderResourceOwner.Get(graph).CreateModule();

    internal static GraphicsPipelinePass AttachPreparedPayload(this GraphicsPipelinePass pass, ShaderResources resources)
    {
        PipelineShaderResourceOwner.Get(pass.Owner).Attach(pass, resources);
        return pass;
    }

    internal static void ConnectPreparedTexture(this GraphicsPipelineBuilder graph, ShaderResources resources, GraphicsPipelineTexture texture, Action<IGpuRef<IGraphicsTextureView>> resolved, TextureViewDesc? desc = null)
    {
        var owner = PipelineShaderResourceOwner.Get(graph);
        owner.ValidateModule(resources);
        resources.RegisterTexture(() => owner.Texture(resources, texture, desc), resolved);
    }

    internal static void ConnectPreparedBuffer<T>(this GraphicsPipelineBuilder graph, ShaderResources resources, GraphicsPipelineBuffer<T> buffer, ulong offset, ulong count, Action<IGpuRef<T>> resolved, ArgumentBufferAccess access = ArgumentBufferAccess.Read)
        where T : unmanaged
    {
        var owner = PipelineShaderResourceOwner.Get(graph);
        owner.ValidateModule(resources);
        resources.RegisterBuffer(() => owner.Buffer(resources, buffer, access).SliceElements(offset, count), resolved, access);
    }

    internal static void ConnectPreparedBuffer<T>(this GraphicsPipelineBuilder graph, ShaderResources resources, GraphicsPipelineShaderDataBuffer<T> buffer, ulong offset, ulong count, Action<IGpuRef<T>> resolved)
        where T : struct, IShaderArguments
    {
        var owner = PipelineShaderResourceOwner.Get(graph);
        owner.ValidateModule(resources);
        resources.RegisterShaderData(() => owner.Buffer(resources, buffer).SliceElements(offset, count), resolved);
    }

    internal static IGraphicsSampler GetPreparedSampler(this GraphicsPipelineBuilder graph, SamplerDesc desc) => PipelineShaderResourceOwner.Get(graph).Sampler(desc);
}
