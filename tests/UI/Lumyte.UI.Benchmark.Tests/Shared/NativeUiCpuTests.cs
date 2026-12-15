using Lumyte.UI.Application.Desktop.Benchmark.BackendCpu;
using Xunit;

namespace Lumyte.UI.Benchmark.Tests;

/// <summary>Separates native CPU command discard from untimed actual GPU correctness validation.</summary>
public sealed partial class NativeUiCpuTests
{
    /// <summary>Skips native work unless the caller explicitly opted in; runtime device audit independently rejects software fallback.</summary>
    private sealed class NativeCpuGpuFactAttribute : FactAttribute
    {
        /// <summary>Initializes a new instance of the <see cref="NativeCpuGpuFactAttribute"/> class.</summary>
        public NativeCpuGpuFactAttribute()
        {
            Skip = NativeUiRecordingFixture.UnavailableReason();
        }
    }
}
