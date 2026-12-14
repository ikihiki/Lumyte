using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;
using Lumyte.UI.Application;

namespace Lumyte.Maps.Sample;

// A real window preview. Rendering completes before the host acquires/presents
// the window frame; unlike the benchmark, it includes live scene recording.
internal sealed class StrokeMethodDesktopPreview(IGraphicDevice device, StrokeRenderingMethod2D method) : IUiDrawingPreview
{
    private StrokeMethodRenderer2D? _renderer;
    private TextureDesc? _description;
    private DrawList2D? _drawing;
    private DrawingSceneEntry2D[] _entries = [];

    public void Dispose() => _renderer?.Dispose();

    public async ValueTask<UiPreviewSubmit?> PrepareAsync(DrawingSnapshot2D scene, RenderTarget2D target, TextureBarrierDesc attachmentBarrier)
    {
        IGraphicsTexture texture = target.View.Texture;
        var description = new TextureDesc { Width = texture.Width, Height = texture.Height, Format = texture.Format, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource };
        if (_description != description)
        {
            _renderer?.Dispose();
            _renderer = null;
            _description = null;
            _renderer = new(device, new() { Description = description, PixelScale = target.PixelScale }, method);
            _description = description;
            Console.WriteLine($"stroke-preview: {method}, {texture.Width}x{texture.Height}, optimized, live window");
        }

        IReadOnlyList<DrawingSceneEntry2D> entries = ((IDrawingSceneSource2D)scene).Entries;
        if (_drawing is null || !Matches(entries))
        {
            _drawing = Flatten(entries);
            _entries = entries.ToArray();
        }

        await _renderer!.PrepareAsync(_drawing);
        using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
        commands.Barrier(attachmentBarrier);
        LRgba<double> clear = target.ClearColor.ToLinear<double>().PremultiplyLinear<double>();
        IRenderEncoder pass = commands.BeginRenderPass(new() { ColorAttachments = [new() { View = target.View, LoadOp = AttachmentLoadOp.Clear, StoreOp = AttachmentStoreOp.Store, ClearValue = new(clear.R, clear.G, clear.B, clear.A) }] });
        pass.End();
        await _renderer.RecordAsync(commands, target.View);
        commands.Finish();
        using (IGraphicsSubmission submission = device.Queue.Submit([commands]))
        {
            await submission.WaitAsync();
            commands.Dispose();
            _renderer.CompleteFrame(submission);
        }

        return null;
    }

    private static DrawList2D Flatten(IReadOnlyList<DrawingSceneEntry2D> entries)
    {
        var commands = new List<DrawingCommand2D>();
        foreach (DrawingSceneEntry2D entry in entries)
        {
            var clips = new Dictionary<ClipStack2D, ClipStack2D>(ReferenceEqualityComparer.Instance);
            foreach (DrawingCommand2D command in entry.Content.Commands)
            {
                if (entry.Transform == Matrix3x2.Identity && entry.Clips.Count == 0)
                {
                    commands.Add(command);
                    continue;
                }

                if (!clips.TryGetValue(command.State.Clip, out ClipStack2D? clip))
                {
                    var elements = entry.Clips.Select(parent => new ClipElement2D(parent.Path, parent.Transform, parent.Rule)).ToList();
                    elements.AddRange(command.State.Clip.Elements.Select(element => element with { Transform = element.Transform * entry.Transform }));
                    clip = new(elements);
                    clips.Add(command.State.Clip, clip);
                }

                commands.Add(command with { State = new(command.State.Transform * entry.Transform, clip) });
            }
        }

        return new(commands);
    }

    private bool Matches(IReadOnlyList<DrawingSceneEntry2D> entries)
    {
        if (_entries.Length != entries.Count)
        {
            return false;
        }

        for (int index = 0; index < entries.Count; index++)
        {
            DrawingSceneEntry2D previous = _entries[index], current = entries[index];
            if (previous.Node != current.Node || !ReferenceEquals(previous.Content, current.Content) || previous.Transform != current.Transform || !previous.Clips.SequenceEqual(current.Clips))
            {
                return false;
            }
        }

        return true;
    }
}
