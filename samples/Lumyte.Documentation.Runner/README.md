# ドキュメントのサンプル実行

Markdownを正本とするサンプルを、一つのプロジェクトからIDで実行します。

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -- --list
dotnet run --project samples/Lumyte.Documentation.Runner -- --id 'features/animation/README.md#timeline'
```

本文と補助型はSource Generatorでコンパイルします。実行時の反射、旧サンプルの起動、IDごとの別プロジェクト生成は行いません。
不明なIDは終了コード1で失敗します。サンプルの失敗も成功へ変換しません。

現在はmanagedサンプルの移行中です。Browser・Native固有host、CI・旧プロジェクトの削除は移行完了後に揃えて検証します。
