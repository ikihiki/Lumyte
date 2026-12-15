using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using Xunit;

namespace Lumyte.UI.WebView.Tests;

/// <summary>Retryable stop failures retain native ownership without blocking the UI owner.</summary>
[Trait("Execution", "Integration")]
public sealed partial class CefStopRecoveryTests
{
    private static string CopyHelper()
    {
        string source = Path.Combine(AppContext.BaseDirectory, "Helper");
        string target = Path.Combine(Path.GetTempPath(), "lumyte-stop-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(target);
        foreach (string file in Directory.GetFiles(source))
        {
            File.Copy(file, Path.Combine(target, Path.GetFileName(file)));
        }

        File.Copy(Path.Combine(source, "Lumyte.Documentation.Runner.Helper"), Path.Combine(target, "fake-backpressure"));
        return target;
    }

    private static async Task UntilAsync(Func<bool> condition)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        while (!condition())
        {
            await Task.Delay(10, deadline.Token);
        }
    }

    private static class NativeSignals
    {
        internal static SafeFileHandle Open(int pid)
        {
            long fd = Syscall(434, pid, 0, 0, 0);
            Assert.True(fd >= 0, Marshal.GetLastPInvokeError().ToString(System.Globalization.CultureInfo.InvariantCulture));
            return new((nint)fd, ownsHandle: true);
        }

        internal static void Send(SafeFileHandle pidfd, int signal) => Assert.Equal(0, Syscall(424, (long)pidfd.DangerousGetHandle(), signal, 0, 0));

        internal static void TryResume(SafeFileHandle pidfd) => Syscall(424, (long)pidfd.DangerousGetHandle(), 18, 0, 0);

        // Variadic syscall has no LibraryImport source-generated signature; arguments here are scalar ABI words.
        [DllImport("libc", EntryPoint = "syscall", SetLastError = true)]
        private static extern long Syscall(long number, long first, long second, long third, long fourth);
    }

    private sealed class TestDispatcher : IUiDispatcher
    {
        public bool CheckAccess() => true;

        public ValueTask InvokeAsync(Action action, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public ValueTask<T> InvokeAsync<T>(Func<T> action, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
