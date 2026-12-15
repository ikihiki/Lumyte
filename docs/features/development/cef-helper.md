# CEFのengine-free IPC fixture（開発用）

このコードはIDを指定して実行します。必要なOS・native library・接続先がなければ失敗し、別の実装へ切り替えません。これは開発者向けの検証用コードであり、サポート済みのブラウザー実装や製品adapterの代替ではありません。

<!-- lumyte:example id=workflow lane=integration -->
```csharp
using System.Text;
using Lumyte.UI.Application.WebView.Cef;

if (args.Contains("--detached-child", StringComparer.Ordinal))
{
    NativeMethods.SetSid();
    await Task.Delay(Timeout.Infinite);
    return;
}

if (args.Contains("--selfcheck", StringComparer.Ordinal))
{
    using var stream = new MemoryStream();
    await CefHelperProtocol.WriteAsync(stream, new(103, 7, Width: 1, Height: 1, Body: []), CancellationToken.None);
    stream.Position = 0;
    CefHelperPacket roundtrip = await CefHelperProtocol.ReadAsync(stream, CancellationToken.None);
    if (roundtrip.Generation != 7 || roundtrip.Body!.Length != 0 || stream.Length != 44)
    {
        throw new InvalidDataException("helper-selfcheck");
    }

    Console.WriteLine("Bounded helper protocol selfcheck passed (no CEF).");
    return;
}

// Engine-free IPC fault injection. Never selected by a normal application implicitly.
string mode = Path.GetFileName(Environment.ProcessPath)!.Split('.').First();
if (mode.EndsWith("argumentproof", StringComparison.Ordinal))
{
    File.AppendAllText(Path.Combine(Path.GetDirectoryName(Environment.ProcessPath)!, "launch-args.txt"), string.Join(" ", args) + "\n");
    Environment.Exit(134);
}

Stream input = Console.OpenStandardInput();
Stream output = Console.OpenStandardOutput();
CefHelperPacket start = await CefHelperProtocol.ReadAsync(input, CancellationToken.None);
using var startJson = System.Text.Json.JsonDocument.Parse(start.Body!);
byte[] startUrl = Encoding.UTF8.GetBytes(startJson.RootElement.GetProperty("url").GetString()!);
if (mode.Contains("orphan-", StringComparison.Ordinal))
{
    string marker = Path.Combine(Path.GetDirectoryName(Environment.ProcessPath)!, "child.txt");
    System.Diagnostics.Process child = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!)
    {
        ArgumentList = { "--detached-child" },
        UseShellExecute = false,
    })!;
    string home = Environment.GetEnvironmentVariable("HOME")!;
    int permissions = OperatingSystem.IsLinux() ? (int)File.GetUnixFileMode(home) : 0;
    File.WriteAllText(marker, child.Id + "\n" + home + "\n" + Convert.ToString(permissions, 8));
    Environment.Exit(mode.EndsWith("134", StringComparison.Ordinal) ? 134 : 0);
}

if (mode.EndsWith("slowready", StringComparison.Ordinal))
{
    await Task.Delay(500);
}

if (mode.EndsWith("sigabrt", StringComparison.Ordinal))
{
    NativeMethods.DisableCoreDump(4, default);
    NativeMethods.Raise(6);
    throw new InvalidOperationException("SIGABRT did not terminate fixture.");
}

if (mode.EndsWith("crash", StringComparison.Ordinal))
{
    Environment.Exit(134);
}

if (mode.EndsWith("-hang", StringComparison.Ordinal))
{
    await Task.Delay(Timeout.Infinite);
}

if (mode.EndsWith("malformed", StringComparison.Ordinal))
{
    await output.WriteAsync(new byte[44]);
    return;
}

using var frames = new FakeSharedFrameProducer(Environment.GetEnvironmentVariable("TMPDIR")!);
byte[] readyBody = new byte[32];
frames.ReadyBody.CopyTo(readyBody, 0);
System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(readyBody.AsSpan(24), 2);
if (mode.EndsWith("input-js", StringComparison.Ordinal))
{
    System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(readyBody.AsSpan(28), 7);
}

if (mode.EndsWith("stale-ready", StringComparison.Ordinal))
{
    readyBody[23] ^= 1;
}

if (mode.EndsWith("start-paint", StringComparison.Ordinal))
{
    File.WriteAllText(Path.Combine(Path.GetDirectoryName(Environment.ProcessPath)!, "start-size.txt"), $"{start.Width}x{start.Height}");
    frames.Publish(start.Width, start.Height, 0, 88);
}

if (mode.EndsWith("ready-frame", StringComparison.Ordinal))
{
    frames.Publish(start.Width, start.Height, 0, 88);
}

await CefHelperProtocol.WriteAsync(output, new(101, Body: readyBody), CancellationToken.None);
if (mode.EndsWith("input-js", StringComparison.Ordinal))
{
    await CefHelperProtocol.WriteAsync(output, new(108, Body: BitConverter.GetBytes(1L)), CancellationToken.None);
}

if (mode.EndsWith("navigationhang", StringComparison.Ordinal))
{
    await Task.Delay(Timeout.Infinite);
}

if (mode.EndsWith("sequence-rewind", StringComparison.Ordinal))
{
    await CefHelperProtocol.WriteAsync(output, new(102, Sequence: 10, Body: startUrl), CancellationToken.None);
    await CefHelperProtocol.WriteAsync(output, new(102, Sequence: 9, Body: startUrl), CancellationToken.None);
    return;
}

if (mode.EndsWith("backpressure", StringComparison.Ordinal))
{
    await Task.Delay(Timeout.Infinite);
}

await CefHelperProtocol.WriteAsync(output, new(102, Body: startUrl), CancellationToken.None);
while (true)
{
    CefHelperPacket packet;
    try
    {
        packet = await CefHelperProtocol.ReadAsync(input, CancellationToken.None);
    }
    catch (EndOfStreamException)
    {
        return;
    }

    if (packet.Kind == 4)
    {
        return;
    }

    if (packet.Kind == 3)
    {
        frames.Publish(packet.Width, packet.Height, Math.Max(0, packet.Generation - 1));
        frames.Publish(packet.Width, packet.Height, packet.Generation);
        if (mode.EndsWith("lost-notice", StringComparison.Ordinal))
        {
            // Model a full native frame-notification queue: final frame only has a state wake.
            await CefHelperProtocol.WriteAsync(output, new(102, Body: startUrl), CancellationToken.None);
        }
        else
        {
            await CefHelperProtocol.WriteAsync(output, new(103, packet.Generation, Width: packet.Width, Height: packet.Height), CancellationToken.None);
        }
    }
    else if (packet.Kind == 10 && mode.EndsWith("input-js", StringComparison.Ordinal))
    {
        string script = Encoding.UTF8.GetString(packet.Body!.AsSpan(20));
        string json = script == "deep" ? new string('[', 65) + "0" + new string(']', 65) : "42";
        if (script == "deep-message")
        {
            byte[] source = Encoding.UTF8.GetBytes("https://example.test/");
            foreach (string value in new[] { new string('[', 65) + "0" + new string(']', 65), "42" })
            {
                byte[] message = new byte[12 + source.Length + Encoding.UTF8.GetByteCount(value)];
                BitConverter.GetBytes(1L).CopyTo(message, 0);
                BitConverter.GetBytes((uint)source.Length).CopyTo(message, 8);
                source.CopyTo(message, 12);
                Encoding.UTF8.GetBytes(value).CopyTo(message, 12 + source.Length);
                await CefHelperProtocol.WriteAsync(output, new(107, Body: message), CancellationToken.None);
            }
        }

        byte[] result = new byte[20 + Encoding.UTF8.GetByteCount(json)];
        packet.Body.AsSpan(0, 16).CopyTo(result);
        Encoding.UTF8.GetBytes(json).CopyTo(result, 20);
        await CefHelperProtocol.WriteAsync(output, new(106, Body: result), CancellationToken.None);
    }
    else if (packet.Kind is 2 or 5 or 6 or 7 or 8)
    {
        await CefHelperProtocol.WriteAsync(output, new(102, Sequence: packet.Sequence, Body: packet.Body!.Length == 0 ? Encoding.UTF8.GetBytes("https://example.test/") : packet.Body), CancellationToken.None);
    }
}
```

## 補助コード 1

<!-- lumyte:declarations -->
```csharp
internal static partial class NativeMethods
{
    [System.Runtime.InteropServices.LibraryImport("libc", EntryPoint = "setsid")]
    internal static partial int SetSid();

    [System.Runtime.InteropServices.LibraryImport("libc", EntryPoint = "raise")]
    internal static partial int Raise(int signal);

    [System.Runtime.InteropServices.LibraryImport("libc", EntryPoint = "setrlimit")]
    internal static partial int DisableCoreDump(int resource, in ResourceLimit limit);

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    internal struct ResourceLimit
    {
        internal nuint Current;
        internal nuint Maximum;
    }
}
```

## 補助コード 2

<!-- lumyte:declarations -->
```csharp
using System.Buffers.Binary;
using System.IO.MemoryMappedFiles;
using Lumyte.UI.Application.WebView.Cef;

// Development-only producer. Exercises the real mapped ABI, never linked into product code.
internal sealed unsafe class FakeSharedFrameProducer : IDisposable
{
    private readonly MemoryMappedFile _map;
    private readonly MemoryMappedViewAccessor _view;
    private readonly byte[] _nonce;
    private readonly long _stride;
    private readonly int _capacity;
    private byte* _pointer;
    private long _sequence;

    internal FakeSharedFrameProducer(string root)
    {
        _map = MemoryMappedFile.CreateFromFile(Path.Combine(root, "frames-v1.shm"), FileMode.Open);
        _view = _map.CreateViewAccessor();
        _view.SafeMemoryMappedViewHandle.AcquirePointer(ref _pointer);
        ReadOnlySpan<byte> header = new(_pointer, 4096);
        _capacity = checked((int)BinaryPrimitives.ReadUInt64LittleEndian(header[24..]));
        _stride = checked((long)BinaryPrimitives.ReadUInt64LittleEndian(header[32..]));
        _nonce = header[48..64].ToArray();
    }

    internal byte[] ReadyBody => [.. CefSharedFrameLayout.Magic, .. _nonce];

    public void Dispose()
    {
        _view.SafeMemoryMappedViewHandle.ReleasePointer();
        _pointer = null;
        _view.Dispose();
        _map.Dispose();
    }

    internal bool Publish(int width, int height, long generation, byte value = 127)
    {
        int bytes = checked(width * height * 4);
        if (bytes > _capacity)
        {
            throw new InvalidDataException("fixture-frame-capacity");
        }

        int selected = -1;
        long oldest = long.MaxValue;
        for (int i = 0; i < 3; i++)
        {
            byte* candidate = _pointer + 4096 + (i * _stride);
            int state = Volatile.Read(ref *(int*)candidate);
            if (state == 0 && Interlocked.CompareExchange(ref *(int*)candidate, 1, 0) == 0)
            {
                selected = i;
                break;
            }

            long sequence = Interlocked.Read(ref *(long*)(candidate + 8));
            if (state == 2 && sequence < oldest)
            {
                oldest = sequence;
                selected = i;
            }
        }

        if (selected < 0)
        {
            return false;
        }

        byte* pointer = _pointer + 4096 + (selected * _stride);
        if (Volatile.Read(ref *(int*)pointer) != 1 && Interlocked.CompareExchange(ref *(int*)pointer, 1, 2) != 2)
        {
            return false;
        }

        Span<byte> slot = new(pointer, 64);
        BinaryPrimitives.WriteInt32LittleEndian(slot[4..], selected);
        BinaryPrimitives.WriteInt64LittleEndian(slot[16..], generation);
        BinaryPrimitives.WriteInt32LittleEndian(slot[24..], width);
        BinaryPrimitives.WriteInt32LittleEndian(slot[28..], height);
        BinaryPrimitives.WriteInt32LittleEndian(slot[32..], width * 4);
        BinaryPrimitives.WriteInt32LittleEndian(slot[36..], bytes);
        _nonce.CopyTo(slot[40..56]);
        BinaryPrimitives.WriteInt32LittleEndian(slot[56..], 1);
        BinaryPrimitives.WriteInt32LittleEndian(slot[60..], 0);
        new Span<byte>(pointer + 64, bytes).Fill(value);
        Interlocked.Exchange(ref *(long*)(pointer + 8), checked(++_sequence));
        Volatile.Write(ref *(int*)pointer, 2);
        return true;
    }
}
```
