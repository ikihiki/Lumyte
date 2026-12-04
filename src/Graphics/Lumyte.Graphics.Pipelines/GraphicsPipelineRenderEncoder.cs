using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Shared;

namespace Lumyte.Graphics.Pipelines;

/// <summary>Records graph shader operations within one callback-scoped render pass.</summary>
public sealed class GraphicsPipelineRenderEncoder : IDisposable
{
    private readonly GraphicsPipelineContext _context;
    private readonly IRenderEncoder _native;
    private readonly IReadOnlyList<GraphicsPipelineTexture> _colorAttachments;
    private readonly GraphicsPipelineTexture? _depthAttachment;
    private readonly Func<IShaderReferenceMetadata, Action<IReadOnlyCollection<IShaderReference>>?>? _prepareArguments;
    private IGraphicsPipeline? _pipeline;
    private IReadOnlyList<ShaderResources>? _arguments;
    private bool _hasArguments;
    private object? _argumentPipeline;
    private bool _ended;
    private IReadOnlyList<ShaderResources>? _pendingResources;
    private bool _settingArguments;

    internal GraphicsPipelineRenderEncoder(GraphicsPipelineContext context, IRenderEncoder native, GraphicsPipelineTexture[] colorAttachments, GraphicsPipelineTexture? depthAttachment)
    {
        _context = context;
        _native = native;
        _prepareArguments = context.ValidationEnabled ? PrepareArguments : null;
        _colorAttachments = Array.AsReadOnly((GraphicsPipelineTexture[])colorAttachments.Clone());
        _depthAttachment = depthAttachment;
    }

    /// <summary>Selects the graphics pipeline.</summary>
    /// <param name="pipeline">The pipeline value.</param>
    public void SetPipeline(IGraphicsPipeline pipeline)
    {
        EnsureActive();
        ArgumentNullException.ThrowIfNull(pipeline);
        _native.SetPipeline(pipeline);
        _pipeline = pipeline;
    }

    /// <summary>Snapshots validated draw state.</summary>
    /// <param name="state">The state value.</param>
    public void SetRenderState(GraphicsRenderStateDesc state)
    {
        EnsureActive();
        _native.SetRenderState(state);
    }

    /// <summary>Sets the viewport.</summary>
    /// <param name="viewport">The viewport value.</param>
    public void SetViewport(Viewport viewport)
    {
        EnsureActive();
        _native.SetViewport(viewport);
    }

    /// <summary>Sets the scissor rectangle.</summary>
    /// <param name="scissor">The scissor value.</param>
    public void SetScissor(ScissorRect scissor)
    {
        EnsureActive();
        _native.SetScissor(scissor);
    }

    /// <summary>Sets blend constants.</summary>
    /// <param name="value">The value value.</param>
    public void SetBlendConstant(BlendConstant value)
    {
        EnsureActive();
        _native.SetBlendConstant(value);
    }

    /// <summary>Sets the stencil reference.</summary>
    /// <param name="reference">The reference value.</param>
    public void SetStencilReference(uint reference)
    {
        EnsureActive();
        _native.SetStencilReference(reference);
    }

    /// <summary>Selects a native sixteen-bit index range.</summary>
    /// <param name="indices">The indices value.</param>
    public void SetIndexBuffer(BufferSlice<ushort> indices)
    {
        EnsureActive();
        _native.SetIndexBuffer(indices);
    }

    /// <summary>Selects a native thirty-two-bit index range.</summary>
    /// <param name="indices">The indices value.</param>
    public void SetIndexBuffer(BufferSlice<uint> indices)
    {
        EnsureActive();
        _native.SetIndexBuffer(indices);
    }

    /// <summary>Captures ordinary application arguments once and infers their predeclared resource group.</summary>
    /// <typeparam name="T">The existing application argument type and its ordinary shader codec.</typeparam>
    /// <param name="arguments">The application values, copied through their codec.</param>
    public void SetArguments<T>(in T arguments)
        where T : struct, IShaderArguments
    {
        EnsureActive();
        if (_pipeline is null)
        {
            throw new InvalidOperationException("Select a pipeline before setting its arguments.");
        }

        _settingArguments = true;
        bool validationInstalled = false;
        try
        {
            _pendingResources = _context.DeclaredArguments(_colorAttachments, graphics: true);
            if (_pendingResources is { } resources)
            {
                _context.BindResources(resources, _native, _colorAttachments);
            }

            if (_prepareArguments is not null)
            {
                _native.SetArgumentValidation(_prepareArguments);
                validationInstalled = true;
            }

            _native.SetArguments(in arguments);
            _arguments = _pendingResources;
            _hasArguments = true;
            _argumentPipeline = _pipeline;
        }
        finally
        {
            try
            {
                if (validationInstalled)
                {
                    _native.SetArgumentValidation(null);
                }
            }
            finally
            {
                _pendingResources = null;
                _settingArguments = false;
            }
        }
    }

    /// <summary>Snapshots an ordinary unmanaged root with the existing graph declaration rules.</summary>
    /// <typeparam name="T">The unmanaged argument type.</typeparam>
    /// <param name="arguments">The C# value to copy without conversion.</param>
    /// <param name="rootParameter">The logical root parameter name.</param>
    /// <param name="shaderTypeName">The shader structure name, or the C# type name.</param>
    public void SetArguments<T>(in T arguments, string rootParameter = "arguments", string? shaderTypeName = null)
        where T : unmanaged
    {
        EnsureActive();
        if (_pipeline is null)
        {
            throw new InvalidOperationException("Select a pipeline before setting its arguments.");
        }

        _settingArguments = true;
        bool validationInstalled = false;
        try
        {
            _pendingResources = _context.DeclaredArguments(_colorAttachments, graphics: true);
            if (_pendingResources is { } resources)
            {
                _context.BindResources(resources, _native, _colorAttachments);
            }

            if (_prepareArguments is not null)
            {
                _native.SetArgumentValidation(_prepareArguments);
                validationInstalled = true;
            }

            _native.SetArguments(in arguments, rootParameter, shaderTypeName);
            _arguments = _pendingResources;
            _hasArguments = true;
            _argumentPipeline = _pipeline;
        }
        finally
        {
            try
            {
                if (validationInstalled)
                {
                    _native.SetArgumentValidation(null);
                }
            }
            finally
            {
                _pendingResources = null;
                _settingArguments = false;
            }
        }
    }

    /// <summary>Records Draw with the previously selected arguments.</summary>
    /// <param name="vertexCount">The vertexCount value.</param>
    /// <param name="instanceCount">The instanceCount value.</param>
    /// <param name="firstVertex">The firstVertex value.</param>
    /// <param name="firstInstance">The firstInstance value.</param>
    public void Draw(uint vertexCount, uint instanceCount = 1, uint firstVertex = 0, uint firstInstance = 0)
    {
        ValidateExecution();
        _native.Draw(vertexCount, instanceCount, firstVertex, firstInstance);
    }

    /// <summary>Records DrawIndexed with the previously selected arguments.</summary>
    /// <param name="indexCount">The indexCount value.</param>
    /// <param name="instanceCount">The instanceCount value.</param>
    /// <param name="firstIndex">The firstIndex value.</param>
    /// <param name="baseVertex">The baseVertex value.</param>
    /// <param name="firstInstance">The firstInstance value.</param>
    public void DrawIndexed(uint indexCount, uint instanceCount = 1, uint firstIndex = 0, int baseVertex = 0, uint firstInstance = 0)
    {
        ValidateExecution();
        _native.DrawIndexed(indexCount, instanceCount, firstIndex, baseVertex, firstInstance);
    }

    /// <summary>Records DrawIndirect with the previously selected arguments.</summary>
    /// <param name="arguments">The arguments value.</param>
    public void DrawIndirect(BufferSlice<DrawIndirectArguments> arguments)
    {
        ValidateExecution();
        _native.DrawIndirect(arguments);
    }

    /// <summary>Records DrawIndexedIndirect with the previously selected arguments.</summary>
    /// <param name="arguments">The arguments value.</param>
    public void DrawIndexedIndirect(BufferSlice<DrawIndexedIndirectArguments> arguments)
    {
        ValidateExecution();
        _native.DrawIndexedIndirect(arguments);
    }

    /// <summary>Ends this pass once without submitting or releasing GPU resources.</summary>
    public void End()
    {
        EnsureActive();
        _ended = true;
        try
        {
            _native.End();
        }
        finally
        {
            _context.EncoderEnded(this);
        }
    }

    /// <summary>Ends this pass if it has not already ended.</summary>
    public void Dispose()
    {
        if (!_ended)
        {
            try
            {
                End();
            }
            catch (Exception cleanupError)
            {
                _context.DeferEncoderCleanup(cleanupError);
            }
        }
    }

    private Action<IReadOnlyCollection<IShaderReference>>? PrepareArguments(IShaderReferenceMetadata references)
    {
        (IReadOnlyList<ShaderResources>? resources, Action<IReadOnlyCollection<IShaderReference>>? admit) =
            _context.SelectArguments(references, _colorAttachments, graphics: true);
        if (resources is not null)
        {
            _context.BindResources(resources, _native, _colorAttachments);
        }

        _pendingResources = resources;
        return admit;
    }

    private void ValidateExecution()
    {
        EnsureActive();
        if (_pipeline is null)
        {
            throw new InvalidOperationException("Select a pipeline before recording shader operations.");
        }

        if (_context.DeclaredArguments(_colorAttachments, graphics: true) is { } declaredResources)
        {
            _context.BindResources(declaredResources, _native, _colorAttachments);
        }

        // Borrowed graphs without a device cannot create logical resources; native execution validates its own root contract.
        if (_context.DeviceTarget is not { } target)
        {
            return;
        }

        if (!(ShaderDataLayout.HasRoot(_pipeline.Desc.VertexShader.Artifact.GetTarget(target)) || (_pipeline.Desc.FragmentShader is { } fragment && ShaderDataLayout.HasRoot(fragment.Artifact.GetTarget(target)))))
        {
            return;
        }

        if (!_hasArguments)
        {
            throw new InvalidOperationException("Set arguments before recording shader operations.");
        }

        if (!ReferenceEquals(_argumentPipeline, _pipeline))
        {
            throw new InvalidOperationException("Set arguments again after switching to a different program.");
        }

        if (_arguments is { } resources)
        {
            _context.BindResources(resources, _native, _colorAttachments);
        }
    }

    private void EnsureActive()
    {
        if (_settingArguments)
        {
            throw new InvalidOperationException("Argument selection cannot be reentered.");
        }

        _context.EnsureActive();
        if (_ended)
        {
            throw new InvalidOperationException("The graph encoder has already ended.");
        }
    }
}
