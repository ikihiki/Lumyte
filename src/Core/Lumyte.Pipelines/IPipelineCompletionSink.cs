namespace Lumyte.Pipelines;

/// <summary>Internal terminal notification target, including boundary interception.</summary>
internal interface IPipelineCompletionSink
{
    /// <summary>Accepts one terminal outcome.</summary>
    /// <param name="stage">The call site.</param>
    /// <param name="error">The original fault.</param>
    /// <param name="canceled">Whether cancellation was reported.</param>
    /// <param name="port">The successful selected port.</param>
    /// <returns>Whether the notification was accepted.</returns>
    bool End(int stage, Exception? error, bool canceled, bool port);
}
