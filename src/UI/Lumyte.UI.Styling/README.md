# Lumyte.UI.Styling

テーマは `UiTheme` の不変スナップショットとして渡す。`ThemeColors` は意味のある色を保持し、`ThemeKey<T>` は部品ごとの追加設定を識別する。

```csharp
var theme = StandardThemes.Dark.With(
    ButtonStyle.ThemeKey,
    new ButtonStyle { CornerRadius = 8 });
```

この例では `Lumyte.UI.Controls` と `Lumyte.UI.Styling` の名前空間を使用する。独自部品も同じ仕組みで独自のキーを定義できる。登録値は不変の値として使用し、Widget、Element や借用描画資源の所有権を持ち込まない。

`UiThemeContext.Provide(theme, content)` と集約の `Theme(theme)[content]` は既存 Context へ提供し、表示ノードを追加しない。同型のキーでも identity が異なれば独立する。別 Surface には明示的に提供する。

新しいテーマは新しい宣言の採用を通して交換する。標準 Button の Style はこの部品だけに適用し、子へ ButtonStyle をコピーしない。背景 Slot を明示した領域は標準背景を描画しない。

## Typography

`UiTheme.Typography` contains immutable `Body`, `Heading` and `Label` text styles. A `TextStyle` holds family name, size, weight, italic, line height and letter spacing.
`Style(new UiStyle { Text = style })[subtree]` supplies text and typed component overrides through one general scope. There is no separate Font API and no layout service in a style.
Use `UiStyle.With(key, value)` for component settings. Text merges by property. Typed component entries follow their `ThemeKey<T>` merge policy; the standard Button key merges by property. Explicit component settings win over scoped settings.
Theme copies and typed component overrides retain Typography. UI hosts supply the services independently through their DI ownership scope.
