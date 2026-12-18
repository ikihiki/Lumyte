using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Benchmarks.Testing;

/// <summary>A lifetime-only semaphore token; it never simulates GPU signal/wait execution.</summary>
internal sealed class CpuSemaphore(CpuGraphicsDevice owner) : CpuResource(owner), IGraphicsSemaphore;
