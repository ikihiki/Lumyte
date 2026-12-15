using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;

namespace Lumyte.Build.Tests;

/// <summary>Checks trusted notification metadata without downloading or executing PR artifacts.</summary>
public sealed partial class ComponentScreeningNotificationTests
{
    private sealed class NotificationFixture
    {
        private int _pullReads;

        public NotificationFixture()
        {
            Run = new JsonObject
            {
                ["event"] = "pull_request",
                ["path"] = ComponentScreeningNotification.WorkflowPath,
                ["repository"] = new JsonObject { ["id"] = 42 },
                ["pull_requests"] = new JsonArray(new JsonObject { ["number"] = 7 }),
                ["id"] = 123,
                ["run_number"] = 10,
                ["run_attempt"] = 1,
                ["head_sha"] = new string('a', 40),
                ["conclusion"] = "success",
            };
        }

        public JsonObject Run { get; }

        public JsonElement RunElement => JsonSerializer.SerializeToElement(Run);

        public string FirstHead { get; set; } = new('a', 40);

        public string FinalHead { get; set; } = new('a', 40);

        public int RequestCount { get; private set; }

        public List<(string Path, string Method, string Body)> Writes { get; } = [];

        private JsonArray Comments { get; } = [];

        public void AddComment(long id, string login, string body) => Comments.Add(new JsonObject
        {
            ["id"] = id,
            ["user"] = new JsonObject { ["login"] = login },
            ["body"] = body,
        });

        public Task<string> PublishAsync() => ComponentScreeningNotification.PublishAsync(
            JsonSerializer.SerializeToElement(new { workflow_run = Run }), "owner/repo", RequestAsync);

        private Task<JsonElement> RequestAsync(string path, string method, string? payload)
        {
            RequestCount++;
            if (method != "GET")
            {
                using var document = JsonDocument.Parse(payload!);
                Writes.Add((path, method, document.RootElement.GetProperty("body").GetString()!));
                return Task.FromResult(JsonSerializer.SerializeToElement(new { id = 90 }));
            }

            if (path == "repos/owner/repo")
            {
                return Task.FromResult(JsonSerializer.SerializeToElement(new { id = 42 }));
            }

            if (path == "repos/owner/repo/pulls/7")
            {
                string sha = _pullReads++ == 0 ? FirstHead : FinalHead;
                return Task.FromResult(JsonSerializer.SerializeToElement(new { head = new { sha }, state = "closed", merged = true }));
            }

            Assert.Contains("/comments?", path, StringComparison.Ordinal);
            return Task.FromResult(JsonSerializer.SerializeToElement(Comments));
        }
    }
}
