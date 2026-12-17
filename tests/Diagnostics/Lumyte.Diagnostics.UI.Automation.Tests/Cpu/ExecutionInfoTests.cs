using System.Text.Json;
using Lumyte.Diagnostics.UI.Automation.Contracts;
using Lumyte.UI;
using Xunit;
using static Lumyte.Diagnostics.UI.Automation.Tests.Harness;

namespace Lumyte.Diagnostics.UI.Automation.Tests;

/// <summary>Checks actual dispatched geometry, key privacy and independent execution-info authorization.</summary>
public sealed class ExecutionInfoTests
{
    /// <summary>Checks pointer coordinates and bounds originate from ordinary dispatch, not a client guess.</summary>
    [Fact]
    public void ActualPointerGeometryAndOwnerIsolation()
    {
        using var h = new Harness();
        UiAutomationNode node = h.Surface.CaptureAutomationSnapshot().Nodes.Single(n => n.TestId == "save");
        Guid control = h.Acquire();
        Guid job = Job(h.Start(Plan("click") with { Position = new(7, 9) }, control));
        Assert.Equal("Succeeded", h.Complete(job, true)["state"].String);
        Dictionary<string, DiagnosticValue> arguments = Args(("job-id", job.ToString("D")));
        string json = Success(h.Call("execution-get", arguments))["json"].String!;
        UiRemoteExecutionInfo info = JsonSerializer.Deserialize(json, UiAutomationJsonContext.Default.UiRemoteExecutionInfo)!;
        UiRemoteExecutionEvent down = Assert.Single(info.Events, e => e.Kind == "pointer" && e.Phase == "dispatched-down");
        Assert.Equal(node.Id.SurfaceId, down.Target!.SurfaceId);
        Assert.Equal(new(node.ClippedBounds.X, node.ClippedBounds.Y, node.ClippedBounds.Width, node.ClippedBounds.Height), down.Target.Bounds);
        Assert.Equal(node.Bounds.X + 7, down.Position!.X);
        Assert.Equal(node.Bounds.Y + 9, down.Position.Y);
        Assert.Equal(240, down.Target.ViewportWidth);
        Assert.Equal(160, down.Target.ViewportHeight);
        Assert.Equal(1, h.Clicks);
        Assert.Equal("not-found", h.Call("execution-get", arguments, actor: "other").Code);
        Assert.Equal(DiagnosticPermission.Observe, h.Operations.Catalog.Single(o => o.Id == "execution-get").RequiredPermission);
        Success(h.Call("action-forget", arguments));
        Assert.Equal("not-found", h.Call("execution-get", arguments).Code);
    }

    /// <summary>Checks a requested Enter is distinct from focus traversal and printable keys are always redacted.</summary>
    [Fact]
    public void PhysicalKeysAreRealAndPrintableValuesAreRedacted()
    {
        using var h = new Harness();
        Guid control = h.Acquire();
        Guid job = Job(h.Start(new(1, "press", [new("test-id", Value: "save")], Key: "Enter", Modifiers: []), control));
        Assert.Equal("Succeeded", h.Complete(job, true)["state"].String);
        string json = Success(h.Call("execution-get", Args(("job-id", job.ToString("D")))))["json"].String!;
        UiRemoteExecutionInfo info = JsonSerializer.Deserialize(json, UiAutomationJsonContext.Default.UiRemoteExecutionInfo)!;
        Assert.Contains(info.Events, e => e.Kind == "key" && e.Phase == "dispatched-down" && e.Key == "Enter");
        Assert.Equal(1, h.Clicks);
        Success(h.Call("action-forget", Args(("job-id", job.ToString("D")))));
        Guid printable = Job(h.Start(new(1, "press", [new("test-id", Value: "save")], Key: "A", Modifiers: []), control, sequence: 2));
        Assert.Equal("Succeeded", h.Complete(printable, true)["state"].String);
        string redacted = Success(h.Call("execution-get", Args(("job-id", printable.ToString("D")))))["json"].String!;
        UiRemoteExecutionInfo safe = JsonSerializer.Deserialize(redacted, UiAutomationJsonContext.Default.UiRemoteExecutionInfo)!;
        Assert.Contains(safe.Events, e => e.Kind == "key" && e.Phase == "dispatched-down" && e.Key == "Redacted");
        Assert.DoesNotContain("\"key\":\"A\"", redacted);
        Assert.DoesNotContain("保存", redacted);
    }
}
