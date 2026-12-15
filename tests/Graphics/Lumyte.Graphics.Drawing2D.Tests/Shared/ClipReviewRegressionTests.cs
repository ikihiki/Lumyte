using System.Collections;
using System.Numerics;
using System.Reflection;
using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Exercises review regressions through public recording and preparation.</summary>
public sealed partial class ClipReviewRegressionTests
{
    private static void Complete(PreparedDrawingFrame2D frame)
    {
        var commands = new ProfilingCommands();
        frame.Record(commands);
        commands.Submit();
        frame.AttachSubmission(new Submission());
        commands.Dispose();
        frame.Retire();
    }

    private static void AssertReleased(RenderPreparationContext2D context)
    {
        Assert.Equal(0, Bytes(context.Clips));
        object dictionary = typeof(ClipNormalizationCache2D).GetField("_clips", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(context.Clips)!;
        Assert.Empty((IDictionary)dictionary);
        Assert.Equal(0, dictionary.GetType().GetMethod("EnsureCapacity")!.Invoke(dictionary, [0]));
    }

    private static long Bytes(ClipNormalizationCache2D cache) => (long)typeof(ClipNormalizationCache2D)
        .GetField("_bytes", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(cache)!;

    private static Path2D Triangle(float size)
    {
        var path = new PathBuilder2D();
        path.MoveTo(Vector2.Zero);
        path.LineTo(new(size, 0));
        path.LineTo(new(0, size));
        path.Close();
        return path.Build();
    }

    private sealed class Submission : IGraphicsSubmission
    {
        public SubmissionStatus Status => SubmissionStatus.Completed;

        public ValueTask WaitAsync(CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

        public void Dispose()
        {
        }
    }

    private sealed class CapturingRectangle : IFillRectRenderer2D
    {
        internal RenderPreparationContext2D? Context { get; private set; }

        public ValueTask<IPreparedCommandBatch2D> PrepareAsync(RenderPreparationContext2D context, ReadOnlyMemory<FillRectCommand2D> commands, CancellationToken cancellationToken)
        {
            Context = context;
            return ((IFillRectRenderer2D)new DefaultFillRectRenderer2D()).PrepareAsync(context, commands, cancellationToken);
        }
    }

    private sealed class CapturingCircle(int mode) : IFillCircleRenderer2D
    {
        internal RenderPreparationContext2D? Context { get; private set; }

        public async ValueTask<IPreparedCommandBatch2D> PrepareAsync(RenderPreparationContext2D context, ReadOnlyMemory<FillCircleCommand2D> commands, CancellationToken cancellationToken)
        {
            Context = context;
            IPreparedCommandBatch2D batch = await ((IFillCircleRenderer2D)new DefaultFillCircleRenderer2D()).PrepareAsync(context, commands, cancellationToken);
            if (mode is 2 or 3)
            {
                batch.Dispose();
                if (mode == 2)
                {
                    throw new InvalidOperationException("Injected append failure.");
                }

                throw new OperationCanceledException(cancellationToken);
            }

            return batch;
        }
    }

    private sealed class Observer(int failure) : IFillPathRenderer2D
    {
        internal RenderPreparationContext2D? Context { get; private set; }

        internal long BytesDuringPreparation { get; private set; }

        public ValueTask<IPreparedCommandBatch2D> PrepareAsync(RenderPreparationContext2D context, ReadOnlyMemory<FillPathCommand2D> commands, CancellationToken cancellationToken)
        {
            Context = context;
            BytesDuringPreparation = Bytes(context.Clips);
            if (failure == 1)
            {
                throw new InvalidOperationException("Injected later preparation failure.");
            }

            if (failure == 2)
            {
                throw new OperationCanceledException(cancellationToken);
            }

            return ValueTask.FromResult<IPreparedCommandBatch2D>(new DispatchBatch(context, "observer", [], false, null));
        }
    }
}
