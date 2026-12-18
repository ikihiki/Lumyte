# ValidationMessage

アプリケーションが用意した検証内容を表示するコンテナーである。検証規則やエラーテキストを内蔵せず、子を宣言順に縦配置する。

## 明示したメッセージを表示する

表示用の文字サービスとテーマは標準ホストの継承環境から取得する。独自ホストでは `UiTextContext.Provide` を使って借用サービスを提供する。

```csharp
using Lumyte.UI;
using static Lumyte.UI.Compose;

static Widget CreateError(bool invalid) =>
    ValidationMessage(isVisible: invalid)[Text(value: "名前を入力してください")];
```

既定の `Role` は `Group`。専用のメッセージ引数はなく、通常の子としてTextなどを渡す。`isVisible` は共通Widget引数で既定値は `true`、エラー状態による自動切替は行わない。色やアイコン、複数の説明も子で構成する。

## FormFieldとの組み合わせ

[FormFieldの例](form-field.md#text-と-textbox-を組み合わせる)のように `FormField.Validation()` へ一つのValidationMessageを渡す。スナップショットの `FormField.Validation` は内部のTextではなく、このコンテナーの採用済みIDを示す。

単独のValidationMessageからエディターへの関連は推測しない。FormFieldの `isInvalid` も別途指定する必要がある。検証表示を省略すると関連IDは `null`、非表示として残すと関連IDは保持される。

## 通知の範囲

エラー変更時にOS通知や自動読み上げを発行しない。OSのアクセシビリティ対応には別のブリッジが必要であり、このコンテナーだけでは保証しない。
