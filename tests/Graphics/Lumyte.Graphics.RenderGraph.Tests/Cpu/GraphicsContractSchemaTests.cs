using Lumyte.Graphics.Pipelines;
using Xunit;

namespace Lumyte.Graphics.RenderGraph.Tests;

/// <summary>Checks immutable schema identity and single-evaluation input acquisition.</summary>
public sealed partial class GraphicsContractSchemaTests
{
    /// <summary>Acquisition, snapshot and validation run once; reads do not repeat callbacks.</summary>
    [Fact]
    public void ProjectionCachesFrozenValuesAfterValidation()
    {
        var events = new List<string>();
        var field = new GraphicsInputField<int, int[]>(
            "numbers",
            frame =>
        {
            events.Add("read");
            return [frame];
        },
            value =>
        {
            events.Add("freeze");
            return (int[])value.Clone();
        });
        var shape = new GraphicsShape<int>([field]);
        var projection = new GraphicsInputProjection<int>(shape, 7, _ => events.Add("validate"));
        Assert.Same(projection.Value(field), projection.Value(field));
        Assert.Equal(7, projection.Value(field)[0]);
        Assert.Equal(["validate", "read", "freeze"], events);
        var other = new GraphicsInputField<int, int[]>("numbers", _ => []);
        Assert.Throws<ArgumentException>(() => projection.Value(other));
    }

    /// <summary>Schema construction copies caller storage and rejects incompatible identities.</summary>
    [Fact]
    public void SchemaCopiesAndChecksFields()
    {
        var field = new GraphicsInputField<int, int>("value", value => value);
        GraphicsField[] fields = [field];
        var shape = new GraphicsShape<int>(fields);
        fields[0] = new GraphicsInputField<int, int>("other", value => value);
        Assert.Same(field, shape.Fields[0]);
        Assert.Throws<ArgumentException>(() => new GraphicsShape<int>([field, field]));
        Assert.Throws<ArgumentException>(() => new GraphicsShape<int>([field, new GraphicsInputField<int, int>("value", value => value)]));
        Assert.Throws<ArgumentException>(() => new GraphicsShape<string>([field]));
        Assert.Throws<ArgumentException>(() => new GraphicsShape<int>(new GraphicsField[4097]));
    }

    /// <summary>Invalid frame validation must precede every acquisition callback.</summary>
    [Fact]
    public void ValidationFailureDoesNotAcquireInputs()
    {
        int reads = 0;
        var field = new GraphicsInputField<int, int>("value", value =>
        {
            reads++;
            return value;
        });
        var shape = new GraphicsShape<int>([field]);
        Assert.Throws<ArgumentException>(() => new GraphicsInputProjection<int>(shape, 0, _ => throw new ArgumentException("invalid frame")));
        Assert.Equal(0, reads);
    }
}
