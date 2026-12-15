using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Verifies exact logical registrations independently of physical binding limits.</summary>
public sealed partial class SharedArgumentTableTests
{
    private sealed class ParticipatingCircleRenderer(IGraphicsTextureView view) : IFillCircleRenderer2D
    {
        internal bool Materialized { get; private set; }

        public ValueTask<IPreparedCommandBatch2D> PrepareAsync(RenderPreparationContext2D context, ReadOnlyMemory<FillCircleCommand2D> commands, CancellationToken cancellationToken)
        {
            DrawingArgumentPlan2D plan = context.ArgumentPlan;
            var batch = new ParticipatingBatch(plan, plan.Retain());
            IGpuRef<IGraphicsTextureView>? image = null;
            plan.RegisterTexture(view, reference => image = reference);
            plan.DeferUpload(_ =>
            {
                Assert.Same(plan.Table, ProfilingDevice.Owner(image!));
                Materialized = true;
                return ValueTask.CompletedTask;
            });
            return ValueTask.FromResult<IPreparedCommandBatch2D>(batch);
        }
    }

    private sealed class ParticipatingBatch(DrawingArgumentPlan2D plan, IDisposable lease) : IPreparedCommandBatch2D
    {
        public void DeclareResources(IDrawingResourceDeclarations2D resources)
        {
        }

        public void Record(IGraphicsCommandBuffer commands, IGraphicsTextureView target)
        {
            IRenderEncoder encoder = commands.BeginRenderPass(new() { ColorAttachments = [new() { View = target, LoadOp = AttachmentLoadOp.Load, StoreOp = AttachmentStoreOp.Store }] });
            encoder.SetArgumentTable(plan.Table);
            encoder.End();
        }

        public void Dispose() => lease.Dispose();
    }

    private sealed class CompletedSubmission : IGraphicsSubmission
    {
        public SubmissionStatus Status => SubmissionStatus.Completed;

        public ValueTask WaitAsync(CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

        public void Dispose()
        {
        }
    }
}
