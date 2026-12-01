namespace Lumyte.Pipelines;

/// <summary>A logical condition on a predecessor's terminal notification.</summary>
public enum PipelineCondition
{
    /// <summary>The predecessor succeeded, with any selected port.</summary>
    Success,

    /// <summary>The predecessor terminated, including failure, cancellation or skip.</summary>
    Always,

    /// <summary>The predecessor succeeded and selected the true port.</summary>
    True,

    /// <summary>The predecessor succeeded and selected the false port.</summary>
    False,
}
