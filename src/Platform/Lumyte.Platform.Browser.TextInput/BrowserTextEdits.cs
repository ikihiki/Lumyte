using Lumyte.TextEditing;

namespace Lumyte.Platform.Browser.TextInput;

/// <summary>Applies ordered DOM acquisitions using the receiving document policy.</summary>
internal static class BrowserTextEdits
{
    internal static void Apply(TextDocument document, BrowserTextPacket packet, ref Guid compositionId)
    {
        TextDocumentSnapshot snapshot = document.CaptureSnapshot();
        string value = document.NormalizeInput(packet.Value);
        using TextDocumentTransaction edit = document.BeginEdit(TextEditOrigin.Platform);
        if ((packet.Kind == "start" || packet.Composing) && snapshot.Composition is null)
        {
            compositionId = Guid.NewGuid();
            int start = Math.Min(snapshot.Selection.Anchor, snapshot.Selection.Active);
            int length = Math.Abs(snapshot.Selection.Active - snapshot.Selection.Anchor);
            var span = new TextSpan(start, length);
            edit.SetComposition(new(compositionId, span, []));
        }

        if (value != snapshot.Text)
        {
            int prefix = 0;
            while (prefix < value.Length && prefix < snapshot.Text.Length && value[prefix] == snapshot.Text[prefix])
            {
                prefix++;
            }

            if (prefix > 0 && prefix < snapshot.Text.Length && char.IsLowSurrogate(snapshot.Text[prefix]))
            {
                prefix--;
            }

            int suffix = 0;
            while (suffix < value.Length - prefix && suffix < snapshot.Text.Length - prefix && value[value.Length - suffix - 1] == snapshot.Text[snapshot.Text.Length - suffix - 1])
            {
                suffix++;
            }

            if (suffix > 0 && suffix < snapshot.Text.Length && char.IsLowSurrogate(snapshot.Text[snapshot.Text.Length - suffix]))
            {
                suffix--;
            }

            edit.Replace(new(prefix, snapshot.Text.Length - prefix - suffix), value.Substring(prefix, value.Length - prefix - suffix), new(packet.Anchor, packet.Active));
        }
        else
        {
            edit.SetSelection(new(packet.Anchor, packet.Active));
        }

        if (packet.Composing)
        {
            var span = new TextSpan(packet.Start, packet.Length);
            edit.SetComposition(new(compositionId, span, [new(span, TextUnderline.Solid, true)]));
        }
        else if (packet.Kind == "end" || snapshot.Composition is not null)
        {
            edit.EndComposition(TextCompositionEnd.Commit);
            compositionId = Guid.Empty;
        }

        edit.Commit();
    }
}
