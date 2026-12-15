using System.Buffers.Binary;
using Lumyte.UI.Application.WebView.Cef;
using Xunit;

namespace Lumyte.UI.WebView.Tests;

/// <summary>Frozen byte ABI and actual mmap leases, independent of CEF.</summary>
public sealed partial class SharedFrameTests
{
    /// <summary>Fixed offsets have the independently computed golden bytes on every OS.</summary>
    [Fact]
    public void GlobalGoldenBytes()
    {
        byte[] bytes = new byte[4096];
        byte[] nonce = Enumerable.Range(0, 16).Select(i => (byte)i).ToArray();
        CefSharedFrameLayout.Initialize(bytes, 4096, nonce);
        Assert.Equal("4C554D5953484D3101000000001000000300000040000000001000000000000000200000000000000070000000000000000102030405060708090A0B0C0D0E0F", Convert.ToHexString(bytes.AsSpan(0, 64)));
        Assert.All(bytes.Skip(64), b => Assert.Equal(0, b));
        Assert.Equal(8192, CefSharedFrameLayout.SlotStride(4096));
        Assert.Equal(28672, CefSharedFrameLayout.FileBytes(4096));
    }

    /// <summary>Complete map matches the independently emitted Rust golden artifact digest.</summary>
    [Fact]
    public void RustGoldenMapDigest()
    {
        byte[] map = new byte[28672];
        byte[] nonce = Enumerable.Repeat((byte)0x42, 16).ToArray();
        CefSharedFrameLayout.Initialize(map.AsSpan(0, 4096), 4096, nonce);
        for (int i = 0; i < 3; i++)
        {
            Span<byte> slot = map.AsSpan(4096 + (i * 8192), 64);
            BinaryPrimitives.WriteInt32LittleEndian(slot[4..], i);
            nonce.CopyTo(slot[40..56]);
            BinaryPrimitives.WriteUInt32LittleEndian(slot[56..], 1);
        }

        Assert.Equal("37A3652263B2FF9CE1BDE5E9FBE8BB4A284B857A4016F1888C8F4B8BDB6A1585", Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(map)));
    }

    /// <summary>Notice packets contain no pixel allocation and retain the 44-byte wire bound.</summary>
    /// <returns>The verification.</returns>
    [Fact]
    public async Task NoticeIsEmptyAndLegacyPixelsRejectedAsync()
    {
        using var stream = new MemoryStream();
        await CefHelperProtocol.WriteAsync(stream, new(103, 7, 99, 2, 2), default);
        Assert.Equal(44, stream.Length);
        stream.Position = 0;
        Assert.Empty((await CefHelperProtocol.ReadAsync(stream, default)).Body!);
        byte[] header = stream.ToArray();
        BinaryPrimitives.WriteInt32LittleEndian(header, 40 + (16 * 1024 * 1024));
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(40), 16 * 1024 * 1024);
        await Assert.ThrowsAsync<InvalidDataException>(() => CefHelperProtocol.ReadAsync(new MemoryStream(header), default));
    }
}
