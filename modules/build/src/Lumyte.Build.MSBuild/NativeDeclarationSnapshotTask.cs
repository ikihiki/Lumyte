using System.Text.Json;
using Microsoft.Build.Framework;

namespace Lumyte.Build;

/// <summary>Transfers the caller's evaluated native declarations without replaying or enumerating project properties.</summary>
public sealed class NativeDeclarationSnapshotTask : Microsoft.Build.Utilities.Task
{
    /// <summary>Gets or sets the selected declaring project.</summary>
    [Required]
    public string Project { get; set; } = "";

    /// <summary>Gets or sets the caller's evaluated build configuration.</summary>
    [Required]
    public string Configuration { get; set; } = "";

    /// <summary>Gets or sets the caller's evaluated runtime identifier.</summary>
    public string RuntimeIdentifier { get; set; } = "";

    /// <summary>Gets or sets whether the consumer supports native linking.</summary>
    public bool HasLinkConsumer { get; set; }

    /// <summary>Gets or sets evaluated items, each carrying its original tool item type.</summary>
    public ITaskItem[] Items { get; set; } = [];

    /// <summary>Gets or sets the invocation-private declaration file.</summary>
    [Required]
    public string OutputFile { get; set; } = "";

    /// <summary>Writes only item metadata needed by the existing typed native declaration reader.</summary>
    public override bool Execute()
    {
        var snapshot = new
        {
            SchemaVersion = 1,
            Project = Path.GetFullPath(Project),
            Configuration,
            RuntimeIdentifier,
            HasLinkConsumer,
            Items = Items.Select(item => new
            {
                ItemType = item.GetMetadata("LumyteSnapshotItemType"),
                Include = item.ItemSpec,
                Metadata = item.CloneCustomMetadata().Keys.Cast<string>()
                    .Where(name => !string.Equals(name, "LumyteSnapshotItemType", StringComparison.OrdinalIgnoreCase))
                    .ToDictionary(name => name, item.GetMetadata, StringComparer.Ordinal),
            }).ToArray(),
        };
        string path = Path.GetFullPath(OutputFile);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(snapshot));
        return true;
    }
}
