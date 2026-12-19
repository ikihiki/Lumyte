namespace Lumyte.UI.Controls;

/// <summary>Owns accepted label/editor/error identities and ordinary stacked layout.</summary>
/// <param name="widget">The passive field declaration.</param>
public sealed class FormFieldElement(Compose.Definitions.FormField widget) : ContentSectionsElement(widget)
{
    /// <inheritdoc/>
    protected override UiFormFieldState? AutomationFormField
    {
        get
        {
            var declaration = (Compose.Definitions.FormField)Widget;
            UiElement? label = GetChildren(declaration.LabelChildren).SingleOrDefault();
            UiElement? editor = GetChildren(declaration.EditorChildren).SingleOrDefault();
            UiElement? validation = GetChildren(declaration.ValidationChildren).SingleOrDefault();
            return label is null || editor is null ? null : new(label.AutomationId, editor.AutomationId, validation?.AutomationId, declaration.IsInvalid);
        }
    }
}
