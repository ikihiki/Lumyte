using System.Reflection;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.Tests;
using Lumyte.UI.Application.WebView.Cef;
using Xunit;

namespace Lumyte.UI.WebView.Tests;

/// <summary>Exercises real uploader and retained-reference hooks with an explicitly delayed queue.</summary>
public sealed partial class TextureUploaderTests
{
    private static async Task<PreparedDrawingFrame2D> PrepareRetainedAsync(Renderer2D renderer, DrawingScene2D scene, RenderTarget2D target)
    {
        using DrawingSnapshot2D snapshot = scene.CaptureSnapshot();
        return await renderer.PrepareAsync(snapshot, target);
    }

    private static Renderer2D CreateImageRenderer(IGraphicDevice device, ObservingImageRenderer? imageRenderer = null)
    {
        var defaults = DrawingCommandRenderers2D.CreateDefault();
        var table = new DrawingCommandRenderers2D(defaults.FillRect, defaults.FillRoundedRect, defaults.FillCircle, defaults.DrawLine, defaults.FillPath, defaults.StrokePath, imageRenderer ?? new(), defaults.DrawCoverageMask, defaults.DrawDistanceField, defaults.DrawMesh, defaults.DrawPaintGraph);
        return new(device, table);
    }

    private static async Task<Image2D> UploadColorAsync(FakeGpu gpu, WebViewPixelMailbox mailbox, WebViewTextureUploader uploader, byte blue)
    {
        Assert.True(mailbox.Publish(new byte[] { blue, 0, 0, 255 }, 1, 1, 0));
        return await CompletePendingAsync(gpu, mailbox, uploader);
    }

    private static async Task<Image2D> CompletePendingAsync(FakeGpu gpu, WebViewPixelMailbox mailbox, WebViewTextureUploader uploader)
    {
        Task<Image2D?> upload = uploader.TryUploadAsync(gpu.Device, mailbox).AsTask();
        Assert.False(upload.IsCompleted);
        gpu.Complete();
        return Assert.IsType<Image2D>(await upload);
    }

    private static DrawList2D RecordImage(Image2D image)
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.DrawImage(image, new(0, 0, 1, 1), new(0, 0, 1, 1));
        return canvas.End();
    }

    /// <summary>Dynamic interface shim for methods without ref-like arguments.</summary>
    public class Proxy : DispatchProxy
    {
        internal Func<MethodInfo, object?[]?, object?> Handler { get; set; } = null!;

        internal static T Create<T>(Func<MethodInfo, object?[]?, object?> handler)
            where T : class
        {
            T proxy = Create<T, Proxy>();
            ((Proxy)(object)proxy).Handler = handler;
            return proxy;
        }

        /// <inheritdoc/>
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => Handler(targetMethod!, args);
    }

    private sealed class SceneResourceFixture : IDisposable
    {
        internal SceneResourceFixture()
        {
            Image2D image = new(new DispatchTexture().CreateView(), new DispatchSampler());
            Resource = ImageResourceRegistry2D.Register(image);
            Recording = RecordImage(image);
        }

        internal ImageResourceRegistry2D.Resource Resource { get; }

        internal DrawList2D Recording { get; }

        public void Dispose()
        {
        }
    }

    private sealed class ObservingImageRenderer : IDrawImageRenderer2D, IDisposable
    {
        internal int Preparations { get; private set; }

        public ValueTask<IPreparedCommandBatch2D> PrepareAsync(RenderPreparationContext2D context, ReadOnlyMemory<DrawImageCommand2D> commands, CancellationToken cancellationToken = default)
        {
            Preparations++;
            return ValueTask.FromResult<IPreparedCommandBatch2D>(new EmptyBatch());
        }

        public void Dispose()
        {
        }
    }

    private sealed class EmptyBatch : IPreparedCommandBatch2D
    {
        public void DeclareResources(IDrawingResourceDeclarations2D resources)
        {
        }

        public void Record(IGraphicsCommandBuffer commands, IGraphicsTextureView target)
        {
        }

        public void Dispose()
        {
        }
    }

    private sealed class FakeGpu
    {
        private readonly TaskCompletionSource _retirement = new();
        private TaskCompletionSource _completion = new();
        private SubmissionStatus _status;

        internal FakeGpu()
        {
            IGraphicsQueue queue = Proxy.Create<IGraphicsQueue>((method, args) =>
            {
                Assert.False(Staging!.IsMapped);
                Events.Add("submit");
                if (FailSubmit)
                {
                    throw new InvalidOperationException("ambiguous-submit");
                }

                _completion = new();
                _status = SubmissionStatus.Pending;
                Submitted.TrySetResult();
                return Proxy.Create<IGraphicsSubmission>((member, _) => member.Name switch
                {
                    "get_Status" => _status,
                    "WaitAsync" => FailCompletionWait ? ValueTask.FromException(new InvalidOperationException("completion-failed")) : new ValueTask(_completion.Task),
                    "Dispose" => Cleanup("submission"),
                    _ => throw new NotSupportedException(member.Name),
                });
            });
            Device = Proxy.Create<IGraphicDevice>((method, args) => method.Name switch
            {
                "get_Queue" => queue,
                "get_Status" => GraphicsDeviceStatus.Ready,
                "get_Caps" => new DeviceCaps(),
                "GetTextureCopyLayout" => new TextureCopyLayout { BytesPerTexel = 4, BytesPerRowAlignment = 256, BufferOffsetAlignmentInBytes = 256 },
                "CreateBuffer" => Staging = new Buffer((BufferDesc<byte>)args![0]!, this),
                "CreateTexture" => CreateTexture((TextureDesc)args![0]!),
                "CreateSampler" => CreateSampler(),
                "CreateCommandBuffer" => Proxy.Create<IGraphicsCommandBuffer>((member, values) =>
                {
                    if (member.Name == "Dispose")
                    {
                        return Cleanup("commands");
                    }

                    if (member.Name == "CopyBufferToTexture")
                    {
                        Assert.False(Staging!.IsMapped);
                        Events.Add("record");
                        if (FailRecord)
                        {
                            throw new InvalidOperationException("record-failed");
                        }

                        Copy = (BufferTextureCopyLayout)values![0]!;
                        Destination = ((TextureCopyRegion)values[1]!).Texture;
                    }

                    return null;
                }),
                "WaitForRetirementAsync" => RetirementWait(),
                _ => throw new NotSupportedException(method.Name),
            });
        }

        internal bool TrackCleanup { get; init; }

        internal bool RejectDuplicateDisposals { get; init; }

        internal bool FailCompletionWait { get; init; }

        internal string? CleanupFailure { get; set; }

        internal Dictionary<string, int> CleanupSuccesses { get; } = [];

        internal Dictionary<string, int> CleanupAttempts { get; } = [];

        internal bool FailMap { get; set; }

        internal bool CancelMap { get; set; }

        internal bool FailCpuCopy { get; set; }

        internal bool FailUnmap { get; set; }

        internal TaskCompletionSource? MapGate { get; set; }

        internal TaskCompletionSource Submitted { get; set; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal List<string> Events { get; } = [];

        internal bool FailSubmit { get; set; }

        internal bool FailRecord { get; set; }

        internal IGraphicDevice Device { get; }

        internal Buffer? Staging { get; private set; }

        internal BufferTextureCopyLayout? Copy { get; private set; }

        internal int RetirementFailures { get; set; }

        internal int RetirementWaitCalls { get; private set; }

        internal IGraphicsTexture? Destination { get; private set; }

        internal Dictionary<IGraphicsTexture, byte[]> TexturePixels { get; } = [];

        internal int TextureCount { get; private set; }

        internal DispatchTexture? Texture { get; private set; }

        internal void Retire() => _retirement.SetResult();

        internal void Complete()
        {
            TexturePixels[Destination!] = Staging!.Bytes[..4];
            _status = SubmissionStatus.Completed;
            _completion.SetResult();
        }

        internal object? Cleanup(string stage)
        {
            if (!TrackCleanup)
            {
                return null;
            }

            CleanupAttempts[stage] = CleanupAttempts.GetValueOrDefault(stage) + 1;
            if (CleanupFailure == stage)
            {
                CleanupFailure = null;
                throw new InvalidOperationException(stage + "-dispose-failed");
            }

            Assert.False(RejectDuplicateDisposals && CleanupSuccesses.GetValueOrDefault(stage) != 0, stage + " disposed successfully more than once");
            CleanupSuccesses[stage] = CleanupSuccesses.GetValueOrDefault(stage) + 1;
            return null;
        }

        private ValueTask RetirementWait()
        {
            RetirementWaitCalls++;
            if (RetirementFailures > 0)
            {
                RetirementFailures--;
                return ValueTask.FromException(new InvalidOperationException("retirement-failed"));
            }

            return new(_retirement.Task);
        }

        private IGraphicsSampler CreateSampler()
        {
            var sampler = new DispatchSampler();
            return !TrackCleanup ? sampler : Proxy.Create<IGraphicsSampler>((member, args) => member.Name == "Dispose" ? Cleanup("sampler") : member.Invoke(sampler, args));
        }

        private IGraphicsTexture CreateTexture(TextureDesc desc)
        {
            TextureCount++;
            Texture = new() { Width = desc.Width, Height = desc.Height, Format = desc.Format, Usage = desc.Usage };
            if (!TrackCleanup)
            {
                return Texture;
            }

            IGraphicsTexture? proxy = null;
            proxy = Proxy.Create<IGraphicsTexture>((member, args) => member.Name switch
            {
                "Dispose" => Cleanup("texture"),
                "CreateView" => Proxy.Create<IGraphicsTextureView>((view, _) => view.Name switch
                {
                    "get_Texture" => proxy,
                    "get_Info" => new TextureViewInfo { Format = desc.Format, Dimension = TextureViewDimension.D2, BaseMipLevel = 0, MipLevelCount = 1, BaseArrayLayer = 0, ArrayLayerCount = 1 },
                    "Dispose" => Cleanup("view"),
                    _ => throw new NotSupportedException(view.Name),
                }),
                _ => member.Invoke(Texture, args),
            });
            return proxy;
        }
    }

    private sealed class Buffer(BufferDesc<byte> desc, FakeGpu gpu) : IGraphicsBuffer<byte>
    {
        public ulong SizeInBytes => Count;

        public BufferLayout<byte> Layout => new(1, 1, 1, 1);

        public ulong Count => desc.Count;

        public BufferUsage Usage => desc.Usage;

        public MemoryPreference Memory => desc.Memory;

        public bool IsMapped { get; private set; }

        internal byte[] Bytes { get; } = new byte[checked((int)desc.Count)];

        internal bool Disposed { get; private set; }

        public void ValidateByteRange(ulong offset, ulong length) => Assert.True(offset + length <= Count);

        public void CopyBytesFrom(ReadOnlySpan<byte> source, ulong offset, ulong length)
        {
            if (!IsMapped || Memory != MemoryPreference.Upload)
            {
                throw new InvalidOperationException("CPU copy requires an explicitly mapped Upload buffer.");
            }

            gpu.Events.Add("copy");
            if (gpu.FailCpuCopy)
            {
                throw new InvalidOperationException("copy-failed");
            }

            source.CopyTo(Bytes.AsSpan(checked((int)offset), checked((int)length)));
        }

        public void CopyBytesTo(Span<byte> destination, ulong offset, ulong length) => throw new NotSupportedException();

        public async ValueTask MapAsync(CancellationToken cancellationToken = default)
        {
            Assert.False(IsMapped);
            gpu.Events.Add("map");
            if (gpu.MapGate is { } gate)
            {
                await gate.Task;
            }

            if (gpu.CancelMap)
            {
                throw new OperationCanceledException(new CancellationToken(true));
            }

            if (gpu.FailMap)
            {
                throw new InvalidOperationException("map-failed");
            }

            IsMapped = true;
            gpu.Events.Add("mapped");
        }

        public void Unmap()
        {
            Assert.True(IsMapped);
            gpu.Events.Add("unmap");
            if (gpu.FailUnmap)
            {
                throw new InvalidOperationException("unmap-failed");
            }

            IsMapped = false;
        }

        public BufferSlice<byte> SliceElements(ulong offset, ulong count) => new(this, offset, count);

        public void CopyFrom(ReadOnlySpan<byte> source) => throw new NotSupportedException();

        public void CopyTo(Span<byte> destination) => throw new NotSupportedException();

        public void Dispose()
        {
            // A backend may unmap while destroying an unsubmitted upload allocation.
            Assert.True(gpu.MapGate?.Task.IsCompleted ?? true);
            gpu.Cleanup("staging");
            IsMapped = false;
            Disposed = true;
            gpu.Events.Add("dispose");
        }
    }
}
