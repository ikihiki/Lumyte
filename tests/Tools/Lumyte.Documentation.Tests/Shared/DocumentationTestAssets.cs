namespace Lumyte.Documentation.Tests;

/// <summary>Resolves real assets required by documented integration scenarios.</summary>
public static class DocumentationTestAssets
{
    /// <summary>Gets an explicitly configured or standard system font; missing assets fail the test.</summary>
    public static string FontFile
    {
        get
        {
            string? configured = Environment.GetEnvironmentVariable("LUMYTE_TEST_FONT");
            if (configured is not null)
            {
                return File.Exists(configured) ? configured : throw new FileNotFoundException("Configured documentation test font is missing.", configured);
            }

            string[] candidates =
            [
                Path.Combine(AppContext.BaseDirectory, "Fonts", "DejaVuSans.ttf"),
                "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf",
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "segoeui.ttf"),
            ];
            return candidates.FirstOrDefault(File.Exists) ?? throw new FileNotFoundException("Set LUMYTE_TEST_FONT to a real font file.");
        }
    }
}
