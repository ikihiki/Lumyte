namespace Lumyte.Graphics.Drawing2D;

// Internal distinction: progressive publication can report admission pressure without hiding other failures.
internal sealed class DrawingBudgetExceededException2D(string message) : InvalidOperationException(message);
