# 時系列チャートの CPU サンプル

```sh
dotnet run --project samples/Lumyte.UI.Charts.Sample
```

疑似データの複数系列と欠測区間を作り、既存 Wrap に二つのチャートを配置する。
幅を 640 から 320 へ変更して折り返しを確認し、共有 Signal で期間を変更する。
CPU の描画記録と retained scene の再利用を検査して終了する。
Window や GPU の提示、フォント、ネットワーク接続は使用しない。画素表示の検証ではない。
