using System.Text.Json.Nodes;
using Xunit;

namespace Lumyte.Build.Tests;

/// <summary>Checks trusted notification metadata without downloading or executing PR artifacts.</summary>
public sealed partial class ComponentScreeningNotificationTests
{
    /// <summary>Posts matching final heads even after their PR is merged.</summary>
    /// <returns>The asynchronous assertion.</returns>
    [Fact]
    public async Task MatchingMergedHeadPostsLinkAsync()
    {
        var fixture = new NotificationFixture();
        Assert.Equal("published", await fixture.PublishAsync());
        (string Path, string Method, string Body) write = Assert.Single(fixture.Writes);
        Assert.Equal("POST", write.Method);
        Assert.Contains("actions/runs/123", write.Body, StringComparison.Ordinal);
        Assert.Contains(new string('a', 40), write.Body, StringComparison.Ordinal);
    }

    /// <summary>Rejects results for superseded commits before posting.</summary>
    /// <returns>The asynchronous assertion.</returns>
    [Fact]
    public async Task ObsoleteHeadNeverPostsAsync()
    {
        var fixture = new NotificationFixture { FirstHead = new string('b', 40) };
        Assert.Equal("obsolete head", await fixture.PublishAsync());
        Assert.Empty(fixture.Writes);
    }

    /// <summary>Rechecks the head immediately before updating the comment.</summary>
    /// <returns>The asynchronous assertion.</returns>
    [Fact]
    public async Task HeadMovingDuringLookupNeverPostsAsync()
    {
        var fixture = new NotificationFixture { FinalHead = new string('b', 40) };
        Assert.Equal("obsolete head", await fixture.PublishAsync());
        Assert.Empty(fixture.Writes);
    }

    /// <summary>Keeps newer runs and newer attempts of the same run.</summary>
    /// <returns>The asynchronous assertion.</returns>
    [Fact]
    public async Task NewerResultsAreNotOverwrittenAsync()
    {
        var fixture = new NotificationFixture();
        fixture.AddComment(6, "github-actions[bot]", ComponentScreeningNotification.Marker + "\n<!-- run: 11 attempt: 1 -->");
        Assert.Equal("newer result already published", await fixture.PublishAsync());
        Assert.Empty(fixture.Writes);
        Assert.False(ComponentScreeningNotification.ShouldReplace("<!-- run: 10 attempt: 2 -->", fixture.RunElement));
    }

    /// <summary>Only modifies comments owned by the Actions bot.</summary>
    /// <returns>The asynchronous assertion.</returns>
    [Fact]
    public async Task UpdatesOnlyBotOwnedCommentAsync()
    {
        var fixture = new NotificationFixture();
        fixture.AddComment(5, "human", ComponentScreeningNotification.Marker);
        fixture.AddComment(6, "github-actions[bot]", ComponentScreeningNotification.Marker + "\n<!-- run: 9 attempt: 1 -->");
        Assert.Equal("published", await fixture.PublishAsync());
        (string Path, string Method, string Body) write = Assert.Single(fixture.Writes);
        Assert.Equal("repos/owner/repo/issues/comments/6", write.Path);
        Assert.Equal("PATCH", write.Method);
    }

    /// <summary>Does not infer a destination when association metadata is missing.</summary>
    /// <returns>The asynchronous assertion.</returns>
    [Fact]
    public async Task MissingAssociationDoesNotGuessAsync()
    {
        var fixture = new NotificationFixture();
        fixture.Run["pull_requests"] = new JsonArray();
        Assert.Contains("missing", await fixture.PublishAsync(), StringComparison.Ordinal);
        Assert.Empty(fixture.Writes);
    }

    /// <summary>Ignores completion events from other workflows.</summary>
    /// <returns>The asynchronous assertion.</returns>
    [Fact]
    public async Task OtherWorkflowDoesNotCallApiAsync()
    {
        var fixture = new NotificationFixture();
        fixture.Run["path"] = ".github/workflows/other.yml";
        Assert.Equal("ignored workflow", await fixture.PublishAsync());
        Assert.Equal(0, fixture.RequestCount);
    }

    /// <summary>Rejects cross-repository result metadata.</summary>
    /// <returns>The asynchronous assertion.</returns>
    [Fact]
    public async Task RepositoryMismatchFailsClosedAsync()
    {
        var fixture = new NotificationFixture();
        fixture.Run["repository"]!["id"] = 43;
        await Assert.ThrowsAsync<InvalidOperationException>(fixture.PublishAsync);
        Assert.Empty(fixture.Writes);
    }

    /// <summary>Does not describe cancellation, failure, timeout or missing outcomes as success.</summary>
    /// <param name="conclusion">The GitHub completion conclusion.</param>
    [Theory]
    [InlineData("failure")]
    [InlineData("timed_out")]
    [InlineData("cancelled")]
    [InlineData("skipped")]
    [InlineData(null)]
    public void UnsuccessfulConclusionsAreNotClean(string? conclusion)
    {
        var fixture = new NotificationFixture();
        fixture.Run["conclusion"] = conclusion;
        Assert.DoesNotContain("測定処理が完了しました", ComponentScreeningNotification.CreateBody(fixture.RunElement, "owner/repo"), StringComparison.Ordinal);
    }

    /// <summary>Validates full identities rather than accepting substring or newline matches.</summary>
    [Fact]
    public void InvalidIdentityIsRejected()
    {
        var fixture = new NotificationFixture();
        fixture.Run["head_sha"] = new string('a', 40) + "\n";
        Assert.Throws<InvalidOperationException>(() => ComponentScreeningNotification.CreateBody(fixture.RunElement, "owner/repo"));
        fixture.Run["head_sha"] = new string('a', 40);
        Assert.Throws<InvalidOperationException>(() => ComponentScreeningNotification.CreateBody(fixture.RunElement, "owner/repo\n"));
    }
}
