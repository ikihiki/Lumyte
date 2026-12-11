# .NETサイト生成の検証

リンク変換、C#の文字列維持と色付け、raw HTMLの拒否、専用マーカーだけの埋め込み、
古い出力の除去、実際のBrowser publishを要求することをxUnitで確認する。
テスト本体は外部プロセス・ブラウザー・GPUを起動しないCPUレーンである。

```sh
dotnet test tests/Tools/Lumyte.Documentation.Site.Tests -c Release
```

対話の実画素・入力・iframe寿命は、サイトworkflowのBrowser検証で別途確認する。
