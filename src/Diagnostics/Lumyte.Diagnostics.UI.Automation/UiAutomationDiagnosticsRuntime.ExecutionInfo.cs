using System.Globalization;
using System.Numerics;
using System.Text.Json;
using Lumyte.Diagnostics.UI.Automation.Contracts;
using Lumyte.Input.Abstractions;
using Lumyte.UI;

namespace Lumyte.Diagnostics.UI.Automation;

/// <summary>Owns bounded UI jobs and detached results on one diagnostic execution owner.</summary>
public sealed partial class UiAutomationDiagnosticsRuntime
{
    internal DiagnosticResult<UiAutomationTargetsReceipt> ReadExecution(DiagnosticOperationContext context, string jobId)
    {
        Verify();
        if (!_jobs.TryGetValue(Id(jobId), out Job? job) || job.Session != context.SessionId || job.Actor != context.ActorId)
        {
            return Reject<UiAutomationTargetsReceipt>("not-found");
        }

        if (Expired(job))
        {
            Forget(job);
            return Reject<UiAutomationTargetsReceipt>("not-found");
        }

        UiRemoteExecutionInfo info;
        lock (job.ExecutionGate)
        {
            info = new(1, job.Id, job.TargetId, job.Operation, job.State, job.DroppedExecutionEvents, job.Execution.ToArray(), job.FrameMetadata);
        }

        string json = JsonSerializer.Serialize(info, UiAutomationJsonContext.Default.UiRemoteExecutionInfo);
        return json.Length <= 32768 ? DiagnosticResult<UiAutomationTargetsReceipt>.Success(new(json)) : Reject<UiAutomationTargetsReceipt>("result-too-large");
    }

    private static UiRemoteExecutionTarget Geometry(UiAutomationSnapshot snapshot, UiAutomationNode node) => new(snapshot.SurfaceId, node.Id.Value.ToString(CultureInfo.InvariantCulture), new(node.ClippedBounds.X, node.ClippedBounds.Y, node.ClippedBounds.Width, node.ClippedBounds.Height), snapshot.ViewportSize.X, snapshot.ViewportSize.Y);

    private static UiRemoteFrameMetadata FrameMetadata(UiAutomationSnapshot snapshot) => new(snapshot.SurfaceId, snapshot.ViewportSize.X, snapshot.ViewportSize.Y, snapshot.Nodes.Where(node => node.IsVisible && !node.IsTransitioning && node.ClippedBounds.Width > 0 && node.ClippedBounds.Height > 0).Take(64).Select(node => Geometry(snapshot, node)).ToArray());

    private static string SafeKey(Key key) => key.ToString() is "Enter" or "Tab" or "Escape" or "Backspace" or "Delete" or "Home" or "End" or "PageUp" or "PageDown" or "Left" or "Right" or "Up" or "Down" or "ArrowLeft" or "ArrowRight" or "ArrowUp" or "ArrowDown" or "LeftControl" or "RightControl" or "LeftShift" or "RightShift" or "LeftAlt" or "RightAlt" or "LeftMeta" or "RightMeta" ? key.ToString() : "Redacted";

    private static UiRemoteExecutionTarget? InputTarget(UiSurface surface, UiInput input, Func<UiSurface, Vector2, UiPointerProbe> probe)
    {
        UiAutomationSnapshot snapshot = surface.CaptureAutomationSnapshot();
        UiAutomationId? id = input is UiPointerInput pointer ? probe(surface, pointer.Position).ActivationTarget : snapshot.Nodes.FirstOrDefault(node => node.IsFocused)?.Id;
        UiAutomationNode? node = snapshot.Nodes.FirstOrDefault(node => node.Id == id);
        return node is null ? null : Geometry(snapshot, node);
    }

    private static void RecordExecution(Job job, string kind, string phase, UiRemoteExecutionTarget? target, string key = "", string modifiers = "", UiRemotePoint? position = null)
    {
        lock (job.ExecutionGate)
        {
            if (job.Execution.Count == 32)
            {
                job.DroppedExecutionEvents++;
                return;
            }

            job.Execution.Add(new(job.Execution.Count + 1, kind, phase, key, modifiers, position, target));
        }
    }
}
