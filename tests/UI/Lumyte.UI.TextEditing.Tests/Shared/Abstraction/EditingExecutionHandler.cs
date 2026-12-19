using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using Lumyte.Diagnostics;
using Lumyte.Diagnostics.Transport;
using Lumyte.Diagnostics.UI.Automation;
using Lumyte.UI.Automation;
using Lumyte.UI.SampleSupport;
using Lumyte.UI.TextEditing.Automation;
using Xunit;

namespace Lumyte.UI.TextEditing.Tests;

/// <summary>Provides in-memory request delivery and an optional borrowed capture backend.</summary>
public sealed partial class ConnectionTests
{
    private sealed class EditingExecutionScope(Fixture fixture, Func<UiSampleAutomationHost, IUiAutomationHost>? wrapHost = null, Action? release = null) : IDisposable
    {
        internal Fixture Fixture { get; } = fixture;

        internal Func<UiSampleAutomationHost, IUiAutomationHost>? WrapHost { get; } = wrapHost;

        public void Dispose()
        {
            if (release is null)
            {
                Fixture.Dispose();
            }
            else
            {
                release();
            }
        }
    }

    private sealed class EditingExecutionHandler : HttpMessageHandler
    {
        private readonly ConcurrentQueue<(OperationInvocation? Invocation, TaskCompletionSource<HttpResponseMessage> Completion)> _requests = new();
        private readonly TaskCompletionSource<Guid> _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly Thread _thread;
        private readonly Func<EditingExecutionScope>? _createScope;
        private bool _stop;
        private Exception? _fault;

        internal EditingExecutionHandler(Func<EditingExecutionScope>? createScope = null)
        {
            _createScope = createScope;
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
                using EditingExecutionScope scope = _createScope?.Invoke() ?? new(new Fixture(multipleEditors: true));
                Fixture fixture = scope.Fixture;
                var host = new UiSampleAutomationHost(fixture.Surface, _ =>
                {
                    fixture.Pump();
                    return ValueTask.CompletedTask;
                });
                IUiAutomationHost screenshot = scope.WrapHost?.Invoke(host) ?? host;
                var editing = new UiTextAutomationHost(screenshot, fixture.Connection, allowTextInspection: true);
                using var runtime = new UiAutomationDiagnosticsRuntime(TimeProvider.System, new());
                using UiAutomationDiagnosticRegistration registration = runtime.Register("editor", fixture.Surface, editing, new() { AllowInput = true, AllowTextInput = true, AllowTextInspection = true, AllowScreenshots = scope.WrapHost is not null });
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
