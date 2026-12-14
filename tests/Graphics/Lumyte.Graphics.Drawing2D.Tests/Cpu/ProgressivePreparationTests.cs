using System.Numerics;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Checks preparation hints, logical publication slots and cooperative continuations.</summary>
public sealed partial class ProgressivePreparationTests
{
    /// <summary>Hints survive save/restore but neither alter geometry nor execute pending groups.</summary>
    [Fact]
    public void HintsAndDeferredMarkersArePureMetadata()
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.SetPreparationGroup("tile", Matrix3x2.CreateTranslation(3, 4));
        canvas.Save();
        canvas.SetPreparationGroup("child");
        canvas.DeferPreparationGroup();
        canvas.Restore();
        canvas.FillRect(new(0, 0, 10, 10), new SRgba<float>(1, 0, 0, 1));
        DrawList2D drawing = canvas.End();
        Assert.Single(drawing.Placements());
        IReadOnlyList<DrawingPreparationGroup2D> groups = DrawingPreparationGroup2D.Capture(drawing);
        Assert.Equal(2, groups.Count);
        Assert.True(groups[0].Deferred);
        Assert.Equal(Matrix3x2.CreateTranslation(3, 4), groups[1].Placement);
        Assert.NotEqual(groups[0].Key, groups[1].Key);
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => canvas.DeferPreparationGroup());
        Assert.Throws<ArgumentException>(() => canvas.SetPreparationGroup("bad", Matrix3x2.CreateScale(0)));
        canvas.End();
    }

    /// <summary>A paused worker cannot continue until another frame explicitly resumes it.</summary>
    /// <returns>The deterministic checkpoint and cancellation checks.</returns>
    [Fact]
    public async Task BudgetYieldsAndCancellationDrainsAsync()
    {
        using var budget = new DrawingPreparationBudget2D();
        budget.BeginSlice(0);
        int completed = 0;
        Task worker = WorkAsync();
        await budget.Yielded;
        Assert.Equal(0, completed);
        budget.BeginSlice(0);
        await budget.Yielded;
        Assert.Equal(1, completed);
        budget.Dispose();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => worker);

        async Task WorkAsync()
        {
            for (int index = 0; index < 3; index++)
            {
                await budget.CheckpointAsync().ConfigureAwait(false);
                completed++;
            }
        }
    }
}
