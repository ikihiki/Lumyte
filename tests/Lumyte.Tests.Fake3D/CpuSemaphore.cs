using Lumyte.Graphics.Abstractions;

namespace Lumyte.Tests.Graphics;

/// <summary>A lifetime-only semaphore token; it never simulates GPU signal/wait execution.</summary>
internal sealed class CpuSemaphore(Fake3D owner) : CpuResource(owner), IGraphicsSemaphore;
