using System.Reflection;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Vulkan;

namespace Lumyte.Graphics.Drawing.Tests;

/// <summary>Checks every state field participates in cache identity and snapshots detach caller collections.</summary>
public sealed partial class VulkanStateKeyTests
{
    private static object Key(GraphicsRenderStateDesc state)
    {
        object snapshot = Snapshot(state);
        return snapshot.GetType().GetProperty("Key")!.GetValue(snapshot)!;
    }

    private static object Snapshot(GraphicsRenderStateDesc state)
    {
        Type validation = typeof(VulkanDevice).Assembly.GetType("Lumyte.Graphics.Vulkan.PipelineValidation", true)!;
        return validation.GetMethod("State", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [state, new DeviceCaps { MaxColorAttachments = 8, Features = GraphicsFeatures.DepthBiasClamp }])!;
    }

    private static IEnumerable<object> Variants(object source)
    {
        foreach (PropertyInfo property in source.GetType().GetProperties().Where(p => p.SetMethod is not null))
        {
            if (property.Name == nameof(RasterizationStateDesc.DepthClipEnable))
            {
                continue;
            }

            object? current = property.GetValue(source);
            IEnumerable<object?> values;
            if (property.PropertyType == typeof(bool))
            {
                values = [!(bool)current!];
            }
            else if (property.PropertyType == typeof(PrimitiveTopology))
            {
                values = [PrimitiveTopology.LineStrip];
            }
            else if (property.PropertyType.IsEnum)
            {
                values = Enum.GetValues(property.PropertyType).Cast<object>().Where(v => !v.Equals(current)).Take(1);
            }
            else if (property.PropertyType == typeof(uint))
            {
                values = [(uint)current! == 0 ? 1u : 0u];
            }
            else if (property.PropertyType == typeof(int))
            {
                values = [(int)current! + 1];
            }
            else if (property.PropertyType == typeof(float))
            {
                values = [(float)current! + 0.5f];
            }
            else if (property.PropertyType == typeof(IndexFormat?))
            {
                values = [IndexFormat.Uint32];
            }
            else if (current is IReadOnlyList<ColorBlendStateDesc> colors)
            {
                values = Variants(colors[0]).Select(v => (object)new ColorBlendStateDesc[] { (ColorBlendStateDesc)v, colors[1] });
            }
            else
            {
                values = current is null ? [] : Variants(current);
            }

            foreach (object? value in values)
            {
                object clone = source.GetType().GetMethod("<Clone>$")!.Invoke(source, null)!;
                property.SetValue(clone, value);
                yield return clone;
            }
        }
    }
}
