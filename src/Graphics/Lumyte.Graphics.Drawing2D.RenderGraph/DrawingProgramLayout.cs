using System.Collections.Concurrent;
using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

internal sealed class DrawingProgramLayout
{
    private static readonly ConcurrentDictionary<string, ShaderArtifact> _artifacts = new();

    internal DrawingProgramLayout(DrawingRecordCompilation2D definition)
    {
        Definition = definition;
        if (definition.Pages.Length > 1)
        {
            Group = new(definition);
            Resources = Group.Resources;
            Streams = [];
            Pages = Group.Programs.Select(program => program.Pages[0]).ToArray();
            Samplers = [];
            return;
        }

        var resources = new List<DrawingStageResource>();
        var streams = new List<IDrawingStageStream>();
        var pages = new List<DrawingStagePage>();
        resources.Add(new DrawingStageResource<IGraphicsTexture>(0, "drawing2d.target", GraphicsResourceDescriptor.Texture(definition.Target.Description)));
        foreach (DrawingTextureSchema2D image in definition.Textures)
        {
            resources.Add(new DrawingStageResource<IGraphicsTexture>(resources.Count, $"drawing2d.image-{resources.Count - 1}", GraphicsResourceDescriptor.Texture(image.Texture)));
        }

        int Add<T>(ShaderArtifact artifact, ulong count, string name, Func<DrawingStageRun, T[]> values)
            where T : struct, IShaderArguments
        {
            int upload = resources.Count;
            resources.Add(new DrawingStageResource<IGraphicsShaderDataBuffer<T>>(upload, $"{name}-{upload}.upload", GraphicsResourceDescriptor.ShaderData<T>(artifact, count, MemoryPreference.Upload)));
            int data = resources.Count;
            resources.Add(new DrawingStageResource<IGraphicsShaderDataBuffer<T>>(data, $"{name}-{upload}.data", GraphicsResourceDescriptor.ShaderData<T>(artifact, count)));
            streams.Add(new DrawingStageStream<T>(upload, data, count, values));
            return data;
        }

        foreach (DrawingPageAnalysis2D page in definition.Pages)
        {
            int mode = page.IsGlyph ? 10 : page.IsSimple ? 4 : DrawRecordResources2D.SelectPipelineMode((page.Masks.Length > 0 ? 1 : 0) | (page.Images.Length > 0 ? 2 : 0), page.PaintClosureBound);
            if (mode is 2 or 6 or 7 && DrawRecordResources2D.CanUseImageOpacity(page.Records, page.Paints, page.Numeric))
            {
                mode = 15;
            }
            else if (mode == 6 && DrawRecordResources2D.CanUseImageGraph(page.Records, page.Paints, page.Numeric))
            {
                mode = 16;
            }

            string variant = mode switch { 0 => "-basic", 1 => "-mask", 2 => "-image", 4 => "-solid", 6 => "-image-small", 7 => "-image-medium", 10 => "-glyph", 12 => "-basic-small", 13 => "-basic-medium", 15 => "-image-opacity", 16 => "-image-graph", _ => string.Empty };
            ShaderArtifact artifact = _artifacts.GetOrAdd(variant, static key => ShaderArtifact.LoadEmbedded(typeof(Renderer2D).Assembly, "Lumyte.Drawing2D.draw-records" + key + "-fragment.lshader"));
            int records = Add(artifact, (ulong)page.Records.Length, "drawing2d.records", _ => page.Records);
            int paints = mode == 4 ? -1 : Add(artifact, (ulong)page.Paints.Length, "drawing2d.paints", _ => page.Paints);
            int clips = mode == 4 || page.Clips.Length == 1 ? paints : Add(artifact, (ulong)page.Clips.Length, "drawing2d.clips", _ => page.Clips);
            Vector4[] numbers = page.Numeric.Length == 0 ? [Vector4.Zero] : page.Numeric;
            int numericUpload = resources.Count;
            resources.Add(new DrawingStageResource<IGraphicsBuffer<Vector4>>(numericUpload, $"drawing2d.numeric-{numericUpload}.upload", GraphicsResourceDescriptor.Buffer(new BufferDesc<Vector4> { Count = (ulong)numbers.Length, Usage = BufferUsage.CopySource, Memory = MemoryPreference.Upload })));
            int numeric = resources.Count;
            resources.Add(new DrawingStageResource<IGraphicsBuffer<Vector4>>(numeric, $"drawing2d.numeric-{numericUpload}.data", GraphicsResourceDescriptor.Buffer(new BufferDesc<Vector4> { Count = (ulong)numbers.Length, Usage = BufferUsage.CopyDestination | BufferUsage.ShaderRead })));
            streams.Add(new DrawingStageRawStream<Vector4>(numericUpload, numeric, numbers));
            int images = page.Images.Length == 0 ? -1 : Add(artifact, (ulong)page.Images.Length, "drawing2d.images", run =>
            {
                var values = (ImagePaintData2D[])page.Images.Clone();
                foreach (DrawingPageReference2D reference in page.References.Where(reference => reference.Image))
                {
                    values[reference.Descriptor] = values[reference.Descriptor] with { Texture = run.Reference<IGraphicsTextureView>(reference.Texture + 1), Sampler = run.Samplers[reference.Sampler < 0 ? Nearest : definition.Samplers[reference.Sampler]] };
                }

                return values;
            });
            int masks = page.Masks.Length == 0 ? -1 : Add(artifact, (ulong)page.Masks.Length, "drawing2d.masks", run =>
            {
                var values = (MaskDescriptor2D[])page.Masks.Clone();
                foreach (DrawingPageReference2D reference in page.References.Where(reference => !reference.Image))
                {
                    values[reference.Descriptor] = values[reference.Descriptor] with { Texture = run.Reference<IGraphicsTextureView>(reference.Texture + 1), Sampler = run.Samplers[reference.Sampler < 0 ? Nearest : definition.Samplers[reference.Sampler]] };
                }

                return values;
            });
            int metadata = mode switch
            {
                0 or 8 or 9 or 12 or 13 => Add<DrawBasicMetadata2D>(artifact, 1, "drawing2d.metadata", run => [new(run.Reference<DrawDirectoryEntry2D>(paints), run.Reference<DrawDirectoryEntry2D>(clips), run.Reference<Vector4>(numeric))]),
                1 => Add<DrawMaskMetadata2D>(artifact, 1, "drawing2d.metadata", run => [new(run.Reference<DrawDirectoryEntry2D>(paints), run.Reference<DrawDirectoryEntry2D>(clips), run.Reference<Vector4>(numeric), run.Reference<MaskDescriptor2D>(masks))]),
                2 or 6 or 7 or 10 or 15 or 16 => Add<DrawImageMetadata2D>(artifact, 1, "drawing2d.metadata", run => [new(run.Reference<DrawDirectoryEntry2D>(paints), run.Reference<DrawDirectoryEntry2D>(clips), run.Reference<Vector4>(numeric), run.Reference<ImagePaintData2D>(images))]),
                4 => -1,
                _ => Add<DrawPageMetadata2D>(artifact, 1, "drawing2d.metadata", run => [new(run.Reference<DrawDirectoryEntry2D>(paints), run.Reference<DrawDirectoryEntry2D>(clips), run.Reference<Vector4>(numeric), run.Reference<MaskDescriptor2D>(masks), run.Reference<ImagePaintData2D>(images))]),
            };
            pages.Add(new(mode, records, numeric, metadata, (uint)page.Records.Length));
        }

        Resources = resources.ToArray();
        Streams = streams.ToArray();
        Pages = pages.ToArray();
        Samplers = definition.Pages.SelectMany(page => page.References).Select(reference => reference.Sampler < 0 ? Nearest : definition.Samplers[reference.Sampler]).Distinct().ToArray();
    }

    internal DrawingProgramLayout(DrawingRecordCompilation2D definition, DrawingCompositeDefinition composite)
    {
        Definition = definition;
        Composite = composite;
        var resources = new List<DrawingStageResource>
        {
            new DrawingStageResource<IGraphicsTexture>(0, "drawing2d.target", GraphicsResourceDescriptor.Texture(definition.Target.Description)),
        };
        foreach (DrawingTextureSchema2D image in definition.Textures)
        {
            resources.Add(new DrawingStageResource<IGraphicsTexture>(resources.Count, $"drawing2d.image-{resources.Count - 1}", GraphicsResourceDescriptor.Texture(image.Texture)));
        }

        int instructionsUpload = resources.Count;
        resources.Add(new DrawingStageResource<IGraphicsShaderDataBuffer<DrawingInstruction>>(instructionsUpload, "drawing2d.instructions.upload", GraphicsResourceDescriptor.ShaderData<DrawingInstruction>(DrawingShaders2D.Fragment, (ulong)composite.Instructions.Length, MemoryPreference.Upload)));
        CompositeInstructions = resources.Count;
        resources.Add(new DrawingStageResource<IGraphicsShaderDataBuffer<DrawingInstruction>>(CompositeInstructions, "drawing2d.instructions.data", GraphicsResourceDescriptor.ShaderData<DrawingInstruction>(DrawingShaders2D.Fragment, (ulong)composite.Instructions.Length)));
        var instructions = new DrawingStageStream<DrawingInstruction>(instructionsUpload, CompositeInstructions, (ulong)composite.Instructions.Length, run => composite.Instructions.Select(instruction => instruction with { Texture = run.Reference<IGraphicsTextureView>(3), Sampler = run.Samplers[Nearest], TextureIndex = -1, SamplerIndex = -1 }).ToArray());
        int numericUpload = resources.Count;
        resources.Add(new DrawingStageResource<IGraphicsBuffer<Vector4>>(numericUpload, "drawing2d.composite.numeric.upload", GraphicsResourceDescriptor.Buffer(new BufferDesc<Vector4> { Count = (ulong)composite.Numeric.Length, Usage = BufferUsage.CopySource, Memory = MemoryPreference.Upload })));
        CompositeNumeric = resources.Count;
        resources.Add(new DrawingStageResource<IGraphicsBuffer<Vector4>>(CompositeNumeric, "drawing2d.composite.numeric.data", GraphicsResourceDescriptor.Buffer(new BufferDesc<Vector4> { Count = (ulong)composite.Numeric.Length, Usage = BufferUsage.CopyDestination | BufferUsage.ShaderRead })));
        Resources = resources.ToArray();
        Streams = [instructions, new DrawingStageRawStream<Vector4>(numericUpload, CompositeNumeric, composite.Numeric)];
        Pages = [];
        Samplers = [Nearest];
    }

    internal static SamplerDesc Nearest { get; } = new() { MinFilter = FilterMode.Nearest, MagFilter = FilterMode.Nearest, MipmapFilter = FilterMode.Nearest, AddressU = AddressMode.ClampToEdge, AddressV = AddressMode.ClampToEdge, LodMaxClamp = 0 };

    internal bool PreserveContent { get; private set; }

    internal DrawingProgramGroup? Group { get; }

    internal DrawingCompositeDefinition? Composite { get; }

    internal int CompositeInstructions { get; }

    internal int CompositeNumeric { get; }

    internal DrawingRecordCompilation2D Definition { get; }

    internal DrawingStageResource[] Resources { get; }

    internal IDrawingStageStream[] Streams { get; }

    internal DrawingStagePage[] Pages { get; }

    internal SamplerDesc[] Samplers { get; }

    internal DrawingPlacement2D? Placement { get; private set; }

    internal ScissorRect? PlacementScissor { get; private set; }

    internal void SetPlacement(DrawingPlacement2D? placement, ScissorRect? scissor)
    {
        Placement = placement;
        PlacementScissor = scissor;
        if (Group is { } group)
        {
            foreach (DrawingProgramLayout page in group.Programs)
            {
                page.SetPlacement(placement, scissor);
            }
        }
    }

    internal void SetPreserveContent(bool preserve)
    {
        PreserveContent = preserve;
        if (Group is { } group)
        {
            foreach (DrawingProgramLayout page in group.Programs)
            {
                page.SetPreserveContent(preserve);
            }
        }
    }
}
