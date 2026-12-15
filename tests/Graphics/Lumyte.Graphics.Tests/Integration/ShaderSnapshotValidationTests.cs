using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Shared;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Category-specific test cases.</summary>
public sealed partial class ShaderSnapshotValidationTests
{
    /// <summary>Rejects malformed resource metadata even when every supplied payload fits its wire size.</summary>
    /// <returns>The completion of shader schema compilation and packing checks.</returns>
    [Fact]
    public async Task DiagnosticsRejectMalformedRootSnapshotsAsync()
    {
        ShaderArtifact artifact = await CompileAsync(ShaderTarget.Wgsl);
        var layout = ShaderDataLayout.Root(artifact.GetTarget(ShaderTarget.Wgsl), "arguments");
        ShaderValueSnapshot valid = Snapshot(new object(), new object(), new object());
        ShaderDataLayout.ValidateSnapshot(valid);

        var errors = new List<(string Name, Exception? Error)>();
        foreach ((string name, ShaderValueSnapshot invalid) in InvalidSnapshots(valid, new object()).Take(4))
        {
            errors.Add((name, Record.Exception(() => ShaderDataLayout.ValidateSnapshot(invalid))));
        }

        foreach ((string name, ShaderValueSnapshot invalid) in InvalidSnapshots(valid, new object()).Take(4))
        {
            Assert.Throws<ArgumentException>(() => layout.ValidateArguments(invalid, validateReferences: true));
        }

        AssertRejected(errors.Where(error => error.Name is "duplicate resource slot" or "reference slot outside wire bytes"));
        Assert.All(errors.Where(error => error.Name is not ("duplicate resource slot" or "reference slot outside wire bytes")), error => Assert.Null(error.Error));
    }
}
