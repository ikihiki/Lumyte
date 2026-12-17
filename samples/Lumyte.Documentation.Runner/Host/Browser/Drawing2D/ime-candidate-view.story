using System;
using Lumyte.UI;
using Lumyte.TextEditing;
using static Lumyte.UI.CoreCompose;
using static Lumyte.UI.TextEditing.Compose;

var list = new ImeCandidateListId(Guid.NewGuid(), 1, 1);
return UiPreview.WithEditor(editor =>
{
    var candidates = new ImeCandidateSnapshot(list, 1, 0,
        [new(0, Story.Text("first", "保存")), new(1, Story.Text("second", "ほぞん")),
         new(2, Story.Text("third", "ホゾン"))],
        0, [0], 0, ImeCandidateOperations.Select);
    return ImeCandidateView(candidates: candidates, layoutProvider: editor,
        width: 160, with: [Align.Center()]);
});
