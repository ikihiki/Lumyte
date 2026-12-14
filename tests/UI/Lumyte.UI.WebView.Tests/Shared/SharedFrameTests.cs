using System.IO.MemoryMappedFiles;
using Lumyte.UI.Application.WebView.Cef;
using Xunit;

namespace Lumyte.UI.WebView.Tests;

/// <summary>Frozen byte ABI and actual mmap leases, independent of CEF.</summary>
public sealed partial class SharedFrameTests
{
    private sealed class Ring : IDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        private readonly MemoryMappedFile _map;

        internal Ring()
        {
            Directory.CreateDirectory(_root);
            Reader = new(_root, Budget);
            Producer = new(_root);
            _map = MemoryMappedFile.CreateFromFile(Path.Combine(_root, "frames-v1.shm"), FileMode.Open);
            View = _map.CreateViewAccessor();
            Mailbox = new(Budget);
        }

        internal WebViewPixelBudget Budget { get; } = new(1048576);

        internal CefSharedFrames Reader { get; }

        internal FakeSharedFrameProducer Producer { get; }

        internal MemoryMappedViewAccessor View { get; }

        internal WebViewPixelMailbox Mailbox { get; }

        public void Dispose()
        {
            Mailbox.Dispose();
            Producer.Dispose();
            View.Dispose();
            _map.Dispose();
            Reader.Dispose();
            Assert.Equal(0, Budget.Used);
            Directory.Delete(_root, true);
        }
    }
}
