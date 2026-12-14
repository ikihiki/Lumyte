using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

internal sealed class DrawingProgramGroup
{
    internal DrawingProgramGroup(DrawingRecordCompilation2D definition)
    {
        var resources = new List<DrawingStageResource>
        {
            new DrawingStageResource<IGraphicsTexture>(0, "drawing2d.target", GraphicsResourceDescriptor.Texture(definition.Target.Description)),
        };
        foreach (DrawingTextureSchema2D image in definition.Textures)
        {
            resources.Add(new DrawingStageResource<IGraphicsTexture>(resources.Count, $"drawing2d.image-{resources.Count - 1}", GraphicsResourceDescriptor.Texture(image.Texture)));
        }

        Programs = new DrawingProgramLayout[definition.Pages.Length];
        Mappings = new int[definition.Pages.Length][];
        for (int index = 0; index < definition.Pages.Length; index++)
        {
            DrawingPageAnalysis2D page = definition.Pages[index];
            int[] images = page.References.Select(reference => reference.Texture).Distinct().ToArray();
            int[] samplers = page.References.Where(reference => reference.Sampler >= 0).Select(reference => reference.Sampler).Distinct().ToArray();
            DrawingPageReference2D[] references = page.References.Select(reference => reference with { Texture = Array.IndexOf(images, reference.Texture), Sampler = reference.Sampler < 0 ? -1 : Array.IndexOf(samplers, reference.Sampler) }).ToArray();
            var selected = new DrawingRecordCompilation2D(definition.Target with { LoadOp = index == 0 ? definition.Target.LoadOp : AttachmentLoadOp.Load }, [page with { References = references }], images.Select(image => definition.Textures[image]).ToArray(), samplers.Select(sampler => definition.Samplers[sampler]).ToArray());
            var program = new DrawingProgramLayout(selected);
            Programs[index] = program;
            int[] mapping = new int[program.Resources.Length];
            for (int slot = 0; slot <= images.Length; slot++)
            {
                mapping[slot] = slot == 0 ? 0 : images[slot - 1] + 1;
            }

            for (int slot = images.Length + 1; slot < program.Resources.Length; slot++)
            {
                mapping[slot] = resources.Count;
                resources.Add(program.Resources[slot].Remap(resources.Count, $"drawing2d.page-{index}.{program.Resources[slot].Name}"));
            }

            Mappings[index] = mapping;
        }

        Resources = resources.ToArray();
    }

    internal DrawingProgramLayout[] Programs { get; }

    internal int[][] Mappings { get; }

    internal DrawingStageResource[] Resources { get; }
}
