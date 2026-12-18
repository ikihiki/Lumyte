"""Regenerate the label subset from Noto Sans CJK JP (OFL); not a site build dependency."""
import re
import sys
from pathlib import Path

from fontTools import subset
from fontTools.ttLib import TTFont

root = Path(__file__).resolve().parents[2]
out = root / "samples/Lumyte.Documentation.Runner/Assets/ui-preview/Labels.otf"
characters = set(map(chr, range(32, 127)))
# PasswordBox emits this mask internally rather than taking it from a story string.
characters.add("●")
# Keep short, editable playground labels useful without shipping the full CJK collection.
for first, last in (("ぁ", "ゖ"), ("ァ", "ヶ")):
    characters.update(map(chr, range(ord(first), ord(last) + 1)))
characters.update("ー、。！？・「」開始閉終了試取消中止決削除編集登録完了実行戻新規合計検索再生続行詳細利用設定表示非送信確認定追加保存更新選択解除通知参照注文購入商品書込変更戻次進設定同意作成印刷名前応答読込再試行")
for story in (root / "samples/Lumyte.Documentation.Runner/Host/Browser/Drawing2D").glob("*.story"):
    characters.update("".join(story.read_text(encoding="utf-8").splitlines()).replace("\t", ""))
for guide in (root / "docs/features/ui").rglob("*.md"):
    for code in re.findall(r"(?:kind=drawing2d|lumyte:declarations|lane=integration) -->\s*```csharp(.*?)```", guide.read_text(encoding="utf-8"), re.S):
        if any(token in code for token in ("caption?.Invoke(", "WithText(", "WithLabels(", "UiPreview.CreateLabelFont(", "caption(")):
            characters.update("".join(code.splitlines()).replace("\t", ""))

font = TTFont(sys.argv[1], fontNumber=0, recalcTimestamp=False)
if font["name"].getDebugName(1) != "Noto Sans CJK JP":
    raise ValueError("Expected Noto Sans CJK JP as the first face.")
missing = characters.difference(map(chr, font.getBestCmap()))
if missing:
    raise ValueError(f"Missing glyphs: {sorted(missing)}")

options = subset.Options()
options.name_IDs = ["*"]
subsetter = subset.Subsetter(options=options)
subsetter.populate(text="".join(sorted(characters)))
subsetter.subset(font)
license_text = out.with_name("OFL.txt").read_text(encoding="utf-8")
for record in font["name"].names:
    if record.nameID == 13:
        record.string = license_text.encode(record.getEncoding())
    if record.nameID in (1, 3, 4, 6, 16):
        name = "LumyteLabels" if record.nameID == 6 else "Lumyte Labels"
        record.string = name.encode(record.getEncoding())
cff = font["CFF "].cff
cff.fontNames[0] = "LumyteLabels"
cff[0].FamilyName = cff[0].FullName = "Lumyte Labels"
font.save(out)
print(f"{len(characters)} characters: {out}")
