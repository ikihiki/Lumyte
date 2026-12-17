using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace Lumyte.Diagnostics.UI.Automation.Client;

internal sealed class FfmpegUiVideoEncoder : IUiVideoEncoder
{
    private readonly UiVideoRecordingOptions _options;
    private readonly string _destination;
    private readonly string _directory;
    private readonly string _temporary;
    private readonly Process _process;
    private readonly Task<string> _errors;
    private readonly VideoAnnotationSession? _annotations;

    internal FfmpegUiVideoEncoder(string path, UiVideoRecordingOptions options, VideoAnnotationSession? annotations = null)
    {
        options.Validate();
        _annotations = annotations;
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        _destination = Path.GetFullPath(path);
        if (!string.Equals(Path.GetExtension(_destination), ".webm", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("The recording destination must have a .webm extension.", nameof(path));
        }

        if (File.Exists(_destination) || Directory.Exists(_destination))
        {
            throw new IOException("The recording destination already exists.");
        }

        _options = options;
        _directory = Path.Combine(Path.GetDirectoryName(_destination)!, ".lumyte-video-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        _temporary = Path.Combine(_directory, "recording.webm");
        var start = new ProcessStartInfo(options.FfmpegPath)
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        string size = FormattableString.Invariant($"scale={options.Width}:{options.Height}:force_original_aspect_ratio=decrease,pad={options.Width}:{options.Height}:(ow-iw)/2:(oh-ih)/2,setsar=1");
        foreach (string argument in new[]
        {
            "-nostdin", "-hide_banner", "-loglevel", "error", "-xerror", "-n", "-f", "image2pipe", "-framerate",
            options.FramesPerSecond.ToString(CultureInfo.InvariantCulture), "-vcodec", "png", "-i", "pipe:0",
            "-an", "-vf", size, "-c:v", "libvpx", "-pix_fmt", "yuv420p", "-deadline", "realtime",
            "-cpu-used", "8", "-threads", "2", "-b:v", "2M", "-f", "webm", _temporary,
        })
        {
            start.ArgumentList.Add(argument);
        }

        _process = new Process { StartInfo = start };
        try
        {
            if (!_process.Start())
            {
                throw new IOException("FFmpeg did not start.");
            }
        }
        catch
        {
            _process.Dispose();
            Directory.Delete(_directory, true);
            throw;
        }

        _errors = ReadErrorsAsync(_process.StandardError);
    }

    internal string Destination => _destination;

    public async ValueTask WriteAsync(ReadOnlyMemory<byte> png, CancellationToken cancellationToken)
    {
        if (png.Length < 8 || !png.Span[..8].SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }))
        {
            throw new InvalidDataException("The screenshot is not a PNG image.");
        }

        CheckBudget();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_options.EncoderTimeout);
        await _process.StandardInput.BaseStream.WriteAsync(png, timeout.Token);
        if (_process.HasExited)
        {
            throw new IOException("FFmpeg exited before recording stopped: " + await _errors);
        }

        _annotations?.RecordFrame(png);
    }

    public async Task CompleteAsync(CancellationToken cancellationToken)
    {
        _process.StandardInput.Close();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_options.EncoderTimeout);
        await _process.WaitForExitAsync(timeout.Token);
        string errors = await _errors;
        if (_process.ExitCode != 0)
        {
            throw new IOException("FFmpeg encoding failed: " + errors);
        }

        cancellationToken.ThrowIfCancellationRequested();
        CheckBudget();
        if (!File.Exists(_temporary) || new FileInfo(_temporary).Length == 0)
        {
            throw new IOException("FFmpeg produced no video.");
        }

        string completed = _temporary;
        if (_annotations is not null)
        {
            string script = Path.Combine(_directory, "annotations.ass");
            _annotations.WriteAss(script);
            completed = Path.Combine(_directory, "annotated.webm");
            await OverlayAsync(completed, timeout.Token);
            if (new FileInfo(completed).Length > _options.MaximumOutputBytes)
            {
                throw new IOException("The annotated recording exceeded its output byte budget.");
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        File.Move(completed, _destination, overwrite: false);
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            if (!_process.HasExited)
            {
                try
                {
                    _process.Kill(entireProcessTree: true);
                }
                catch (InvalidOperationException) when (_process.HasExited)
                {
                    // The process exited between the check and kill.
                }
            }

            await _process.WaitForExitAsync();
            await _errors;
        }
        finally
        {
            _process.Dispose();
            Directory.Delete(_directory, recursive: true);
        }
    }

    private static async Task<string> ReadErrorsAsync(StreamReader reader)
    {
        var message = new StringBuilder();
        char[] buffer = new char[1024];
        int count;
        while ((count = await reader.ReadAsync(buffer.AsMemory())) != 0)
        {
            int retained = Math.Min(count, 8192 - message.Length);
            message.Append(buffer, 0, retained);
        }

        return message.ToString();
    }

    private async Task OverlayAsync(string output, CancellationToken token)
    {
        var start = new ProcessStartInfo(_options.FfmpegPath)
        {
            UseShellExecute = false,
            RedirectStandardError = true,
            CreateNoWindow = true,
            WorkingDirectory = _directory,
        };
        foreach (string argument in new[]
        {
            "-nostdin", "-hide_banner", "-loglevel", "error", "-xerror", "-n", "-i", _temporary,
            "-an", "-vf", "ass=annotations.ass", "-c:v", "libvpx", "-pix_fmt", "yuv420p", "-deadline", "realtime",
            "-cpu-used", "8", "-threads", "2", "-b:v", "2M", "-f", "webm", output,
        })
        {
            start.ArgumentList.Add(argument);
        }

        using Process process = Process.Start(start) ?? throw new IOException("Annotation encoder did not start.");
        Task<string> errors = ReadErrorsAsync(process.StandardError);
        try
        {
            await process.WaitForExitAsync(token);
            if (process.ExitCode != 0)
            {
                throw new IOException("Annotation encoding failed: " + await errors);
            }
        }
        finally
        {
            if (!process.HasExited)
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (InvalidOperationException) when (process.HasExited)
                {
                    // Exit won the race with cancellation.
                }
            }

            await process.WaitForExitAsync();
            await errors;
        }
    }

    private void CheckBudget()
    {
        if (File.Exists(_temporary) && new FileInfo(_temporary).Length > _options.MaximumOutputBytes)
        {
            throw new IOException("The recording exceeded its output byte budget.");
        }
    }
}
