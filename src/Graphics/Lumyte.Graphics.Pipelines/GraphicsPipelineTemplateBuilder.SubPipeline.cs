namespace Lumyte.Graphics.Pipelines;

/// <summary>Expands closed static child definitions with all-terminal completion dependencies.</summary>
public sealed partial class GraphicsPipelineTemplateBuilder
{
    /// <summary>Authors and expands one fresh child boundary without executing stage bodies.</summary>
    /// <typeparam name="T">The child input type.</typeparam>
    /// <typeparam name="TResult">The child returned value type.</typeparam>
    /// <param name="name">The diagnostic boundary name.</param>
    /// <param name="input">The parent-owned producer.</param>
    /// <param name="define">The synchronous static child definition.</param>
    /// <returns>A parent-owned result gated on all child terminals.</returns>
    public GraphicsValue<TResult> SubPipeline<T, TResult>(string name, GraphicsValue<T> input, Func<GraphicsSubPipeline<T>, GraphicsValue<TResult>> define)
    {
        CheckTyped(input, input.Shape);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(define);
        if (_typedBoundaries.Count >= 4095 || _typedPasses.Count >= 4095 || !_typedDefinitions.Add(define))
        {
            _typedFaulted = true;
            throw new InvalidOperationException("Child boundary depth or stage budget exceeded.");
        }

        int first = _typedPasses.Count;
        var child = new GraphicsSubPipeline<T>(this, input);
        _typedBoundaries.Push(child);
        _typedResourceScopes.Push(input.Resources.Values.ToHashSet());
        try
        {
            GraphicsValue<TResult> output = child.Unwrap(define(child));
            _typedBoundaries.Pop();
            _typedResourceScopes.Pop();
            (_typedResourceScopes.Count == 0 ? _typedVisibleResources : _typedResourceScopes.Peek()).UnionWith(output.Resources.Values);

            _typedCaller = _typedBoundaries.Count == 0 ? null : _typedBoundaries.Peek();
            GraphicsTemplatePass[] terminals = _typedPasses.Skip(first).ToArray();
            var contract = new GraphicsStageContract<TResult, TResult>(output.Shape, output.Shape, output.Shape.Fields.OfType<GraphicsResourceField>().Select(field => new GraphicsResourceOrigin(field, GraphicsResourceSource.Field(field))).ToArray(), [], GraphicsStageEffects.None);
            GraphicsValue<TResult> joined;
            if (output.Recording || terminals.Any(pass => pass.Prepare is null && pass.PrepareAsync is null))
            {
                joined = Stage(name, output, new GraphicsRecordingStage<TResult, TResult>(contract, (_, value) => value));
            }
            else
            {
                joined = Stage(name, output, new GraphicsCpuStage<TResult, TResult>(contract, (_, value) => value));
            }

            foreach (GraphicsTemplatePass terminal in terminals)
            {
                if (!ReferenceEquals(terminal, output.Producer))
                {
                    joined.Producer!.DependsOn(terminal);
                }
            }

            return joined;
        }
        catch
        {
            _typedFaulted = true;
            throw;
        }
        finally
        {
            child.Close();
            _typedDefinitions.Remove(define);
            if (_typedBoundaries.Count != 0 && ReferenceEquals(_typedBoundaries.Peek(), child))
            {
                _typedBoundaries.Pop();
                _typedResourceScopes.Pop();
            }

            _typedCaller = null;
        }
    }

    internal void EnterChild(object child)
    {
        if (_typedBoundaries.Count == 0 || !ReferenceEquals(_typedBoundaries.Peek(), child))
        {
            throw new InvalidOperationException("Child construction callback is not the active lexical boundary.");
        }

        _typedCaller = child;
    }
}
