using BenchmarkDotNet.Attributes;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Benchmarks.Testing;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.Pipelines;
using Lumyte.Mathematics.Colors;

namespace Lumyte.Graphics.Drawing2D.Benchmark.Renderer;

/// <summary>Compares complete CPU recording with and without session lookup/reuse; no GPU execution or driver allocation cost.</summary>
[MemoryDiagnoser]
[BenchmarkCategory("Screening", "Comparison", "Diagnostic")]
public class DrawingSessionBenchmarks
{
    private CpuGraphicsDevice _device = null!;
    private IGraphicsTexture _texture = null!;
    private DrawingRenderer2D _renderer = null!;
    private DrawingPipelineResources2D _resources = null!;
    private GraphicsPipelineSession _session = null!;
    private DrawingTarget2D _target = null!;
    private DrawList2D _first = null!;
    private DrawList2D _recolored = null!;
    private DrawList2D _expanded = null!;
    private int _frame;

    /// <summary>Gets or sets bounded rectangle counts, excluding canvas construction from measurement.</summary>
    [Params(1, 64, 512)]
    public int RectangleCount { get; set; }

    /// <summary>Gets or sets a value indicating whether the recording selects a custom command policy using the standard components.</summary>
    [Params(false, true)]
    public bool CustomPolicy { get; set; }

    /// <summary>Gets the last recording-only creation and command observations.</summary>
    public CpuGraphicsCounters Observations => _device.Counters;

    /// <summary>Creates borrowed input and primes the session outside measurements.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _device = new();
        TextureDesc description = new() { Width = 512, Height = 512, Format = TextureFormat.Rgba16Float, Usage = TextureUsage.RenderAttachment | TextureUsage.Sampled };
        _texture = _device.CreateTexture(description);
        _target = new() { Image = new(_texture, TextureState.ColorAttachment, new(PipelineStage.ColorOutput, ResourceAccess.ColorWrite)), Description = description, LoadOp = AttachmentLoadOp.Clear };
        _resources = new(_device);
        _renderer = CustomPolicy
            ? new DrawingPipelineBuilder2D().SelectCommand(_ => true, DrawingPipelineBuilder2D.Standard).Build(_device.Caps)
            : new StandardDrawingPipelineBuilder2D().Build(_device.Caps);
        _session = new(_device, new GraphicsSessionLayoutBuilder().Build(), new());
        _first = Rectangles(RectangleCount, 0.2f);
        _recolored = Rectangles(RectangleCount, 0.7f);
        _expanded = Rectangles(RectangleCount + 1, 0.2f);
        for (int index = 0; index < 4; index++)
        {
            SessionSameInput();
        }
    }

    /// <summary>Records a fresh ordinary pipeline, including plan retirement.</summary>
    /// <returns>The consumed synthetic-driver checksum.</returns>
    [Benchmark(Baseline = true)]
    public ulong WithoutSession()
    {
        _device.ResetCounters();
        using var pipeline = new GraphicsPipelineBuilder(_device);
        _renderer.AppendTo(pipeline, _first, _target, _resources);
        using CompiledGraphicsPipeline plan = pipeline.Compile();
        using IGraphicsCommandBuffer commands = _device.CreateCommandBuffer(new());
        plan.RecordAsync(commands).GetAwaiter().GetResult();
        commands.Finish();
        return _device.Counters.Checksum;
    }

    /// <summary>Records a repeated input; includes lookup, rebinding and retirement of the previous recording.</summary>
    /// <returns>The consumed synthetic-driver checksum.</returns>
    [Benchmark]
    public ulong SessionSameInput() => Record(_first);

    /// <summary>Alternates content while preserving geometry and declaration structure.</summary>
    /// <returns>The consumed synthetic-driver checksum.</returns>
    [Benchmark]
    public ulong SessionChangedContent() => Record((++_frame & 1) == 0 ? _first : _recolored);

    /// <summary>Alternates command counts to exercise incompatible capacity and declaration matching.</summary>
    /// <returns>The consumed synthetic-driver checksum.</returns>
    [Benchmark]
    public ulong SessionChangedCount() => Record((++_frame & 1) == 0 ? _first : _expanded);

    /// <summary>Releases session references before the externally owned inputs.</summary>
    [GlobalCleanup]
    public void Cleanup()
    {
        _session.DisposeAsync().GetAwaiter().GetResult();
        _renderer.Dispose();
        _resources.Dispose();
        _texture.Dispose();
        if (_device.Counters.LiveResources != 0)
        {
            throw new InvalidOperationException("The session benchmark leaked recording resources.");
        }

        _device.Dispose();
    }

    private static DrawList2D Rectangles(int count, float red)
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        for (int index = 0; index < count; index++)
        {
            canvas.FillRect(new((index % 32) * 12, (index / 32) * 12, 10, 10), new SRgba<float>(red, 0.5f, 0.8f, 1));
        }

        return canvas.End();
    }

    private ulong Record(DrawList2D drawing)
    {
        _device.ResetCounters();
        using IGraphicsCommandBuffer commands = _device.CreateCommandBuffer(new());
        _session.RecordAsync(_renderer, new DrawingRecording2D(drawing, _target, _resources), commands).GetAwaiter().GetResult();
        commands.Finish();
        return _device.Counters.Checksum;
    }
}
