namespace Lumyte.Graphics.Pipelines;

/// <summary>Exposes individual live preparation stages to the single neutral compiled recording run.</summary>
public sealed partial class GraphicsPipelineTemplateInstance
{
    internal void ConfigureLivePasses(IReadOnlySet<GraphicsPipelinePass> passes) => _compiledLivePasses = passes;

    internal IEnumerable<GraphicsPreparationStep> Steps(bool references, IReadOnlySet<GraphicsPipelinePass> live)
    {
        yield return new(references ? "begin-references" : "begin-preparation", (_, _, _) =>
        {
            BeginPhase(references);
            return ValueTask.CompletedTask;
        });
        foreach (GraphicsTemplatePass.Declaration declaration in _template.Passes)
        {
            if (declaration.AfterShaderReferences == references && (declaration.Prepare is not null || declaration.PrepareAsync is not null) && live.Contains(_passes[declaration.Symbol.Index]))
            {
                yield return new(declaration.Symbol.Name, (context, asynchronous, token) => PrepareStageAsync(context, declaration, asynchronous, token));
            }
        }
    }

    private void BeginPhase(bool references)
    {
        Validate();
        if (references ? _referencesPrepared || !_prepared : _prepared)
        {
            throw new InvalidOperationException("Preparation phases execute once, in native/reference order.");
        }

        if (references)
        {
            _referencesPrepared = true;
        }
        else
        {
            _prepared = true;
        }
    }

    private ValueTask PrepareStageAsync(GraphicsPipelinePreparationContext context, GraphicsTemplatePass.Declaration declaration, bool asynchronous, CancellationToken token)
    {
        Validate();
        if (declaration.PrepareAsync is not null && !asynchronous)
        {
            throw new InvalidOperationException("Use RecordAsync for a live asynchronous stage.");
        }

        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _preparing = true;
        _ = CompleteAsync();
        return new(completion.Task);

        async Task CompleteAsync()
        {
            Task<IDisposable>? work = null;
            Exception? failure = null;
            bool canceled = false;
            int index = declaration.Symbol.Index;
            var preparation = new GraphicsTemplatePreparationContext(this, _passes[index], context);
            try
            {
                if (token.IsCancellationRequested)
                {
                    canceled = true;
                    throw new OperationCanceledException(token);
                }

                IDisposable payload;
                if (declaration.PrepareAsync is { } prepareAsync)
                {
                    work = prepareAsync(preparation, token).AsTask();
                    payload = await work.ConfigureAwait(false);
                    work = null;
                }
                else
                {
                    payload = declaration.Prepare!(preparation);
                }

                Own(payload ?? throw new InvalidOperationException("Preparation returned no payload."));
                _payloads.Add(index, payload);
                if (token.IsCancellationRequested)
                {
                    canceled = true;
                    throw new OperationCanceledException(token);
                }
            }
            catch (Exception error)
            {
                failure = error;
                canceled |= work?.IsCanceled == true;
            }
            finally
            {
                preparation.Close();
                _preparing = false;
            }

            if (failure is null)
            {
                completion.TrySetResult();
            }
            else if (canceled)
            {
                completion.TrySetCanceled(token.IsCancellationRequested ? token : new CancellationToken(true));
            }
            else
            {
                completion.TrySetException(failure);
            }
        }
    }
}
