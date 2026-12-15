using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Mathematics.Colors;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Checks completion-safe retained ownership without accessing a native queue.</summary>
public sealed partial class RetainedRenderingLifetimeTests
{
    private static DrawList2D PathContent(int batches)
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        var path = new PathBuilder2D();
        path.MoveTo(Vector2.Zero);
        path.LineTo(new(4, 0));
        path.LineTo(new(0, 4));
        path.Close();
        Path2D shape = path.Build();
        for (int i = 0; i < batches; i++)
        {
            // Each distinct clip stack forces a separate prepared batch in the same small chunk.
            canvas.Save();
            canvas.ClipPath(shape);
            canvas.FillPath(shape, new SRgba<float>(1, 1, 1, 1));
            canvas.Restore();
        }

        return canvas.End();
    }

    private sealed class DelegateFillPath(Func<RenderPreparationContext2D, ReadOnlyMemory<FillPathCommand2D>, CancellationToken, IPreparedCommandBatch2D> prepare) : IFillPathRenderer2D
    {
        public ValueTask<IPreparedCommandBatch2D> PrepareAsync(RenderPreparationContext2D context, ReadOnlyMemory<FillPathCommand2D> commands, CancellationToken cancellationToken)
            => ValueTask.FromResult(prepare(context, commands, cancellationToken));
    }

    private sealed class CleanupFaultBatch(Exception? failure, int failuresRemaining) : IPreparedCommandBatch2D
    {
        internal int DisposeAttempts { get; private set; }

        internal int SuccessfulDisposals { get; private set; }

        internal int FailuresRemaining { get; set; } = failuresRemaining;

        public void DeclareResources(IDrawingResourceDeclarations2D resources)
        {
        }

        public void Record(IGraphicsCommandBuffer commands, IGraphicsTextureView target)
        {
        }

        public void Dispose()
        {
            DisposeAttempts++;
            if (FailuresRemaining > 0)
            {
                FailuresRemaining--;
                throw failure!;
            }

            SuccessfulDisposals++;
        }
    }

    private sealed class RetainingFillPath : IFillPathRenderer2D
    {
        public ValueTask<IPreparedCommandBatch2D> PrepareAsync(RenderPreparationContext2D context, ReadOnlyMemory<FillPathCommand2D> commands, CancellationToken cancellationToken)
            => ValueTask.FromResult<IPreparedCommandBatch2D>(new RetainingBatch(context, context.RetainResources()));
    }

    private sealed class RetainingBatch(RenderPreparationContext2D context, IDisposable retained) : IPreparedCommandBatch2D
    {
        public void DeclareResources(IDrawingResourceDeclarations2D resources)
        {
        }

        public void Record(IGraphicsCommandBuffer commands, IGraphicsTextureView target) => context.ValidateResources();

        public void Dispose() => retained.Dispose();
    }

    private sealed class Pipeline : IGraphicsPipeline
    {
        public GraphicsPipelineDesc Desc { get; } = new() { VertexShader = new Shader(), FragmentShader = new Shader() };

        public void Dispose() => throw new InvalidOperationException("Borrowed pipeline.");
    }

    private sealed class Shader : IGraphicsShader
    {
        public ShaderArtifact Artifact => DrawingShaders2D.Fragment;

        public void Dispose() => throw new InvalidOperationException("Borrowed shader.");
    }

    private sealed class ResourceOwner : IDisposable
    {
        internal int Disposals { get; private set; }

        public void Dispose() => Disposals++;
    }

    private sealed class ThrowingBatch : IPreparedCommandBatch2D
    {
        public void DeclareResources(IDrawingResourceDeclarations2D resources)
        {
        }

        public void Record(IGraphicsCommandBuffer commands, IGraphicsTextureView target) => throw new InvalidOperationException("Injected recording failure.");

        public void Dispose()
        {
        }
    }

    private sealed class Submission : IGraphicsSubmission
    {
        public SubmissionStatus Status { get; set; }

        public ValueTask WaitAsync(CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

        public void Dispose() => Status = SubmissionStatus.Disposed;
    }
}
