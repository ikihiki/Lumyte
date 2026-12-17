using System.Text.Json;
using Lumyte.Diagnostics.UI.Automation.Contracts;

namespace Lumyte.Diagnostics.UI.Automation.Client;

/// <summary>A typed operator client using the existing authenticated diagnostic service.</summary>
public sealed partial class UiAutomationDiagnosticsClient
{
    private readonly Dictionary<Guid, VideoAnnotationSession> _videos = [];
    private bool _executionSupported;

    internal VideoAnnotationSession? VideoFor(Guid target)
    {
        lock (_videos)
        {
            return _videos.GetValueOrDefault(target);
        }
    }

    internal async Task RequireExecutionAsync(CancellationToken token)
    {
        await CheckCatalogAsync(token);
        if (!_executionSupported)
        {
            throw new NotSupportedException("The game does not expose the permission-checked execution-get operation.");
        }
    }

    internal async Task<VideoAnnotationSession> RegisterVideoAsync(Guid target, UiVideoRecordingOptions options, CancellationToken token)
    {
        await CheckCatalogAsync(token);
        if (!_executionSupported)
        {
            throw new NotSupportedException("The game does not expose the permission-checked execution-get operation required for annotations.");
        }

        var session = new VideoAnnotationSession(options, () =>
        {
            lock (_videos)
            {
                _videos.Remove(target);
            }
        });
        lock (_videos)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (!_videos.TryAdd(target, session))
            {
                throw new InvalidOperationException("This client already records annotations for this target.");
            }
        }

        return session;
    }

    internal async Task<UiRemoteExecutionInfo> ReadExecutionAsync(Guid jobId, Guid? targetId, CancellationToken token)
    {
        Dictionary<string, DiagnosticValue> args = new() { ["job-id"] = DiagnosticValue.From(jobId.ToString("D")) };
        IReadOnlyDictionary<string, DiagnosticValue> values = await InvokeAsync("execution-get", args, null, token);
        string json = Text(values, "json");
        if (json.Length > 32768)
        {
            throw new UiRemoteAutomationException("invalid-execution-info", jobId);
        }

        UiRemoteExecutionInfo? info = JsonSerializer.Deserialize(json, UiAutomationJsonContext.Default.UiRemoteExecutionInfo);
        if (info is null || info.SchemaVersion != 1 || info.JobId != jobId || (targetId is not null && info.TargetId != targetId) || info.TargetId == Guid.Empty || info.Events.Length > 32 || info.DroppedEvents < 0 || info.Frame?.Targets.Length > 64)
        {
            throw new UiRemoteAutomationException("invalid-execution-info", jobId);
        }

        return info;
    }
}
