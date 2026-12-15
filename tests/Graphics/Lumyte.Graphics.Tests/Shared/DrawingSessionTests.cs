using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.Tests;

/// <summary>Exercises repeated renderer admissions through internally owned submission and completion.</summary>
public sealed partial class DrawingSessionTests
{
    private sealed class RetainedRenderer(DrawingRenderer2D renderer, Lifetime lifetime) : IGraphicsPipelineDefinition<DrawingRecording2D>
    {
        public void AppendTo(GraphicsPipelineBuilder pipeline, DrawingRecording2D input, CancellationToken cancellationToken = default)
        {
            renderer.AppendTo(pipeline, input, cancellationToken);
            pipeline.Retain(lifetime);
        }
    }

    private sealed class WorkFailureDefinition(bool failPreparation) : IGraphicsPipelineDefinition<int>, IGraphicsPipelinePreparation
    {
        public bool Fail { get; set; } = true;

        public int Disposals { get; private set; }

        public void AppendTo(GraphicsPipelineBuilder pipeline, int input, CancellationToken cancellationToken = default)
        {
            pipeline.Retain(this);
            pipeline.AddPass("work", _ =>
            {
                if (Fail && !failPreparation)
                {
                    throw new InvalidOperationException("injected recording failure");
                }
            }).KeepAlive();
        }

        public void Validate()
        {
        }

        public void Prepare(GraphicsPipelinePreparationContext context)
        {
            if (Fail && failPreparation)
            {
                throw new InvalidOperationException("injected preparation failure");
            }
        }

        public void Dispose() => Disposals++;
    }

    private sealed class Sequence(DrawingRenderer2D renderer) : IGraphicsPipelineDefinition<DrawingRecording2D[]>
    {
        public void AppendTo(GraphicsPipelineBuilder pipeline, DrawingRecording2D[] input, CancellationToken cancellationToken = default)
        {
            foreach (DrawingRecording2D recording in input)
            {
                renderer.AppendTo(pipeline, recording, cancellationToken);
            }
        }
    }

    private sealed class Lifetime : IGraphicsPipelineLifetime
    {
        public Action? OnDispose { get; set; }

        public int Failures { get; set; }

        public int Attempts { get; private set; }

        public void Validate()
        {
        }

        public void Dispose()
        {
            OnDispose?.Invoke();
            Attempts++;
            if (Failures-- > 0)
            {
                throw new InvalidOperationException("injected cleanup");
            }
        }
    }

    private sealed class FailingDefinition(Lifetime first, Lifetime second) : IGraphicsPipelineDefinition<int>
    {
        public int Calls { get; private set; }

        public bool Fail { get; set; } = true;

        public void AppendTo(GraphicsPipelineBuilder pipeline, int input, CancellationToken cancellationToken = default)
        {
            Calls++;
            if (!Fail)
            {
                return;
            }

            pipeline.Retain(first);
            pipeline.Retain(second);
            throw new ArgumentException("injected declaration");
        }
    }

    private sealed class Twice(DrawingRenderer2D renderer) : IGraphicsPipelineDefinition<DrawingRecording2D>
    {
        public void AppendTo(GraphicsPipelineBuilder pipeline, DrawingRecording2D input, CancellationToken cancellationToken = default)
        {
            renderer.AppendTo(pipeline, input, cancellationToken);
            renderer.AppendTo(pipeline, input, cancellationToken);
        }
    }

    private sealed class RendererPair(DrawingRenderer2D first, DrawingRenderer2D second, Lifetime lifetime) : IGraphicsPipelineDefinition<(DrawingRecording2D First, DrawingRecording2D Second)>
    {
        internal bool SkipFirst { get; set; }

        public void AppendTo(GraphicsPipelineBuilder pipeline, (DrawingRecording2D First, DrawingRecording2D Second) input, CancellationToken cancellationToken = default)
        {
            if (!SkipFirst)
            {
                first.AppendTo(pipeline, input.First, cancellationToken);
            }

            second.AppendTo(pipeline, input.Second, cancellationToken);
            pipeline.Retain(lifetime);
        }
    }
}
