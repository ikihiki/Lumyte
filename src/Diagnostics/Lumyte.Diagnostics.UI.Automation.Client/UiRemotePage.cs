using Lumyte.Diagnostics.UI.Automation.Contracts;

namespace Lumyte.Diagnostics.UI.Automation.Client;

/// <summary>A lazy remote target view; observation pages cannot send input.</summary>
public sealed class UiRemotePage
{
    private readonly UiAutomationDiagnosticsClient _client;
    private readonly UiRemoteControl? _control;

    internal UiRemotePage(UiAutomationDiagnosticsClient client, Guid targetId, UiRemoteControl? control)
    {
        if (targetId == Guid.Empty)
        {
            throw new ArgumentException("A target registration identity is required.", nameof(targetId));
        }

        _client = client;
        _control = control;
        TargetId = targetId;
    }

    internal Guid TargetId { get; }

    /// <summary>Creates an exact identity locator, including hidden elements.</summary>
    /// <param name = "testId">A nonempty identity up to 256 characters.</param>
    /// <returns>A lazy locator.</returns>
    public UiRemoteLocator GetByTestId(string testId) => new(this, [Step(testId)]);

    /// <summary>Creates an exact semantic role/name locator.</summary>
    /// <param name = "role">A closed wire role: button, group, textbox, ime-candidates, text, image, icon, progressbar or busyindicator.</param>
    /// <param name = "name">Optional exact name.</param>
    /// <param name = "includeHidden">Whether hidden elements match.</param>
    /// <returns>A lazy locator.</returns>
    public UiRemoteLocator GetByRole(string role, string? name = null, bool includeHidden = false) => new(this, [Step(role, name, includeHidden)]);

    /// <summary>Creates assertions for this page's locator.</summary>
    /// <param name = "locator">A locator owned by this page.</param>
    /// <returns>The remote assertion entry point.</returns>
    public UiRemoteExpect Expect(UiRemoteLocator locator)
    {
        ArgumentNullException.ThrowIfNull(locator);
        if (!ReferenceEquals(locator.Page, this))
        {
            throw new ArgumentException("The locator belongs to another page.", nameof(locator));
        }

        return new(locator);
    }

    /// <summary>Admits an observation-only plan and returns a retained low-level job.</summary>
    /// <param name = "observation">A snapshot/count/expect/screenshot plan.</param>
    /// <param name = "cancellationToken">Cancels admission.</param>
    /// <returns>The admitted job.</returns>
    public async Task<UiRemoteJob> StartObservationAsync(UiRemotePlan observation, CancellationToken cancellationToken = default)
    {
        await _client.RequireSchemaAsync(observation.SchemaVersion, cancellationToken);
        string json = UiRemoteSchema.SerializePlan(observation);
        if (UiRemoteSchema.IsAction(UiRemoteSchema.ParsePlan(json)))
        {
            throw new ArgumentException("Observation cannot contain input.", nameof(observation));
        }

        Dictionary<string, DiagnosticValue> args = new()
        {
            ["target-id"] = DiagnosticValue.From(TargetId.ToString("D")),
            ["plan-json"] = DiagnosticValue.From(json),
            ["job-timeout-ms"] = DiagnosticValue.From((long)_client.Options.JobTimeoutMilliseconds),
        };
        IReadOnlyDictionary<string, DiagnosticValue> receipt = await _client.InvokeAsync("observe-start", args, null, cancellationToken);
        return new(_client, Guid.Parse(UiAutomationDiagnosticsClient.Text(receipt, "job-id")), false, null);
    }

    /// <summary>Captures and verifies actual PNG bytes, then returns the server job capacity.</summary>
    /// <param name = "cancellationToken">Cancels this high-level operation.</param>
    /// <returns>Verified PNG bytes.</returns>
    public Task<byte[]> ScreenshotAsync(CancellationToken cancellationToken = default) => ExecuteAsync(new(1, "screenshot", []), cancellationToken);

    /// <summary>Starts operator-side WebM encoding using existing permission-checked screenshots.</summary>
    /// <param name="path">A new operator-local .webm file; existing destinations are never overwritten.</param>
    /// <param name="options">Bounded sampling and FFmpeg settings.</param>
    /// <param name="cancellationToken">Cancels startup and aborts the recording for its entire lifetime.</param>
    /// <returns>A recording after its first frame has been captured and submitted to FFmpeg.</returns>
    public async Task<UiVideoRecording> StartRecordingAsync(string path, UiVideoRecordingOptions? options = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        options ??= new();
        options.Validate();
        VideoAnnotationSession? annotations = options.Annotations is null ? null : await _client.RegisterVideoAsync(TargetId, options, cancellationToken);
        try
        {
            var encoder = new FfmpegUiVideoEncoder(path, options, annotations);
            return await UiVideoRecording.StartAsync(annotations is null ? ScreenshotAsync : CaptureAnnotatedAsync, encoder, options, encoder.Destination, cancellationToken, annotations);
        }
        catch
        {
            annotations?.Dispose();
            throw;
        }

        async Task<byte[]> CaptureAnnotatedAsync(CancellationToken token)
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
            deadline.CancelAfter(_client.Options.OperationTimeout);
            UiRemoteJob job = await StartObservationAsync(new(1, "screenshot", []), deadline.Token);
            UiRemoteJobStatus status = await job.WaitAsync(deadline.Token);
            if (status.State != "Succeeded" || status.ResultArtifactId is not { } artifact)
            {
                throw new UiRemoteAutomationException(status.Code, job.Id);
            }

            byte[] png = await job.DownloadArtifactAsync(artifact, deadline.Token);
            UiRemoteExecutionInfo info = await _client.ReadExecutionAsync(job.Id, TargetId, deadline.Token);
            if (info.Operation != "screenshot" || info.State != "Succeeded")
            {
                throw new UiRemoteAutomationException("invalid-execution-info", job.Id);
            }

            annotations!.RememberFrame(png, info.Frame);
            await job.ReleaseAsync(deadline.Token);
            return png;
        }
    }

    /// <summary>Reads the explicit candidate list when text inspection is enabled.</summary>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The completed operation result.</returns>
    public async Task<UiRemoteCandidates?> CaptureImeCandidatesAsync(CancellationToken cancellationToken = default) => System.Text.Json.JsonSerializer.Deserialize(await ExecuteAsync(new(3, "ime-candidates", []), cancellationToken), UiAutomationJsonContext.Default.UiRemoteCandidates);

    /// <summary>Queues one candidate action without automatic retry.</summary>
    /// <param name="kind">select, page, finalize or abort.</param>
    /// <param name="candidate">The inspected candidate token.</param>
    /// <param name="index">The select or page index; otherwise null.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The completed operation result.</returns>
    public async Task ExecuteImeCandidateAsync(string kind, UiRemoteCandidateToken candidate, int? index = null, CancellationToken cancellationToken = default) => await ExecuteAsync(new(3, "ime-" + kind, [], Candidate: candidate, CandidateIndex: index), cancellationToken);

    internal static UiRemoteLocatorStep Step(string id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        if (id.Length > 256)
        {
            throw new ArgumentException("Identity is too long.", nameof(id));
        }

        return new("test-id", Value: id);
    }

    internal static UiRemoteLocatorStep Step(string role, string? name, bool hidden)
    {
        if (role is not ("button" or "group" or "textbox" or "ime-candidates" or "text" or "image" or "icon" or "progressbar" or "busyindicator" or "togglebutton" or "checkbox" or "switch" or "radiogroup" or "radiobutton" or "slider" or "rangeslider" or "listbox" or "listitem" or "combobox" or "tabview" or "tabitem" or "expander" or "menu" or "menuitem" or "tooltip" or "tree" or "treeitem" or "datagrid" or "gridrow" or "gridcell") || name?.Length > 256)
        {
            throw new ArgumentException("Unsupported role or name.", nameof(role));
        }

        return new("role", Role: role, Name: name, IncludeHidden: hidden);
    }

    internal async Task<byte[]> ExecuteAsync(UiRemotePlan plan, CancellationToken token, string? videoLabel = null)
    {
        await _client.RequireSchemaAsync(plan.SchemaVersion, token);
        if (UiRemoteSchema.IsAction(plan) && _control is null)
        {
            throw new InvalidOperationException("Use a control page for input.");
        }

        VideoAnnotationSession? annotations = plan.Kind is "screenshot" or "snapshot" or "count" or "ime-candidates" ? null : _client.VideoFor(TargetId);
        if (annotations is not null && !annotations.Includes(plan.Kind))
        {
            annotations = null;
        }

        annotations?.Started(plan.Kind, videoLabel);
        UiRemoteJob? job = null;
        string state = "Unknown";
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(_client.Options.OperationTimeout);
        try
        {
            job = UiRemoteSchema.IsAction(plan) ? await _control!.StartTargetAsync(TargetId, plan, deadline.Token) : await StartObservationAsync(plan, deadline.Token);
            UiRemoteJobStatus status = await job.WaitAsync(deadline.Token);
            state = status.State;
            if (annotations is not null)
            {
                try
                {
                    UiRemoteExecutionInfo info = await _client.ReadExecutionAsync(job.Id, TargetId, deadline.Token);
                    if (info.Operation != plan.Kind || info.State != status.State)
                    {
                        throw new UiRemoteAutomationException("invalid-execution-info", job.Id);
                    }

                    annotations.Completed(plan.Kind, videoLabel, state, info);
                }
                catch (Exception failure)
                {
                    // Never turn an executed click into a retry just because annotation retrieval failed.
                    annotations.Fail(failure);
                }
            }

            if (status.State != "Succeeded")
            {
                throw new UiRemoteAutomationException(status.Code, job.Id, status.InputMayHaveBeenSent);
            }

            byte[] result = [];
            if (status.ResultArtifactId is { } id)
            {
                result = await job.DownloadArtifactAsync(id, deadline.Token);
            }
            else if (plan.Kind is "count" or "snapshot" or "screenshot" or "ime-candidates")
            {
                throw new UiRemoteAutomationException("invalid-response", job.Id, status.InputMayHaveBeenSent);
            }

            await job.ReleaseAsync(deadline.Token);
            return result;
        }
        catch
        {
            if (state == "Unknown")
            {
                annotations?.Completed(plan.Kind, videoLabel, "Unknown", null);
            }

            throw;
        }
    }
}
