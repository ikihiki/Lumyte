using Lumyte.Graphics.Drawing2D;

namespace Lumyte.Tests;

/// <summary>Observes upper-layer drawing contracts without exposing internal storage APIs to consumers.</summary>
public static class DrawingObservations
{
    /// <summary>Gets the expanded drawing contract in painter order.</summary>
    /// <param name="list">The immutable recording.</param>
    /// <returns>The borrowed expanded commands.</returns>
    public static IReadOnlyList<DrawingCommand2D> ObservedCommands(this DrawList2D list) => list.Commands;

    /// <summary>Gets direct commands without expanding retained content references.</summary>
    /// <param name="list">The immutable recording.</param>
    /// <returns>The borrowed direct commands.</returns>
    public static IReadOnlyList<DrawingCommand2D> ObservedDirectCommands(this DrawList2D list) => list.DirectCommands;

    /// <summary>Gets retained content identity and revision observations without exposing internal placement records.</summary>
    /// <param name="snapshot">The retained snapshot to observe.</param>
    /// <returns>The captured placement observations.</returns>
    public static IReadOnlyList<DrawingSceneObservation2D> ObservedEntries(this DrawingSnapshot2D snapshot) =>
        ((IDrawingSceneSource2D)snapshot).Entries.Select(entry => new DrawingSceneObservation2D(entry.Node, entry.Content, entry.ContentRevision, entry.ViewportBounds, entry.Visible, entry.Transform)).ToArray();

    /// <summary>Gets typed command observations within a recorded range.</summary>
    /// <typeparam name="TCommand">The expected drawing command kind.</typeparam>
    /// <param name="list">The immutable recording.</param>
    /// <param name="first">First command index.</param>
    /// <param name="count">Command count.</param>
    /// <returns>The selected typed commands.</returns>
    public static IReadOnlyList<TCommand> ObservedCommands<TCommand>(this DrawList2D list, int first, int count)
        where TCommand : DrawingCommand2D => list.GetCommands<TCommand>(first, count).ToArray();
}
