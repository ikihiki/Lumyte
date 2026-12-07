using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Large joined resource groups retain materialization and retirement semantics after later merges.</summary>
public sealed class JoinedResourceChainTests
{
    /// <summary>Repeated root lookup must not detach old aliases when the group is subsequently joined again.</summary>
    [Fact]
    public void LongJoinedGroupKeepsAliasesAfterLateMerge()
    {
        var device = new ProfilingDevice();
        using var plan = new ArgumentTablePlan(device);
        using IGraphicsBuffer<uint> buffer = device.CreateBuffer<uint>(new() { Count = 4, Usage = BufferUsage.ShaderRead });
        var scopes = new JoinedResources[4096];
        var references = new IGpuRef<uint>?[scopes.Length];
        for (int i = 0; i < scopes.Length; i++)
        {
            int selected = i;
            scopes[i] = new(plan.CreateShaderResources());
            scopes[i].RegisterBuffer(buffer.SliceElements(0, 4), reference => references[selected] = reference);
        }

        for (int i = 0; i < scopes.Length - 1; i++)
        {
            scopes[i].Join(scopes[i + 1]);
        }

        var late = new JoinedResources(plan.CreateShaderResources());
        scopes[0].Join(late);
        scopes[scopes.Length / 2].Join(scopes[0]);
        plan.Materialize(shareTables: false);

        Assert.Single(device.Tables);
        Assert.All(scopes, scope => Assert.True(scope.IsReady));
        Assert.All(references, reference => Assert.Same(references[0], reference));
        Assert.True(late.IsReady);
        scopes[0].Retire();
        Assert.False(scopes[0].IsReady);
        Assert.All(scopes.Skip(1), scope => Assert.True(scope.IsReady));
        Assert.True(late.IsReady);
        foreach (JoinedResources scope in scopes.Skip(1))
        {
            scope.Retire();
        }

        late.Retire();
        Assert.All(scopes, scope => Assert.False(scope.IsReady));
        Assert.False(late.IsReady);
    }

    private sealed class JoinedResources(ShaderResources resources) : ShaderResources(resources)
    {
        internal void Join(ShaderResources other) => JoinOperation(other);
    }
}
