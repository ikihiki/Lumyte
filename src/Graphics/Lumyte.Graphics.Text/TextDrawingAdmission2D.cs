namespace Lumyte.Graphics.Text;

/// <summary>Outcome of requesting publication of one text drawing.</summary>
public enum TextDrawingAdmission2D
{
    /// <summary>The drawing was already published at the time of this request.</summary>
    Ready,

    /// <summary>The request was accepted or joined an existing pending publication.</summary>
    Queued,

    /// <summary>No slot was available. Retry after advancing the context or completing accepted requests.</summary>
    QueueFull,
}
