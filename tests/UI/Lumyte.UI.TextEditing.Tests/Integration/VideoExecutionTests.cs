using System.Collections.Concurrent;
using System.Net;
using System.Numerics;
using System.Text.Json;
using Lumyte.Diagnostics;
using Lumyte.Diagnostics.Transport;
using Lumyte.Diagnostics.UI.Automation;
using Lumyte.Diagnostics.UI.Automation.Client;
using Lumyte.Diagnostics.UI.Automation.Contracts;
using Lumyte.Graphics.Vulkan;
using Lumyte.UI.Automation;
using Lumyte.UI.SampleSupport;
using Lumyte.UI.TextEditing.Automation;
using Xunit;

namespace Lumyte.UI.TextEditing.Tests;

/// <summary>Category-specific test cases.</summary>
public sealed partial class ConnectionTests
{
    /// <summary>Checks real text replacement and physical editing keys through the actual diagnostic wire and input connection.</summary>
    /// <returns>The asynchronous check.</returns>
    [Fact]
    public async Task DiagnosticExecutionReportsRealTextAndKeyboardWithoutValuesAsync()
    {
        using var handler = new EditingExecutionHandler();
        using var http = new HttpClient(handler) { BaseAddress = new("http://diagnostics/") };
        await using var client = new UiAutomationDiagnosticsClient(http, await handler.Ready);
        UiRemoteTarget target = Assert.Single(await client.ListTargetsAsync());
        await using UiRemoteControl control = await client.AcquireControlAsync(target.Id);
        UiRemoteLocator editor = control.Page.GetByTestId("editor").WithVideoLabel("入力欄");
        const string Secret = "private-not-for-video-abc";
        await editor.FillAsync(Secret);
        await control.Page.Expect(editor).ToHaveValueAsync(Secret);
        await editor.PressAsync("Backspace");
        await control.Page.Expect(editor).ToHaveValueAsync(Secret[..^1]);
        await editor.PressAsync("A", ["Control"]);
        await editor.PressAsync("Delete");
        await control.Page.Expect(editor).ToHaveValueAsync(string.Empty);
        await editor.FillAsync("日本語とemoji🙂");
        await control.Page.Expect(editor).ToHaveValueAsync("日本語とemoji🙂");
        await editor.PressAsync("Enter");
        await control.Page.Expect(editor).ToHaveValueAsync("日本語とemoji🙂");
        UiRemoteJob key = await control.StartAsync(new(2, "press", [new("test-id", Value: "editor")], Key: "Tab", Modifiers: []));
        Assert.Equal("Succeeded", (await key.WaitAsync()).State);
        UiRemoteExecutionInfo info = await key.GetExecutionAsync();
        Assert.Contains(info.Events, e => e.Kind == "key" && e.Key == "Tab" && e.Phase == "dispatched-down");
        await key.ReleaseAsync();
        string execution = string.Join("\n", handler.Execution);
        Assert.DoesNotContain(Secret, execution);
        Assert.DoesNotContain("日本語とemoji", execution);
        Assert.DoesNotContain("\"key\":\"A\"", execution);
        Assert.Contains("Backspace", execution);
        Assert.Contains("Delete", execution);
    }

    /// <summary>Creates an opt-in actual Vulkan recording of text replacement and physical editing commands.</summary>
    /// <returns>The asynchronous check.</returns>
    [RecordingFact]
    public async Task RecordAnnotatedTextAndKeyboardAsync()
    {
        string output = Environment.GetEnvironmentVariable("LUMYTE_TEST_VIDEO_OUTPUT")!;
        using var handler = new EditingExecutionHandler(captureFrames: true);
        using var http = new HttpClient(handler) { BaseAddress = new("http://diagnostics/") };
        await using var client = new UiAutomationDiagnosticsClient(http, await handler.Ready);
        UiRemoteTarget target = Assert.Single(await client.ListTargetsAsync());
        await using UiRemoteControl control = await client.AcquireControlAsync(target.Id);
        UiRemoteLocator editor = control.Page.GetByTestId("editor").WithVideoLabel("入力欄");
        var options = new UiVideoRecordingOptions
        {
            FfmpegPath = Environment.GetEnvironmentVariable("LUMYTE_TEST_FFMPEG")!,
            Width = 960,
            Height = 720,
            EncoderTimeout = TimeSpan.FromSeconds(30),
            Annotations = new()
            {
                Show = UiVideoAnnotationFeatures.ActionText | UiVideoAnnotationFeatures.AssertionText | UiVideoAnnotationFeatures.TargetOutline | UiVideoAnnotationFeatures.ClickIndicator,
                ResultDisplayDuration = TimeSpan.FromSeconds(2),
            },
        };
        await using UiVideoRecording recording = await client.Page(target.Id).StartRecordingAsync(output, options);
        await recording.StepAsync("文字入力と編集キーの確認", async token =>
        {
            await Task.Delay(800, token);
            await editor.FillAsync("Lumyte demo", token);
            await Task.Delay(1000, token);
            await control.Page.Expect(editor).ToHaveValueAsync("Lumyte demo", token);
            await editor.PressAsync("Backspace", cancellationToken: token);
            await Task.Delay(1000, token);
            await control.Page.Expect(editor).ToHaveValueAsync("Lumyte dem", token);
            await editor.PressAsync("A", ["Control"], token);
            await Task.Delay(800, token);
            await editor.PressAsync("Delete", cancellationToken: token);
            await Task.Delay(1000, token);
            await control.Page.Expect(editor).ToHaveValueAsync(string.Empty, token);
            await editor.FillAsync("Keyboard verified", token);
            await Task.Delay(1000, token);
            await editor.PressAsync("Enter", cancellationToken: token);
            await Task.Delay(1000, token);
            await control.Page.Expect(editor).ToHaveValueAsync("Keyboard verified", token);
            await Task.Delay(800, token);
        });
        UiVideoRecordingResult result = await recording.StopAsync();
        Assert.True(File.Exists(result.Path));
        Assert.True(result.CapturedFrames > 5);
        Assert.True(result.EncodedFrames > 150);
        string execution = string.Join("\n", handler.Execution);
        Assert.DoesNotContain("Lumyte demo", execution);
        Assert.DoesNotContain("Keyboard verified", execution);
        Assert.Contains("Backspace", execution);
        Assert.Contains("Enter", execution);
        await File.WriteAllTextAsync(output + ".execution.json", "[" + string.Join(",", handler.Execution) + "]");
    }

    private sealed class RecordingFactAttribute : FactAttribute
    {
        public RecordingFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("LUMYTE_TEST_VIDEO_OUTPUT")) || string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("LUMYTE_TEST_FFMPEG")))
            {
                Skip = "Set LUMYTE_TEST_VIDEO_OUTPUT and LUMYTE_TEST_FFMPEG to run the actual Vulkan recording.";
            }
        }
    }

    private sealed class EditingExecutionHandler : HttpMessageHandler
    {
        private readonly ConcurrentQueue<(OperationInvocation? Invocation, TaskCompletionSource<HttpResponseMessage> Completion)> _requests = new();
        private readonly TaskCompletionSource<Guid> _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly Thread _thread;
        private readonly bool _captureFrames;
        private bool _stop;
        private Exception? _fault;

        internal EditingExecutionHandler(bool captureFrames = false)
        {
            _captureFrames = captureFrames;
            _thread = new Thread(Run) { IsBackground = true };
            _thread.Start();
        }

        internal Task<Guid> Ready => _ready.Task;

        internal ConcurrentQueue<string> Execution { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (Volatile.Read(ref _fault) is { } fault)
            {
                throw new InvalidOperationException("The actual editing fixture failed.", fault);
            }

            OperationInvocation? invocation = request.Method == HttpMethod.Post ? JsonSerializer.Deserialize(await request.Content!.ReadAsByteArrayAsync(cancellationToken), DiagnosticJson.Context.OperationInvocation) : null;
            var completion = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
            _requests.Enqueue((invocation, completion));
            return await completion.Task.WaitAsync(cancellationToken);
        }

        protected override void Dispose(bool disposing)
        {
            Volatile.Write(ref _stop, true);
            Assert.True(_thread.Join(TimeSpan.FromSeconds(10)));
            base.Dispose(disposing);
        }

        private void Run()
        {
            try
            {
                using var fixture = new Fixture(multipleEditors: true);
                var host = new UiSampleAutomationHost(fixture.Surface, _ =>
                {
                    fixture.Pump();
                    return ValueTask.CompletedTask;
                });
                using VulkanDevice? device = _captureFrames ? VulkanDevice.Create() : null;
                if (device is not null)
                {
                    _ = UiSampleScreenshot.CaptureAsync(device, fixture.Surface, Vector2.One, CancellationToken.None).AsTask().GetAwaiter().GetResult();
                }

                IUiAutomationHost screenshot = device is null ? host : new UiSampleScreenshotHost(host, CaptureAsync, CaptureFrameAsync);
                var editing = new UiTextAutomationHost(screenshot, fixture.Connection, allowTextInspection: true);
                async ValueTask<UiAutomationCapturedFrame> CaptureFrameAsync(CancellationToken token)
                {
                    ValueTask<UiAutomationCapturedFrame> capture = await host.RunOnUiThreadAsync(surface => UiSampleScreenshot.CaptureFrameAsync(device!, surface, Vector2.One, token, new(1, 1, 1, 1)), token);
                    return await capture;
                }

                async ValueTask<byte[]> CaptureAsync(CancellationToken token) => (await CaptureFrameAsync(token)).Png;
                using var runtime = new UiAutomationDiagnosticsRuntime(TimeProvider.System, new());
                using UiAutomationDiagnosticRegistration registration = runtime.Register("editor", fixture.Surface, editing, new() { AllowInput = true, AllowTextInput = true, AllowTextInspection = true, AllowScreenshots = device is not null });
                var operations = new DiagnosticOperationSet(new UiAutomationDiagnostics(runtime));
                var session = Guid.NewGuid();
                _ready.SetResult(session);
                long frame = 0;
                try
                {
                    while (!Volatile.Read(ref _stop))
                    {
                        while (_requests.TryDequeue(out (OperationInvocation? Invocation, TaskCompletionSource<HttpResponseMessage> Completion) item))
                        {
                            byte[] body;
                            if (item.Invocation is { } invocation)
                            {
                                var context = new DiagnosticOperationContext(invocation.RequestId, session, new(0, 0), "operator", invocation.ExpectedRevision, CancellationToken.None);
                                DiagnosticOperationResult result = operations.Invoke(invocation.OperationId, invocation.Arguments, context, new HashSet<DiagnosticPermission> { DiagnosticPermission.Observe, DiagnosticPermission.OverrideInput });
                                if (invocation.OperationId is "action-get" or "observe-get" && result.Values is { } terminal && terminal["state"].String is "Succeeded" or "Failed" or "Canceled" or "TimedOut")
                                {
                                    var query = new Dictionary<string, DiagnosticValue> { ["job-id"] = invocation.Arguments["job-id"] };
                                    DiagnosticOperationResult details = operations.Invoke("execution-get", query, context, new HashSet<DiagnosticPermission> { DiagnosticPermission.Observe });
                                    if (details.Values is { } execution)
                                    {
                                        Execution.Enqueue(execution["json"].String!);
                                    }
                                }

                                if (invocation.OperationId == "execution-get" && result.Values is { } values)
                                {
                                    Execution.Enqueue(values["json"].String!);
                                }

                                body = JsonSerializer.SerializeToUtf8Bytes(result, DiagnosticJson.Context.DiagnosticOperationResult);
                            }
                            else
                            {
                                SessionSnapshot[] sessions = [new(session, Guid.NewGuid(), [new(new("ui.automation", "UI automation", 12), operations.Catalog.ToArray())], 0, 0, 0)];
                                body = JsonSerializer.SerializeToUtf8Bytes(sessions, DiagnosticJson.Context.SessionSnapshotArray);
                            }

                            item.Completion.TrySetResult(new(HttpStatusCode.OK) { Content = new ByteArrayContent(body) });
                        }

                        runtime.Advance(new(frame++, 0));
                        fixture.Pump();
                        Thread.Sleep(2);
                    }
                }
                finally
                {
                    runtime.BeginStop();
                    for (int count = 0; !runtime.IsStopped && count < 2000; count++)
                    {
                        runtime.Advance(new(frame++, 0));
                        fixture.Pump();
                        Thread.Sleep(1);
                    }

                    Assert.True(runtime.IsStopped);
                    host.DisposeAsync().AsTask().GetAwaiter().GetResult();
                }
            }
            catch (Exception error)
            {
                Volatile.Write(ref _fault, error);
                _ready.TrySetException(error);
                while (_requests.TryDequeue(out (OperationInvocation? Invocation, TaskCompletionSource<HttpResponseMessage> Completion) item))
                {
                    item.Completion.TrySetException(error);
                }
            }
        }
    }
}
