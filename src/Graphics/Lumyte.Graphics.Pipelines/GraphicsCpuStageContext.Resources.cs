using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Pipelines;

/// <summary>Provides exact predeclared references and explicit mapped Upload writes.</summary>
public sealed partial class GraphicsCpuStageContext
{
    /// <summary>Returns the exact predeclared sampled texture reference.</summary>
    /// <param name="texture">The logical texture.</param>
    /// <param name="view">The declared view recipe.</param>
    /// <returns>The existing opaque GPU reference.</returns>
    public IGpuRef<IGraphicsTextureView> TextureReference(GraphicsResourceValue<IGraphicsTexture> texture, TextureViewDesc view)
    {
        Check();
        GraphicsLogicalResource resource = _scope.Reference(texture, new(view));
        return _context.GetGpuRef((GraphicsTemplateTexture)resource.Symbol, view);
    }

    /// <summary>Returns an exact predeclared raw buffer reference.</summary>
    /// <typeparam name="T">The unmanaged element type.</typeparam>
    /// <param name="buffer">The logical buffer.</param>
    /// <param name="offset">The declared first element.</param>
    /// <param name="count">The declared element count.</param>
    /// <returns>The existing opaque reference.</returns>
    public IGpuRef<T> BufferReference<T>(GraphicsResourceValue<IGraphicsBuffer<T>> buffer, ulong offset, ulong count)
        where T : unmanaged
    {
        Check();
        GraphicsLogicalResource resource = _scope.Reference(buffer, new(offset, count));
        return _context.GetGpuRef((GraphicsTemplateBuffer<T>)resource.Symbol, offset, count);
    }

    /// <summary>Returns an exact predeclared generated shader-data reference.</summary>
    /// <typeparam name="T">The generated argument type.</typeparam>
    /// <param name="buffer">The logical shader-data buffer.</param>
    /// <param name="offset">The declared first element.</param>
    /// <param name="count">The declared element count.</param>
    /// <returns>The existing opaque reference.</returns>
    public IGpuRef<T> ShaderDataReference<T>(GraphicsResourceValue<IGraphicsShaderDataBuffer<T>> buffer, ulong offset, ulong count)
        where T : struct, IShaderArguments
    {
        Check();
        GraphicsLogicalResource resource = _scope.Reference(buffer, new(offset, count));
        return _context.GetGpuRef((GraphicsTemplateShaderDataBuffer<T>)resource.Symbol, offset, count);
    }

    /// <summary>Returns an exact predeclared sampler reference.</summary>
    /// <param name="description">The immutable sampler recipe.</param>
    /// <returns>The existing opaque reference.</returns>
    public IGpuRef<IGraphicsSampler> SamplerReference(SamplerDesc description)
    {
        Check();
        _scope.Sampler(description);
        return _context.GetGpuRef(description);
    }

    /// <summary>Writes a checked HostWrite range of an Upload buffer, without GPU submission.</summary>
    /// <typeparam name="T">The unmanaged element type.</typeparam>
    /// <param name="buffer">The declared logical Upload buffer.</param>
    /// <param name="elementOffset">The first element.</param>
    /// <param name="values">The memory borrowed until completion.</param>
    /// <param name="cancellationToken">Cancellation observed after draining native mapping.</param>
    /// <returns>Completion after writing and unmapping.</returns>
    public ValueTask WriteUploadAsync<T>(GraphicsResourceValue<IGraphicsBuffer<T>> buffer, ulong elementOffset, ReadOnlyMemory<T> values, CancellationToken cancellationToken = default)
        where T : unmanaged
    {
        Check();
        GraphicsLogicalResource resource = _scope.Upload(buffer, elementOffset, checked((ulong)values.Length));
        IGraphicsBuffer<T> storage = _context.GetUploadBuffer((GraphicsTemplateBuffer<T>)resource.Symbol);
        _ = storage.SliceElements(elementOffset, checked((ulong)values.Length));
        return TrackUpload(WriteMappedAsync(storage.MapAsync, () => storage.IsMapped, storage.Unmap, () => storage.SliceElements(elementOffset, checked((ulong)values.Length)).CopyFrom(values.Span), cancellationToken));
    }

    /// <summary>Writes generated values through their ABI transfer metadata into Upload storage.</summary>
    /// <typeparam name="T">The generated argument type.</typeparam>
    /// <param name="buffer">The declared logical Upload shader-data buffer.</param>
    /// <param name="elementOffset">The first element.</param>
    /// <param name="values">The memory borrowed until completion.</param>
    /// <param name="cancellationToken">Cancellation observed after draining native mapping.</param>
    /// <returns>Completion after packing and unmapping.</returns>
    public ValueTask WriteShaderDataUploadAsync<T>(GraphicsResourceValue<IGraphicsShaderDataBuffer<T>> buffer, ulong elementOffset, ReadOnlyMemory<T> values, CancellationToken cancellationToken = default)
        where T : struct, IShaderArguments
    {
        Check();
        GraphicsLogicalResource resource = _scope.Upload(buffer, elementOffset, checked((ulong)values.Length));
        IGraphicsShaderDataBuffer<T> storage = _context.GetUploadShaderDataBuffer((GraphicsTemplateShaderDataBuffer<T>)resource.Symbol);
        if (elementOffset > storage.Count || checked((ulong)values.Length) > storage.Count - elementOffset)
        {
            throw new ArgumentOutOfRangeException(nameof(elementOffset));
        }

        return TrackUpload(WriteMappedAsync(storage.MapAsync, () => storage.IsMapped, storage.Unmap, () => storage.CopyFrom(values.Span, elementOffset), cancellationToken));
    }

    internal ValueTask<TResult> ExecuteAsync<TResult>(Func<ValueTask<TResult>> body)
    {
        Task<TResult> work;
        try
        {
            work = body().AsTask();
        }
        catch (Exception error)
        {
            work = Task.FromException<TResult>(error);
        }

        var completion = new TaskCompletionSource<TResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        _ = Complete();
        return new(completion.Task);

        async Task Complete()
        {
            TResult result = default!;
            Exception? failure = null;
            bool canceled = false;
            try
            {
                result = await work.ConfigureAwait(false);
                if (result is IDisposable owner)
                {
                    Own(owner);
                }
            }
            catch (Exception error)
            {
                failure = error;
                canceled = work.IsCanceled;
            }

            var uploads = Task.WhenAll(_pendingUploads);
            try
            {
                await uploads.ConfigureAwait(false);
            }
            catch (Exception error)
            {
                if (failure is null)
                {
                    failure = error;
                    canceled = uploads.IsCanceled;
                }
                else if (!ReferenceEquals(error, failure))
                {
                    failure = new AggregateException(failure, error);
                    canceled = false;
                }
            }

            if (canceled && failure is OperationCanceledException cancellation)
            {
                completion.TrySetCanceled(cancellation.CancellationToken);
            }
            else if (failure is not null)
            {
                completion.TrySetException(failure);
            }
            else
            {
                completion.TrySetResult(result);
            }
        }
    }

    private ValueTask TrackUpload(ValueTask operation)
    {
        Task work = operation.AsTask();
        _pendingUploads.Add(work);
        return new(work);
    }

    private async ValueTask WriteMappedAsync(Func<CancellationToken, ValueTask> map, Func<bool> mapped, Action unmap, Action write, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (mapped())
        {
            throw new InvalidOperationException("Upload storage is already mapped.");
        }

        var cleanup = new MappedUploadOwner(mapped, unmap);
        Own(cleanup);
        Exception? failure = null;
        try
        {
            await map(default).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            write();
        }
        catch (Exception error)
        {
            failure = error;
            throw;
        }
        finally
        {
            try
            {
                cleanup.Dispose();
            }
            catch (Exception cleanupError) when (failure is not null)
            {
                throw new AggregateException(failure, cleanupError);
            }
        }
    }

    private sealed class MappedUploadOwner(Func<bool> mapped, Action unmap) : IDisposable
    {
        private bool _completed;

        public void Dispose()
        {
            if (_completed)
            {
                return;
            }

            if (mapped())
            {
                unmap();
            }

            // Only a failed unmap retains ownership of this mapping for retry.
            _completed = true;
        }
    }
}
