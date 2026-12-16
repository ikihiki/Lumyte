using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Vulkan;
using Lumyte.Graphics.Wgpu;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Shares native owners only between serial pixel oracles, never lifetime or cold-capacity tests.</summary>
/// <param name="pixelDevices">Lazy native owners shared by the sequential pixel checks.</param>
public sealed partial class Drawing2DTests(Drawing2DTests.PixelDeviceFixture pixelDevices) : IClassFixture<Drawing2DTests.PixelDeviceFixture>
{
    private readonly PixelDeviceFixture _pixelDevices = pixelDevices;

    /// <summary>Owns lazy devices so skipped GPU tests never initialize native APIs.</summary>
    public sealed class PixelDeviceFixture : IDisposable
    {
        private PixelDeviceContext? _vulkan;
        private PixelDeviceContext? _wgpu;
        private PixelDeviceContext? _backend;

        internal PixelDeviceContext Backend => _backend ??= new(GpuContractDevice.Create());

        internal PixelDeviceContext Vulkan => _vulkan ??= new(VulkanDevice.Create());

        internal PixelDeviceContext Wgpu => _wgpu ??= new(WgpuDevice.Create());

        /// <summary>Retires cached shader owners before their borrowed devices.</summary>
        public void Dispose()
        {
            try
            {
                _vulkan?.Dispose();
            }
            finally
            {
                try
                {
                    _wgpu?.Dispose();
                }
                finally
                {
                    _backend?.Dispose();
                }
            }
        }
    }

    internal sealed class PixelDeviceContext : IDisposable
    {
        private readonly SerialDrawingResources _resources;

        internal PixelDeviceContext(IGraphicDevice device)
        {
            Device = device;
            SerialDrawingResources? previous = _serialResources.Value;
            _resources = new(device);
            _serialResources.Value = previous;
        }

        internal IGraphicDevice Device { get; }

        public void Dispose()
        {
            try
            {
                _resources.Dispose();
            }
            finally
            {
                ((IDisposable)Device).Dispose();
            }
        }

        internal IDisposable Enter() => new PixelResourceScope(_resources);

        private sealed class PixelResourceScope : IDisposable
        {
            private readonly SerialDrawingResources? _previous;

            internal PixelResourceScope(SerialDrawingResources resources)
            {
                _previous = _serialResources.Value;
                _serialResources.Value = resources;
            }

            public void Dispose() => _serialResources.Value = _previous;
        }
    }
}
