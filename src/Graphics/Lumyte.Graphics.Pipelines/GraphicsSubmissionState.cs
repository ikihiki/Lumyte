namespace Lumyte.Graphics.Pipelines;

/// <summary>Identifies the queue boundary reached by a single submission attempt.</summary>
public enum GraphicsSubmissionState
{
    /// <summary>The queue has not been called.</summary>
    NotSubmitted,

    /// <summary>The queue was entered but no receipt has been obtained. Native work may be pending.</summary>
    Unknown,

    /// <summary>The queue accepted the work. The receipt tracks completion.</summary>
    Accepted,
}
