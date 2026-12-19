using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Lumyte.Documentation.Generators;

/// <summary>Creates theme-default factories for the real component gallery.</summary>
public sealed partial class ControlsGenerator
{
    // Gallery factories keep the same real controls and content, while allowing
    // the selected theme to supply default control appearances.
    private sealed class GalleryDefaultsRewriter(string component, bool identifyTarget) : CSharpSyntaxRewriter
    {
        private static readonly HashSet<string> _controls = new(System.StringComparer.Ordinal)
        {
            "Button", "CheckBox", "Switch", "RadioButton", "ToggleButton", "Slider", "RangeSlider",
            "ScrollBar", "ProgressBar", "BusyIndicator", "ComboBox", "TextBox", "TextArea", "PasswordBox",
            "NumericBox", "DatePicker", "TimePicker", "Autocomplete", "ImeCandidateView", "MenuItem", "Menu", "TabItem", "TabView", "Expander",
            "DialogContent", "Toast",
        };

        private int _surfaceIndex;
        private bool _identified;

        public override SyntaxNode? VisitInvocationExpression(InvocationExpressionSyntax node)
        {
            bool target = identifyTarget && !_identified && node.Expression is SimpleNameSyntax candidate && candidate.Identifier.ValueText == component;
            _identified |= target;
            var result = (InvocationExpressionSyntax)base.VisitInvocationExpression(node)!;
            if (target)
            {
                result = result.WithArgumentList(result.ArgumentList.WithArguments(SyntaxFactory.SeparatedList(
                    result.ArgumentList.Arguments.Where(argument => argument.NameColon?.Name.Identifier.ValueText != "testId")
                        .Append(SyntaxFactory.Argument(SyntaxFactory.LiteralExpression(SyntaxKind.StringLiteralExpression, SyntaxFactory.Literal("gallery-target")))
                            .WithNameColon(SyntaxFactory.NameColon("testId"))))));
            }

            if (node.Expression is SimpleNameSyntax name && _controls.Contains(name.Identifier.ValueText))
            {
                result = result.WithArgumentList(result.ArgumentList.WithArguments(
                    SyntaxFactory.SeparatedList(result.ArgumentList.Arguments.Where(argument => argument.NameColon?.Name.Identifier.ValueText != "style"))));
            }

            if (node.Expression is IdentifierNameSyntax { Identifier.ValueText: "Rectangle" })
            {
                string token = component == "Rectangle" ? "GalleryPrimary" : _surfaceIndex++ % 2 == 0 ? "GalleryBackground" : "GallerySelection";
                result = result.WithArgumentList(result.ArgumentList.WithArguments(SyntaxFactory.SeparatedList(
                    result.ArgumentList.Arguments.Select(argument => argument.NameColon?.Name.Identifier.ValueText == "fill"
                        ? argument.WithExpression(SyntaxFactory.ParseExpression("args." + token)) : argument))));
            }

            return result;
        }

        public override SyntaxNode? VisitElementAccessExpression(ElementAccessExpressionSyntax node)
        {
            var result = (ElementAccessExpressionSyntax)base.VisitElementAccessExpression(node)!;
            ArgumentSyntax[] content = result.ArgumentList.Arguments.Where(argument => !IsDefaultBackground(argument.Expression)).ToArray();
            ExpressionSyntax surface = content.Length == result.ArgumentList.Arguments.Count
                ? result : content.Length == 0 ? result.Expression : result.WithArgumentList(result.ArgumentList.WithArguments(SyntaxFactory.SeparatedList(content)));
            if (result.Expression is InvocationExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "Button" } })
            {
                var themed = (ElementAccessExpressionSyntax)SyntaxFactory.ParseExpression(
                    "Lumyte.UI.Compose.Style(new Lumyte.UI.Styling.UiStyle { Text = new Lumyte.UI.Styling.TextStyle { ForegroundToken = Lumyte.UI.Styling.ThemeTokens.Colors.OnPrimary } })[content]");
                return themed.WithArgumentList(themed.ArgumentList.WithArguments(SyntaxFactory.SingletonSeparatedList(SyntaxFactory.Argument(surface))));
            }

            return surface;
        }

        private static bool IsDefaultBackground(ExpressionSyntax expression) =>
            expression is ElementAccessExpressionSyntax slot
            && slot.Expression is InvocationExpressionSyntax call
            && call.Expression is MemberAccessExpressionSyntax member
            && member.Name.Identifier.ValueText == "Background"
            && member.Expression is IdentifierNameSyntax owner
            && _controls.Contains(owner.Identifier.ValueText);
    }
}
