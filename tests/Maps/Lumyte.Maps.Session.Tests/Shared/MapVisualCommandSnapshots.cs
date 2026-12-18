using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Tests;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Checks map lowering at the 2D boundary against checked-in command contracts, never fake pixels.</summary>
public sealed partial class MapVisualTests : IDisposable
{
    private readonly List<string[]> _commandFrames = [];
    private string[][]? _expectedCommandFrames;
    private string? _commandScenario;

    /// <summary>Checks the full scenario frame count or writes an explicitly requested expectation update.</summary>
    public void Dispose()
    {
        if (_commandScenario is null)
        {
            return;
        }

        string path = CommandSnapshotPath(_commandScenario);
        if (Environment.GetEnvironmentVariable("LUMYTE_UPDATE_FAKE2D") == "1")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using FileStream output = File.Create(path);
            using var compressed = new GZipStream(output, CompressionLevel.SmallestSize);
            JsonSerializer.Serialize(compressed, _commandFrames);
        }
        else if (_expectedCommandFrames is not null)
        {
            Assert.Equal(_expectedCommandFrames.Length, _commandFrames.Count);
        }
    }

    private static string CommandSnapshotPath(string scenario)
        => Path.Combine(AppContext.BaseDirectory, "Fixtures", "Fake2D", scenario + ".verified.json.gz");

    private async Task<byte[]> RecordCommandsAsync(
        IGraphicDevice device,
        DrawList2D? direct,
        DrawingSceneReadLease2D? retained,
        float dpi,
        MapSpriteAtlasUse? spriteUse = null,
        MapSpriteCatalogUse? spriteCatalogUse = null,
        [CallerMemberName] string scenario = "")
    {
        var canvas = new Fake2D();
        canvas.Begin();
        canvas.Scale(new(dpi));
        if (direct is not null)
        {
            canvas.Replay(direct);
        }
        else
        {
            Assert.NotNull(retained);
            foreach (DrawingSceneEntry2D entry in ((IDrawingSceneSource2D)retained).Entries)
            {
                if (!entry.Visible)
                {
                    continue;
                }

                Assert.Null(entry.CameraTransform);
                Assert.Null(entry.GeometryClip);
                canvas.Save();
                foreach (DrawingSceneClip2D clip in entry.Clips)
                {
                    canvas.ApplyClip(clip.Path, clip.Rule, clip.Transform);
                }

                canvas.ConcatTransform(entry.Transform);
                canvas.Replay(entry.Content);
                canvas.Restore();
            }
        }

        string[] descriptions = canvas.End().Commands.Select(Fake2D.Describe).ToArray();
        string snapshot = JsonSerializer.Serialize(descriptions, new JsonSerializerOptions { WriteIndented = true });
        _commandScenario ??= scenario;
        Assert.Equal(_commandScenario, scenario);
        int frame = _commandFrames.Count;
        _commandFrames.Add(descriptions);
        if (Environment.GetEnvironmentVariable("LUMYTE_UPDATE_FAKE2D") != "1")
        {
            if (_expectedCommandFrames is null)
            {
                string path = CommandSnapshotPath(scenario);
                Assert.True(File.Exists(path), "Missing fixed Fake2D contract: " + scenario);
                using FileStream input = File.OpenRead(path);
                using var compressed = new GZipStream(input, CompressionMode.Decompress);
                _expectedCommandFrames = JsonSerializer.Deserialize<string[][]>(compressed);
                Assert.NotNull(_expectedCommandFrames);
            }

            Assert.InRange(frame, 0, _expectedCommandFrames.Length - 1);
            Assert.Equal(_expectedCommandFrames[frame], descriptions);
        }

        // Atlas owners still observe a completed submission before their borrow is retired.
        // The managed device only records ownership: it neither executes shaders nor produces pixels.
        using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
        commands.Finish();
        using IGraphicsSubmission submission = device.Queue.Submit([commands]);
        spriteUse?.AttachSubmission(submission);
        spriteCatalogUse?.AttachSubmission(submission);
        await submission.WaitAsync();
        spriteUse?.Retire();
        spriteCatalogUse?.Retire();
        return Encoding.UTF8.GetBytes(snapshot);
    }
}
