# Lumyte.UI.Generators

集約 `Lumyte.UI.Compose` に標準モジュールの公開 factory と関数を転送する。delegate、ジェネリック制約、既定値、呼出位置属性と Slot の戻り値型を維持する。部品の定義と実体は所有モジュールに一つだけ存在する。

Slot と操作の拡張は各標準モジュールが `Lumyte.UI` 名前空間へ一度だけ生成する。集約生成器は拡張を複製しない。
