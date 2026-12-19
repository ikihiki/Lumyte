using System.Numerics;
using Lumyte.Diagnostics.UI.Automation.Client;
using Lumyte.Diagnostics.UI.Automation.Contracts;
using Lumyte.Graphics.Vulkan;
using Lumyte.UI.Automation;
using Lumyte.UI.SampleSupport;
using Xunit;

namespace Lumyte.UI.TextEditing.Tests;

/// <summary>Category-specific test cases.</summary>
public sealed partial class ConnectionTests
{
    /// <summary>Creates an opt-in actual Vulkan recording of text replacement and physical editing commands.</summary>
    /// <returns>The asynchronous check.</returns>
    [Trait("Execution", "Gpu")]
    [RecordingFact]
    public async Task RecordAnnotatedTextAndKeyboardAsync()
    {
        string output = Environment.GetEnvironmentVariable("LUMYTE_TEST_VIDEO_OUTPUT")!;
        using var handler = new EditingExecutionHandler(CreateRecordingScope);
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

    private static EditingExecutionScope CreateRecordingScope()
    {
        var engine = new Lumyte.Graphics.Text.Parley.ParleyTextEngine2D();
        Fixture? fixture = null;
        VulkanDevice? device = null;
        try
        {
            using Stream font = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fonts/DejaVuSans.ttf"));
            string family = engine.AddFont(font);
            fixture = new Fixture(multipleEditors: true, layoutProvider: new Lumyte.UI.TextEditing.Parley.ParleyUiTextLayoutProvider(engine, new() { FontFamily = family }));
            device = VulkanDevice.Create();
            Fixture capturedFixture = fixture;
            VulkanDevice capturedDevice = device;
            _ = UiSampleScreenshot.CaptureAsync(device, fixture.Surface, Vector2.One, CancellationToken.None).AsTask().GetAwaiter().GetResult();
            IUiAutomationHost WrapHost(UiSampleAutomationHost host)
            {
                async ValueTask<UiAutomationCapturedFrame> CaptureFrameAsync(CancellationToken token)
                {
                    ValueTask<UiAutomationCapturedFrame> capture = await host.RunOnUiThreadAsync(surface => UiSampleScreenshot.CaptureFrameAsync(capturedDevice, surface, Vector2.One, token, new(1, 1, 1, 1)), token);
                    return await capture;
                }

                async ValueTask<byte[]> CaptureAsync(CancellationToken token) => (await CaptureFrameAsync(token)).Png;
                return new UiSampleScreenshotHost(host, CaptureAsync, CaptureFrameAsync);
            }

            return new(fixture, WrapHost, () =>
            {
                try
                {
                    capturedDevice.Dispose();
                }
                finally
                {
                    try
                    {
                        capturedFixture.Dispose();
                    }
                    finally
                    {
                        engine.Dispose();
                    }
                }
            });
        }
        catch
        {
            try
            {
                device?.Dispose();
            }
            finally
            {
                try
                {
                    fixture?.Dispose();
                }
                finally
                {
                    engine.Dispose();
                }
            }

            throw;
        }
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
}
