using Lumyte.Mathematics.Colors;

namespace Lumyte.UI.Controls;

/// <summary>Small ordinary-widget recipes without hidden application state.</summary>
public static class ControlRecipes
{
    /// <summary>Groups fresh command widgets in a horizontal row with ordinary focus traversal.</summary>
    /// <param name="actions">Fresh command declarations.</param>
    /// <returns>A group using the existing Flex layout.</returns>
    public static Widget Toolbar(params Widget[] actions)
    {
        Validate(actions);
        return CoreCompose.Flex(orientation: UiOrientation.Horizontal, spacing: 8, automationName: "Toolbar")[actions];
    }

    /// <summary>Groups fresh status content in a horizontal row.</summary>
    /// <param name="parts">Fresh status declarations.</param>
    /// <returns>A group with no timer or announcement side effects.</returns>
    public static Widget StatusBar(params Widget[] parts)
    {
        Validate(parts);
        return CoreCompose.Flex(orientation: UiOrientation.Horizontal, spacing: 8, automationName: "Status")[parts];
    }

    /// <summary>Builds a persistent message with optional application-owned actions and dismissal.</summary>
    /// <param name="message">Fresh message content.</param>
    /// <param name="severity">The default accent category.</param>
    /// <param name="action">Optional fresh action content.</param>
    /// <param name="dismiss">Optional fresh dismissal content; visibility remains application-owned.</param>
    /// <param name="accent">Optional unit straight-alpha sRGB accent override.</param>
    /// <returns>A padded ordinary group.</returns>
    public static Widget MessageBanner(Widget message, MessageSeverity severity = MessageSeverity.Information, Widget? action = null, Widget? dismiss = null, SRgba<float>? accent = null)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (!Enum.IsDefined(severity))
        {
            throw new ArgumentOutOfRangeException(nameof(severity));
        }

        SRgba<float> color = accent ?? severity switch
        {
            MessageSeverity.Success => new(0.1f, 0.6f, 0.3f, 1),
            MessageSeverity.Warning => new(0.9f, 0.6f, 0.1f, 1),
            MessageSeverity.Error => new(0.8f, 0.2f, 0.2f, 1),
            _ => new(0.17f, 0.39f, 0.79f, 1),
        };
        var content = new List<Widget>
        {
            CoreCompose.Rectangle(width: 4, height: 28, fill: color),
            CoreCompose.Panel(with: [CoreCompose.Flex.Expanded()])[message],
        };
        if (action is not null)
        {
            content.Add(action);
        }

        if (dismiss is not null)
        {
            content.Add(dismiss);
        }

        Widget group = CoreCompose.Flex(orientation: UiOrientation.Horizontal, spacing: 8, crossAxisAlignment: UiCrossAxisAlignment.Center, automationName: severity.ToString(), clipToBounds: true)[content.ToArray()];
        CoreCompose.Padding.All(8)(group);
        return group;
    }

    /// <summary>Builds a warning message using the same persistent banner recipe.</summary>
    /// <param name="message">Fresh message content.</param>
    /// <param name="action">Optional fresh action content.</param>
    /// <param name="dismiss">Optional fresh dismissal content.</param>
    /// <returns>A warning group without global alert side effects.</returns>
    public static Widget Alert(Widget message, Widget? action = null, Widget? dismiss = null) => MessageBanner(message, MessageSeverity.Warning, action, dismiss);

    private static void Validate(Widget[] content)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (content.Any(item => item is null))
        {
            throw new ArgumentException("Recipe content cannot contain null.", nameof(content));
        }
    }
}
