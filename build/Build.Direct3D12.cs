using Fallout.Common;

namespace Lumyte.Build;

internal sealed partial class Build
{
    [Parameter("Agility SDK channel: Stable (default) or Preview.")]
    public string AgilityChannel { get; set; } = Environment.GetEnvironmentVariable("LumyteAgilityChannel") ?? "Stable";

    private string SelectedAgilityChannel => AgilityChannel.ToUpperInvariant() switch
    {
        "STABLE" => "Stable",
        "PREVIEW" => "Preview",
        _ => throw new ArgumentException("Agility channel must be Stable or Preview."),
    };

}
