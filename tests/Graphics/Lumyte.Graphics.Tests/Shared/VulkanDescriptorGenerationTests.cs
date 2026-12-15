using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks compute parity and allocator lifetime independently of graphics encoders.</summary>
public sealed partial class VulkanDescriptorGenerationTests
{
    private static int BindCount(IComputeEncoder encoder, string field) => (int)encoder.GetType().GetField(field, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(encoder)!;
}
