using Lumyte.TextEditing;

namespace Lumyte.UI.TextEditing.Tests;

/// <summary>Defines text document tests.</summary>
public sealed partial class TextDocumentTests
{
    private sealed class LogicalNavigator : ITextDocumentNavigator
    {
        /// <summary>Navigate.</summary>
        /// <param name = "document">The document.</param>
        /// <param name = "direction">The direction.</param>
        /// <param name = "extend">The extend.</param>
        /// <returns>The operation result.</returns>
        public TextSelection Navigate(TextDocumentSnapshot document, TextNavigation direction, bool extend) => document.Selection;
    }
}
