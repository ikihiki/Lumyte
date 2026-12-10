using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Pipelines;

/// <summary>Resolves only a live pass's declared resources before recording, without exposing a command buffer.</summary>
public sealed class GraphicsPipelinePreparationContext
{
    private readonly CompiledGraphicsPipeline _plan;
    private readonly IReadOnlyList<GraphicsPipelinePass> _passes;
    private readonly IReadOnlyDictionary<GraphicsPipelinePass, GraphicsPipelineUse[]> _uses;
    private bool _active = true;

    internal GraphicsPipelinePreparationContext(CompiledGraphicsPipeline plan, IReadOnlyList<GraphicsPipelinePass> passes, IReadOnlyDictionary<GraphicsPipelinePass, GraphicsPipelineUse[]> uses)
    {
        (_plan, _passes, _uses) = (plan, passes, uses);
    }

    /// <summary>Gets immutable live execution identities in actual recording order.</summary>
    public IReadOnlyList<GraphicsPipelinePass> LivePasses => _passes;

    /// <summary>Resolves a texture declared by this live pass.</summary>
    /// <param name="pass">The exact live execution identity.</param>
    /// <param name="texture">A declared handle.</param>
    /// <returns>The borrowed allocation.</returns>
    public IGraphicsTexture GetTexture(GraphicsPipelinePass pass, GraphicsPipelineTexture texture)
    {
        Check(pass, texture, ResourceAccess.None);
        return (IGraphicsTexture)_plan.Resolve(texture);
    }

    /// <summary>Creates or reuses a plan-owned sampled view after checking this pass's sampled-read declaration.</summary>
    /// <param name="pass">The consuming live pass.</param>
    /// <param name="texture">The declared sampled handle.</param>
    /// <param name="desc">The selected view range.</param>
    /// <returns>A borrowed plan-owned view.</returns>
    public IGraphicsTextureView CreateTextureView(GraphicsPipelinePass pass, GraphicsPipelineTexture texture, TextureViewDesc? desc = null)
    {
        GraphicsPipelineUse use = Check(pass, texture, ResourceAccess.ShaderRead);
        if (use.State != TextureState.Sampled)
        {
            throw new ArgumentException("Sampled argument views require a Sampled declaration.", nameof(texture));
        }

        return _plan.CreateView(texture, desc, pass.InvocationIdentity, sampled: true);
    }

    /// <summary>Resolves a declared raw shader range source.</summary>
    /// <typeparam name="T">The unmanaged element type.</typeparam>
    /// <param name="pass">The consuming live pass.</param>
    /// <param name="buffer">The declared buffer.</param>
    /// <param name="access">Required shader descriptor accesses.</param>
    /// <returns>The borrowed allocation.</returns>
    public IGraphicsBuffer<T> GetBuffer<T>(GraphicsPipelinePass pass, GraphicsPipelineBuffer<T> buffer, ArgumentBufferAccess access = ArgumentBufferAccess.Read)
        where T : unmanaged
    {
        if (access is not (ArgumentBufferAccess.Read or ArgumentBufferAccess.Write or ArgumentBufferAccess.ReadWrite))
        {
            throw new ArgumentOutOfRangeException(nameof(access));
        }

        ResourceAccess required = ((access & ArgumentBufferAccess.Read) != 0 ? ResourceAccess.ShaderRead : 0) | ((access & ArgumentBufferAccess.Write) != 0 ? ResourceAccess.ShaderWrite : 0);
        Check(pass, buffer, required);
        return (IGraphicsBuffer<T>)_plan.Resolve(buffer);
    }

    /// <summary>Resolves declared device-memory shader data; upload initialization remains an explicit graph copy.</summary>
    /// <typeparam name="T">The logical shader-data type.</typeparam>
    /// <param name="pass">The consuming live pass.</param>
    /// <param name="buffer">The declared shader data.</param>
    /// <returns>The borrowed allocation.</returns>
    public IGraphicsShaderDataBuffer<T> GetShaderDataBuffer<T>(GraphicsPipelinePass pass, GraphicsPipelineShaderDataBuffer<T> buffer)
        where T : struct, IShaderArguments
    {
        Check(pass, buffer, ResourceAccess.ShaderRead);
        return (IGraphicsShaderDataBuffer<T>)_plan.Resolve(buffer);
    }

    /// <summary>Resolves a typed upload allocation declared for host initialization by this live pass.</summary>
    /// <typeparam name="T">The shader-data type.</typeparam>
    /// <param name="pass">The host-write producer.</param>
    /// <param name="buffer">The graph-owned upload handle.</param>
    /// <returns>The borrowed staging allocation; unmap before completing preparation.</returns>
    public IGraphicsShaderDataBuffer<T> GetUploadShaderDataBuffer<T>(GraphicsPipelinePass pass, GraphicsPipelineShaderDataBuffer<T> buffer)
        where T : struct, IShaderArguments
    {
        Check(pass, buffer, ResourceAccess.HostWrite);
        return buffer.Memory == MemoryPreference.Upload ? (IGraphicsShaderDataBuffer<T>)_plan.Resolve(buffer) : throw new ArgumentException("Storage is not Upload memory.", nameof(buffer));
    }

    /// <summary>Resolves raw Upload storage declared for host initialization.</summary>
    /// <typeparam name="T">The unmanaged element type.</typeparam>
    /// <param name="pass">The host-write producer.</param>
    /// <param name="buffer">The graph-owned upload handle.</param>
    /// <returns>The borrowed staging allocation.</returns>
    public IGraphicsBuffer<T> GetUploadBuffer<T>(GraphicsPipelinePass pass, GraphicsPipelineBuffer<T> buffer)
        where T : unmanaged
    {
        Check(pass, buffer, ResourceAccess.HostWrite);
        return buffer.Description.Memory == MemoryPreference.Upload ? (IGraphicsBuffer<T>)_plan.Resolve(buffer) : throw new ArgumentException("Storage is not Upload memory.", nameof(buffer));
    }

    /// <summary>Resolves an immutable sampler recipe registered by a live consumer.</summary>
    /// <param name="pass">The consuming live pass.</param>
    /// <param name="sampler">The exact declared sampler recipe.</param>
    /// <returns>The invocation-local prepared reference.</returns>
    public IGpuRef<IGraphicsSampler> GetGpuRef(GraphicsPipelinePass pass, SamplerDesc sampler)
    {
        GetUses(pass);
        return Lookup(pass).ResolvePreparedSampler(pass, sampler);
    }

    /// <summary>Resolves an already registered typed shader-data reference for transfer preparation.</summary>
    /// <typeparam name="T">The shader-data element type.</typeparam>
    /// <param name="pass">The consuming live pass.</param>
    /// <param name="buffer">The declared storage.</param>
    /// <param name="offset">The exact registered offset.</param>
    /// <param name="count">The exact registered count.</param>
    /// <returns>The invocation-local prepared reference.</returns>
    public IGpuRef<T> GetGpuRef<T>(GraphicsPipelinePass pass, GraphicsPipelineShaderDataBuffer<T> buffer, ulong offset = 0, ulong? count = null)
        where T : struct, IShaderArguments
    {
        Check(pass, buffer, ResourceAccess.ShaderRead);
        return Lookup(pass).ResolvePreparedBuffer<T>(pass, buffer, offset, count ?? buffer.Count);
    }

    /// <summary>Resolves an already registered raw shader reference during preparation.</summary>
    /// <typeparam name="T">The unmanaged element type.</typeparam>
    /// <param name="pass">The consuming live pass.</param>
    /// <param name="buffer">The declared storage.</param>
    /// <param name="offset">The exact registered offset.</param>
    /// <param name="count">The exact registered count.</param>
    /// <returns>The invocation-local prepared reference.</returns>
    public IGpuRef<T> GetGpuRef<T>(GraphicsPipelinePass pass, GraphicsPipelineBuffer<T> buffer, ulong offset = 0, ulong? count = null)
        where T : unmanaged
    {
        GraphicsPipelineUse declared = Check(pass, buffer, ResourceAccess.None);
        if ((declared.Scope.Access & (ResourceAccess.ShaderRead | ResourceAccess.ShaderWrite)) == 0)
        {
            throw new ArgumentException("A buffer reference requires a declared shader access.", nameof(buffer));
        }

        return Lookup(pass).ResolvePreparedBuffer<T>(pass, buffer, offset, count ?? buffer.Count);
    }

    /// <summary>Resolves a sampled reference registered by a fixed live declaration.</summary>
    /// <param name="pass">The consuming live pass.</param>
    /// <param name="texture">The sampled texture.</param>
    /// <param name="desc">The exact declared view.</param>
    /// <returns>The invocation-local prepared reference.</returns>
    public IGpuRef<IGraphicsTextureView> GetGpuRef(GraphicsPipelinePass pass, GraphicsPipelineTexture texture, TextureViewDesc? desc = null)
    {
        Check(pass, texture, ResourceAccess.ShaderRead);
        return Lookup(pass).ResolvePreparedTexture(pass, texture, desc);
    }

    internal IReadOnlyList<GraphicsPipelineUse> GetUses(GraphicsPipelinePass pass)
        => _active && _uses.TryGetValue(pass, out GraphicsPipelineUse[]? uses) ? Array.AsReadOnly(uses) : throw new InvalidOperationException("Pass declarations are unavailable.");

    internal IGraphicsSampler GetSampler(GraphicsPipelinePass pass, GraphicsPipelineSampler sampler)
    {
        Check(pass, sampler, ResourceAccess.ShaderRead);
        return (IGraphicsSampler)_plan.Resolve(sampler);
    }

    internal object Resolve(GraphicsPipelineResource resource) => _plan.Resolve(resource);

    internal bool IsGraphAllocation(object allocation) => _plan.ContainsAllocation(allocation);

    internal void CheckAllocation(GraphicsPipelinePass pass, object allocation, ResourceAccess required, bool sampled)
    {
        if (!_active || !_uses.TryGetValue(pass, out GraphicsPipelineUse[]? uses))
        {
            throw new InvalidOperationException("Preparation resolves only live compiled declarations.");
        }

        foreach (GraphicsPipelineUse use in uses)
        {
            if (ReferenceEquals(_plan.Resolve(use.Resource), allocation))
            {
                Check(pass, use.Resource, required);
                if (sampled && use.State != TextureState.Sampled)
                {
                    throw new ArgumentException("A sampled argument requires a Sampled pass declaration.", nameof(allocation));
                }

                return;
            }
        }

        throw new ArgumentException("The argument allocation was not declared by this pass.", nameof(allocation));
    }

    internal void Close() => _active = false;

    private PipelineBindingLookup Lookup(GraphicsPipelinePass pass) => _plan.ShaderResourceOwner(pass)?.Lookup(pass) ?? throw new InvalidOperationException("Shader registrations have not been prepared.");

    private GraphicsPipelineUse Check(GraphicsPipelinePass pass, GraphicsPipelineResource resource, ResourceAccess required)
    {
        ArgumentNullException.ThrowIfNull(pass);
        ArgumentNullException.ThrowIfNull(resource);
        if (!_active || !_uses.TryGetValue(pass, out GraphicsPipelineUse[]? uses))
        {
            throw new InvalidOperationException("Preparation resolves only live passes during its callback.");
        }

        GraphicsPipelineUse? match = uses.Where(use => ReferenceEquals(use.Resource, resource)).Cast<GraphicsPipelineUse?>().SingleOrDefault();
        if (match is not { } declared || (declared.Scope.Access & required) != required)
        {
            throw new ArgumentException("The shader resource access was not declared by this pass.", nameof(resource));
        }

        return declared;
    }
}
