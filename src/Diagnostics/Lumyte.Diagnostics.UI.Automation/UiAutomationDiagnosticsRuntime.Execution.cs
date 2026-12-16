using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Lumyte.Diagnostics.UI.Automation.Contracts;
using Lumyte.Input.Abstractions;
using Lumyte.UI;
using Lumyte.UI.Automation;

namespace Lumyte.Diagnostics.UI.Automation;

/// <summary>Owns bounded UI jobs and detached results on one diagnostic execution owner.</summary>
public sealed partial class UiAutomationDiagnosticsRuntime
{
    private static UiRemoteSnapshot Snapshot(UiAutomationSnapshot snapshot)
    {
        if (snapshot.Nodes.Count > 10000)
        {
            throw new InvalidOperationException("result-too-large");
        }

        UiRemoteNode[] nodes = snapshot.Nodes.Select(MapNode).ToArray();
        return new(snapshot.SurfaceId, snapshot.Sequence.ToString(CultureInfo.InvariantCulture), nodes);
    }

    private static UiRemoteNode MapNode(UiAutomationNode node) => new(
 node.Id.Value.ToString(CultureInfo.InvariantCulture),
 node.ParentId?.Value.ToString(CultureInfo.InvariantCulture),
 node.TestId,
 node.Name,
 node.Role == UiRole.ImeCandidates ? "ime-candidates" : node.Role.ToString().ToLowerInvariant(),
 new(node.Bounds.X, node.Bounds.Y, node.Bounds.Width, node.Bounds.Height),
 new(node.ClippedBounds.X, node.ClippedBounds.Y, node.ClippedBounds.Width, node.ClippedBounds.Height),
 node.IsVisible,
 node.IsEnabled,
 node.HitTestVisible,
 node.IsFocusable,
 node.IsFocused,
 node.IsPressed,
 node.HasActivePress,
 new[] { UiAutomationActions.Click, UiAutomationActions.Focus, UiAutomationActions.Edit, UiAutomationActions.Check, UiAutomationActions.SelectOption, UiAutomationActions.SetValue, UiAutomationActions.SetRange, UiAutomationActions.ExpandCollapse, }.Where(action => (node.Actions & action) != 0).Select(action => action switch { UiAutomationActions.ExpandCollapse => "expand-collapse", UiAutomationActions.SelectOption => "select-option", UiAutomationActions.SetValue => "set-value", UiAutomationActions.SetRange => "set-range", _ => action.ToString().ToLowerInvariant() }).ToArray(),
 node.IsTransitioning,
 node.Value,
 node.IsIndeterminate,
 node.IsChecked,
 node.IsSelected,
 node.SelectionGroup?.Value.ToString(CultureInfo.InvariantCulture),
 node.OptionKey,
 node.SelectedKey,
 node.Numeric is { } numeric ? new(numeric.Minimum, numeric.Maximum, numeric.Step, numeric.Value, numeric.Lower, numeric.Upper, numeric.IsValid) : null,
 node.IsExpanded,
 node.TreeItem?.Depth,
 node.TreeItem?.ParentKey,
 node.GridCell is { } cell ? new(cell.RowKey, cell.ColumnKey, cell.RowIndex, cell.ColumnIndex) : null);

    private static TreeRemoteSnapshot TreeSnapshot(UiRemoteSnapshot snapshot) => new(
        snapshot.SurfaceId,
        snapshot.Sequence,
        snapshot.Nodes.Select(node => new TreeRemoteNode(node.Id, node.ParentId, node.TestId, node.Name, node.Role, node.Bounds, node.ClippedBounds, node.IsVisible, node.IsEnabled, node.HitTestVisible, node.IsFocusable, node.IsFocused, node.IsPressed, node.HasActivePress, node.Actions, node.IsTransitioning, node.Value, node.IsIndeterminate, node.IsChecked, node.IsSelected, node.SelectionGroup, node.OptionKey, node.SelectedKey, node.Numeric, node.IsExpanded, node.Depth, node.ParentKey)).ToArray());

    private static ExpandedRemoteSnapshot ExpandedSnapshot(UiRemoteSnapshot snapshot) => new(
        snapshot.SurfaceId,
        snapshot.Sequence,
        snapshot.Nodes.Select(node => new ExpandedRemoteNode(node.Id, node.ParentId, node.TestId, node.Name, node.Role, node.Bounds, node.ClippedBounds, node.IsVisible, node.IsEnabled, node.HitTestVisible, node.IsFocusable, node.IsFocused, node.IsPressed, node.HasActivePress, node.Actions, node.IsTransitioning, node.Value, node.IsIndeterminate, node.IsChecked, node.IsSelected, node.SelectionGroup, node.OptionKey, node.SelectedKey, node.Numeric, node.IsExpanded)).ToArray());

    private static LegacyRemoteSnapshot LegacySnapshot(UiRemoteSnapshot snapshot) => new(
        snapshot.SurfaceId,
        snapshot.Sequence,
        snapshot.Nodes.Select(node => new LegacyRemoteNode(
            node.Id,
            node.ParentId,
            node.TestId,
            node.Name,
            node.Role is "tabview" or "tabitem" or "expander" or "listbox" or "listitem" or "combobox" or "slider" or "rangeslider" or "scrollview" or "scrollbar" or "togglebutton" or "checkbox" or "switch" or "radiobutton" or "radiogroup" ? "none" : node.Role,
            node.Bounds,
            node.ClippedBounds,
            node.IsVisible,
            node.IsEnabled,
            node.HitTestVisible,
            node.IsFocusable,
            node.IsFocused,
            node.IsPressed,
            node.HasActivePress,
            node.Actions.Where(action => action is not ("expand-collapse" or "check" or "select-option" or "set-value" or "set-range")).ToArray(),
            node.IsTransitioning,
            node.Value,
            node.IsIndeterminate)).ToArray());

    private static SelectionRemoteSnapshot SelectionSnapshot(UiRemoteSnapshot snapshot) => new(
        snapshot.SurfaceId,
        snapshot.Sequence,
        snapshot.Nodes.Select(node => new SelectionRemoteNode(node.Id, node.ParentId, node.TestId, node.Name, node.Role is "tabview" or "tabitem" or "expander" or "listbox" or "listitem" or "combobox" or "slider" or "rangeslider" or "scrollview" or "scrollbar" ? "none" : node.Role, node.Bounds, node.ClippedBounds, node.IsVisible, node.IsEnabled, node.HitTestVisible, node.IsFocusable, node.IsFocused, node.IsPressed, node.HasActivePress, node.Actions.Where(action => action is not ("expand-collapse" or "set-value" or "set-range")).ToArray(), node.IsTransitioning, node.Value, node.IsIndeterminate, node.IsChecked, node.IsSelected, node.SelectionGroup, node.OptionKey, node.SelectedKey)).ToArray());

    private static NumericRemoteSnapshot NumericSnapshot(UiRemoteSnapshot snapshot, int version) => new(
        snapshot.SurfaceId,
        snapshot.Sequence,
        snapshot.Nodes.Select(node => new NumericRemoteNode(node.Id, node.ParentId, node.TestId, node.Name, version < 7 && node.Role is "listbox" or "listitem" or "combobox" ? "none" : node.Role, node.Bounds, node.ClippedBounds, node.IsVisible, node.IsEnabled, node.HitTestVisible, node.IsFocusable, node.IsFocused, node.IsPressed, node.HasActivePress, node.Actions.Where(action => action != "expand-collapse").ToArray(), node.IsTransitioning, node.Value, node.IsIndeterminate, node.IsChecked, node.IsSelected, node.SelectionGroup, node.OptionKey, node.SelectedKey, node.Numeric)).ToArray());

    private static UiLocator Locate(UiAutomationPage page, UiRemoteLocatorStep[] steps)
    {
        UiLocator? locator = null;
        foreach (UiRemoteLocatorStep step in steps)
        {
            if (step.Kind == "test-id")
            {
                locator = locator is null ? page.GetByTestId(step.Value!) : locator.GetByTestId(step.Value!);
            }
            else if (step.Kind == "item-key")
            {
                locator = locator!.GetByItemKey(step.Value!);
            }
            else if (step.Kind == "column-key")
            {
                locator = locator!.GetByColumnKey(step.Value!);
            }
            else
            {
                UiRole role = step.Role switch { "datagrid" => UiRole.DataGrid, "gridrow" => UiRole.GridRow, "gridcell" => UiRole.GridCell, "tree" => UiRole.Tree, "treeitem" => UiRole.TreeItem, "menu" => UiRole.Menu, "menuitem" => UiRole.MenuItem, "tooltip" => UiRole.Tooltip, "tabview" => UiRole.TabView, "tabitem" => UiRole.TabItem, "expander" => UiRole.Expander, "listbox" => UiRole.ListBox, "listitem" => UiRole.ListItem, "combobox" => UiRole.ComboBox, "slider" => UiRole.Slider, "rangeslider" => UiRole.RangeSlider, "togglebutton" => UiRole.ToggleButton, "checkbox" => UiRole.CheckBox, "switch" => UiRole.Switch, "radiogroup" => UiRole.RadioGroup, "radiobutton" => UiRole.RadioButton, "button" => UiRole.Button, "textbox" => UiRole.TextBox, "ime-candidates" => UiRole.ImeCandidates, "text" => UiRole.Text, "image" => UiRole.Image, "icon" => UiRole.Icon, "progressbar" => UiRole.ProgressBar, "busyindicator" => UiRole.BusyIndicator, "group" => UiRole.Group, _ => throw new InvalidOperationException("Unsupported semantic role.") };
                locator = locator is null ? page.GetByRole(role, step.Name, step.IncludeHidden) : locator.GetByRole(role, step.Name, step.IncludeHidden);
            }
        }

        return locator!;
    }

    private static async Task AssertAsync(UiAutomationPage page, UiLocator locator, UiRemotePlan plan, CancellationToken token)
    {
        UiExpect expect = page.Expect(locator);
        Task task = plan.Predicate switch
        {
            "visible" => expect.ToBeVisibleAsync(cancellationToken: token),
            "hidden" => expect.ToBeHiddenAsync(cancellationToken: token),
            "enabled" => expect.ToBeEnabledAsync(cancellationToken: token),
            "focused" => expect.ToBeFocusedAsync(cancellationToken: token),
            _ => expect.ToHaveCountAsync(plan.Count!.Value, cancellationToken: token),
        };
        await task;
    }

    private async Task<Outcome> ExecuteAsync(Job job)
    {
        try
        {
            IUiAutomationHost host = job.Host is IUiAutomationScreenshotHost screenshot ? new TrackedScreenshotHost(job.Host, job, screenshot) : new TrackedHost(job.Host!, job);
            var page = new UiAutomationPage(host, new() { Timeout = Remaining(job.Started, job.Timeout), });
            UiRemotePlan plan = job.Plan!;
            UiLocator? locator = plan.Locator.Length == 0 ? null : Locate(page, plan.Locator);
            CancellationToken token = job.Cancellation.Token;
            byte[]? result = null;
            string contentType = "application/json";
            switch (plan.Kind)
            {
                case "click":
                    UiClickOptions? click = plan.Position is { } point ? new() { Position = new Vector2((float)point.X, (float)point.Y), } : null;
                    await locator!.ClickAsync(click, token);
                    break;
                case "bring-item":
                    await locator!.BringIntoViewAsync(cancellationToken: token);
                    break;
                case "scroll":
                    await locator!.ScrollAsync(new Vector2((float)plan.Position!.X, (float)plan.Position.Y), cancellationToken: token);
                    break;
                case "focus":
                    await locator!.FocusAsync(cancellationToken: token);
                    break;
                case "press":
                    UiModifiers modifiers = UiModifiers.None;
                    foreach (string modifier in plan.Modifiers!)
                    {
                        modifiers |= Enum.Parse<UiModifiers>(modifier, ignoreCase: false);
                    }

                    await locator!.PressAsync(Enum.Parse<Key>(plan.Key!, ignoreCase: false), modifiers, cancellationToken: token);
                    break;
                case "check":
                    await locator!.CheckAsync(cancellationToken: token);
                    break;
                case "uncheck":
                    await locator!.UncheckAsync(cancellationToken: token);
                    break;
                case "select-option":
                    await locator!.SelectOptionAsync(plan.OptionKey!, cancellationToken: token);
                    break;
                case "set-value":
                    await locator!.SetValueAsync(plan.NumericValue!.Value, cancellationToken: token);
                    break;
                case "set-range":
                    await locator!.SetRangeAsync(plan.NumericValue!.Value, plan.NumericUpper!.Value, cancellationToken: token);
                    break;
                case "fill":
                    await locator!.FillAsync(plan.Text!, cancellationToken: token);
                    break;
                case "expect-value":
                    await page.Expect(locator!).ToHaveValueAsync(plan.Text!, cancellationToken: token);
                    break;
                case "ime-candidates":
                    UiImeCandidateSnapshot? candidates = await page.CaptureImeCandidatesAsync(token);
                    UiRemoteCandidates? remote = candidates is null ? null : new(new(candidates.Token.SessionId, candidates.Token.SessionGeneration.ToString(CultureInfo.InvariantCulture), candidates.Token.ElementGeneration.ToString(CultureInfo.InvariantCulture), candidates.Token.Revision.ToString(CultureInfo.InvariantCulture)), candidates.Candidates.ToArray(), candidates.SelectedIndex, candidates.PageStarts.ToArray(), candidates.CurrentPage, candidates.Operations.ToArray());
                    result = SerializeBounded(remote, UiAutomationJsonContext.Default.UiRemoteCandidates);
                    break;
                case "ime-select":
                case "ime-page":
                case "ime-finalize":
                case "ime-abort":
                    UiRemoteCandidateToken candidate = plan.Candidate!;
                    var candidateToken = new UiImeCandidateToken(candidate.SessionId, ulong.Parse(candidate.SessionGeneration, CultureInfo.InvariantCulture), ulong.Parse(candidate.ElementGeneration, CultureInfo.InvariantCulture), ulong.Parse(candidate.Revision, CultureInfo.InvariantCulture));
                    Task candidateTask = plan.Kind switch
                    {
                        "ime-select" => page.SelectImeCandidateAsync(candidateToken, plan.CandidateIndex!.Value, token),
                        "ime-page" => page.ChangeImeCandidatePageAsync(candidateToken, plan.CandidateIndex!.Value, token),
                        "ime-finalize" => page.FinalizeImeCandidateAsync(candidateToken, token),
                        _ => page.AbortImeCandidatesAsync(candidateToken, token),
                    };
                    await candidateTask;
                    break;
                case "expand":
                    await locator!.ExpandAsync(cancellationToken: token);
                    break;
                case "collapse":
                    await locator!.CollapseAsync(cancellationToken: token);
                    break;
                case "count":
                    result = JsonSerializer.SerializeToUtf8Bytes(await locator!.CountAsync(token), UiAutomationJsonContext.Default.Int32);
                    break;
                case "expect":
                    await AssertAsync(page, locator!, plan, token);
                    break;
                case "snapshot":
                    UiRemoteSnapshot snapshot = Snapshot(await page.SnapshotAsync(token));
                    if (plan.SchemaVersion < 12)
                    {
                        snapshot = snapshot with { Nodes = snapshot.Nodes.Select(node => node.Role is "datagrid" or "gridrow" or "gridcell" ? node with { Role = "none", GridCell = null } : node with { GridCell = null }).ToArray() };
                    }

                    if (plan.SchemaVersion < 11)
                    {
                        snapshot = snapshot with { Nodes = snapshot.Nodes.Select(node => node.Role is "tree" or "treeitem" ? node with { Role = "none", IsExpanded = null, Depth = null, ParentKey = null } : node).ToArray() };
                    }

                    if (plan.SchemaVersion < 9)
                    {
                        snapshot = snapshot with { Nodes = snapshot.Nodes.Select(node => node.Role is "menu" or "menuitem" or "tooltip" ? node with { Role = "none" } : node).ToArray() };
                    }

                    if (plan.SchemaVersion < 8)
                    {
                        snapshot = snapshot with { Nodes = snapshot.Nodes.Select(node => node.Role is "tabview" or "tabitem" or "expander" ? node with { Role = "none", IsExpanded = null } : node).ToArray() };
                    }

                    result = plan.SchemaVersion < 4
                        ? SerializeBounded(LegacySnapshot(snapshot), LegacySnapshotJsonContext.Default.LegacyRemoteSnapshot)
                        : plan.SchemaVersion < 6
                            ? SerializeBounded(SelectionSnapshot(snapshot), LegacySnapshotJsonContext.Default.SelectionRemoteSnapshot)
                            : plan.SchemaVersion < 8
                                ? SerializeBounded(NumericSnapshot(snapshot, plan.SchemaVersion), LegacySnapshotJsonContext.Default.NumericRemoteSnapshot)
                                : plan.SchemaVersion < 11
                                    ? SerializeBounded(ExpandedSnapshot(snapshot), LegacySnapshotJsonContext.Default.ExpandedRemoteSnapshot)
                                    : plan.SchemaVersion < 12
                                        ? SerializeBounded(TreeSnapshot(snapshot), LegacySnapshotJsonContext.Default.TreeRemoteSnapshot)
                                        : SerializeBounded(snapshot, UiAutomationJsonContext.Default.UiRemoteSnapshot);
                    break;
                case "screenshot":
                    result = await page.ScreenshotAsync(token);
                    contentType = "image/png";
                    break;
            }

            if (plan.Kind is "expect" or "expect-value")
            {
                RecordExecution(job, "verification", "succeeded", job.ResolvedTarget);
            }

            return new(result, contentType, [], string.Empty);
        }
        catch (UiAutomationException failure)
        {
            string code = failure.Kind switch
            {
                UiAutomationFailureKind.Timeout => "timeout",
                UiAutomationFailureKind.AmbiguousMatch => "ambiguous-match",
                UiAutomationFailureKind.UnsupportedAction => "unsupported-action",
                UiAutomationFailureKind.TargetChanged => "target-changed",
                UiAutomationFailureKind.HostUnavailable => "host-unavailable",
                _ => "action-failed",
            };
            return new(null, string.Empty, failure.Trace.ToArray(), code);
        }
        catch (OperationCanceledException failure)
        {
            return new(null, string.Empty, failure.Data["Lumyte.UI.Automation.Trace"] as string[] ?? [], "canceled");
        }
        catch (NotSupportedException)
        {
            return new(null, string.Empty, [], "unsupported-action");
        }
        catch (Exception failure)
        {
            return new(null, string.Empty, [], failure.Message == "result-too-large" ? "result-too-large" : "action-failed");
        }
    }

    private byte[] SerializeBounded<T>(T value, JsonTypeInfo<T> type)
    {
        // Utf8JsonWriter requests its working span before encoding a large field.
        var buffer = new BoundedJsonBuffer(checked((int)_options.MaximumArtifactBytes));
        using var writer = new Utf8JsonWriter(buffer);
        JsonSerializer.Serialize(writer, value, type);
        writer.Flush();
        return buffer.ToArray();
    }

    private void Finish(Job job, Outcome outcome)
    {
        bool canceled = job.State == "CancelRequested";
        job.State = canceled ? job.Code == "job-timeout" ? "TimedOut" : "Canceled" : outcome.Code == string.Empty ? "Succeeded" : outcome.Code == "timeout" ? "TimedOut" : "Failed";
        if (!canceled)
        {
            job.Code = outcome.Code;
        }

        byte[]? trace = null;
        bool traceTooLarge = false;
        try
        {
            trace = outcome.Trace.Length == 0 ? null : SerializeBounded(outcome.Trace.TakeLast(64).ToArray(), UiAutomationJsonContext.Default.StringArray);
        }
        catch (InvalidOperationException failure) when (failure.Message == "result-too-large")
        {
            traceTooLarge = true;
        }

        byte[]? result = canceled ? null : outcome.Result;
        long bytes = (result?.LongLength ?? 0) + (trace?.LongLength ?? 0);
        if (traceTooLarge || (result?.LongLength ?? 0) > _options.MaximumArtifactBytes || (trace?.LongLength ?? 0) > _options.MaximumArtifactBytes || bytes > _options.MaximumStoredArtifactBytes - _artifactBytes)
        {
            job.State = "Failed";
            job.Code = "result-too-large";
        }
        else
        {
            job.ResultId = result is null ? null : Store(job, result, outcome.ContentType);
            job.TraceId = trace is null ? null : Store(job, trace, "application/json");
        }

        job.Completed = _clock.GetTimestamp();
        job.Revision++;
        job.Task = null;
        job.Plan = null;
        job.Host = null;
        job.RegisteredSurface = null;
        job.Cancellation.Dispose();
        Audit("complete", job);
    }

    private Guid Store(Job job, byte[] bytes, string contentType)
    {
        var id = Guid.NewGuid();
        byte[] fixedBytes = (byte[])bytes.Clone();
        _artifacts.Add(id, new(id, job.Id, fixedBytes, contentType, Convert.ToHexString(SHA256.HashData(fixedBytes))));
        _artifactBytes += bytes.LongLength;
        return id;
    }

    private void Forget(Job job)
    {
        foreach (Guid id in new[] { job.ResultId, job.TraceId, }.OfType<Guid>())
        {
            if (_artifacts.Remove(id, out Artifact? artifact))
            {
                _artifactBytes -= artifact.Bytes.LongLength;
            }
        }

        _jobs.Remove(job.Id);
        job.Cancellation.Dispose();
    }

    private class TrackedHost(IUiAutomationHost host, Job job) : IUiAutomationHost, IUiAutomationRoutingHost, IUiAutomationTextHost, IUiAutomationImeHost, IUiAutomationTargetObserver, IUiAutomationInputObserver
    {
        private readonly HashSet<Key> _requestedKeys = [];
        private UiRemoteExecutionTarget? _dispatchTarget;
        private bool _dispatchRequested;

        public TimeProvider TimeProvider => host.TimeProvider;

        private IUiAutomationTextHost Text => host as IUiAutomationTextHost ?? throw new NotSupportedException();

        private IUiAutomationImeHost Ime => host as IUiAutomationImeHost ?? throw new NotSupportedException();

        public void Fill(UiSurface surface, UiAutomationId editor, string text)
        {
            UiAutomationSnapshot snapshot = surface.CaptureAutomationSnapshot();
            UiAutomationNode? node = snapshot.Nodes.FirstOrDefault(candidate => candidate.Id == editor);
            UiRemoteExecutionTarget? target = node is null ? null : Geometry(snapshot, node);
            RecordExecution(job, "fill", "attempted", target);
            Text.Fill(surface, editor, text);
            RecordExecution(job, "fill", "applied", target);
        }

        public void ObserveTarget(UiAutomationSnapshot snapshot, UiAutomationNode? node) => job.ResolvedTarget = node is null ? null : Geometry(snapshot, node);

        public string ReadValue(UiSurface surface, UiAutomationId editor) => Text.ReadValue(surface, editor);

        public UiImeCandidateSnapshot? CaptureImeCandidates(UiSurface surface) => Ime.CaptureImeCandidates(surface);

        public ValueTask<UiImeCandidateResult> ExecuteImeCandidateAsync(UiImeCandidateCommand command, CancellationToken cancellationToken = default) => Ime.ExecuteImeCandidateAsync(command, cancellationToken);

        public async ValueTask<IUiAutomationInputLease> AcquireTextInputAsync(CancellationToken cancellationToken = default)
        {
            IUiAutomationInputLease lease = await Text.AcquireTextInputAsync(cancellationToken);
            job.MarkInputSent();
            return lease;
        }

        public async ValueTask<IUiAutomationInputLease> AcquireImeCandidateInputAsync(UiImeCandidateToken token, CancellationToken cancellationToken = default)
        {
            IUiAutomationInputLease lease = await Ime.AcquireImeCandidateInputAsync(token, cancellationToken);
            job.MarkInputSent();
            return lease;
        }

        public ValueTask<T> RunOnUiThreadAsync<T>(Func<UiSurface, T> action, CancellationToken cancellationToken = default) => host.RunOnUiThreadAsync(
 surface =>
        {
            if (!ReferenceEquals(surface, job.RegisteredSurface))
            {
                throw new ObjectDisposedException(nameof(IUiAutomationHost), "The registered surface was replaced.");
            }

            Job? previous = _currentOperation.Value;
            _currentOperation.Value = job;
            try
            {
                return action(surface);
            }
            finally
            {
                _currentOperation.Value = previous;
            }
        },
 cancellationToken);

        public UiPointerProbe ProbePointer(UiSurface surface, Vector2 position) => host is IUiAutomationRoutingHost routing ? routing.ProbePointer(surface, position) : surface.ProbePointer(position);

        public UiAutomationId? ProbeWheel(UiSurface surface, Vector2 position) => host is IUiAutomationRoutingHost routing ? routing.ProbeWheel(surface, position) : surface.ProbeWheel(position);

        public bool CanReceiveKeys(UiSurface surface) => host is not IUiAutomationRoutingHost routing || routing.CanReceiveKeys(surface);

        public bool Dispatch(UiSurface surface, UiInput input) => host is IUiAutomationRoutingHost routing ? routing.Dispatch(surface, input) : surface.Dispatch(input);

        public void ObserveInput(UiSurface surface, UiInput input, bool dispatched)
        {
            if (!dispatched)
            {
                _dispatchTarget = null;
                if (input is UiPointerInput { Phase: UiPointerPhase.Down or UiPointerPhase.Up } || input is UiKeyInput)
                {
                    try
                    {
                        _dispatchTarget = InputTarget(surface, input, ProbePointer);
                    }
                    catch (Exception)
                    {
                        // Optional geometry must never interrupt or duplicate actual input delivery.
                    }
                }

                if (input is UiKeyInput key)
                {
                    _dispatchRequested = key.IsDown
                        ? job.Plan is { Kind: "press" } plan && plan.Key == key.Key.ToString() && _dispatchTarget?.ElementId == job.ResolvedTarget?.ElementId
                        : _requestedKeys.Contains(key.Key);
                }
            }

            Record(input, dispatched ? "dispatched" : "attempted", _dispatchTarget);
            if (dispatched && input is UiKeyInput requested && _dispatchRequested)
            {
                if (requested.IsDown)
                {
                    _requestedKeys.Add(requested.Key);
                }
                else
                {
                    _requestedKeys.Remove(requested.Key);
                }
            }
        }

        public ValueTask NextFrameAsync(CancellationToken cancellationToken = default) => host.NextFrameAsync(cancellationToken);

        public async ValueTask<IUiAutomationInputLease> AcquireInputAsync(CancellationToken cancellationToken = default)
        {
            IUiAutomationInputLease lease = await host.AcquireInputAsync(cancellationToken);
            job.MarkInputSent();
            return lease;
        }

        protected void SetFrameMetadata(UiAutomationSnapshot? snapshot)
        {
            lock (job.ExecutionGate)
            {
                job.FrameMetadata = snapshot is null ? null : FrameMetadata(snapshot);
            }
        }

        private void Record(UiInput input, string outcome, UiRemoteExecutionTarget? target)
        {
            if (input is UiPointerInput { Phase: UiPointerPhase.Down or UiPointerPhase.Up } pointer)
            {
                RecordExecution(job, "pointer", outcome + "-" + pointer.Phase.ToString().ToLowerInvariant(), target, position: new(pointer.Position.X, pointer.Position.Y));
            }
            else if (input is UiKeyInput key)
            {
                string origin = _dispatchRequested ? string.Empty : "-focus-or-modifier";
                RecordExecution(job, "key", outcome + origin + (key.IsDown ? "-down" : "-up"), target, SafeKey(key.Key), key.Modifiers.ToString());
            }
        }
    }

    private sealed class TrackedScreenshotHost(IUiAutomationHost host, Job job, IUiAutomationScreenshotHost screenshot) : TrackedHost(host, job), IUiAutomationScreenshotHost
    {
        public async ValueTask<byte[]> CapturePngAsync(CancellationToken cancellationToken = default)
        {
            if (screenshot is IUiAutomationFrameScreenshotHost frames)
            {
                UiAutomationCapturedFrame frame = await frames.CaptureFrameAsync(cancellationToken);
                SetFrameMetadata(frame.Snapshot);

                return frame.Png;
            }

            return await screenshot.CapturePngAsync(cancellationToken);
        }
    }
}
