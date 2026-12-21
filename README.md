# StashLaunch

一時的に使うフォルダ、ファイル、アプリ、URL を放り込んでおき、すぐ起動し、終わったら片付けるための Windows 11 用ランチャーです。

> [!NOTE]
> 開発中です。今できるのは、常駐してホットキーで窓を出し入れし、Stash にファイル、フォルダ、URL を登録して起動するところまでです。検索はまだできません。

## 使い方

起動すると窓は出ずに、通知領域（トレイ）に常駐します。

| 操作                          | 動作          |
| --------------------------- | ----------- |
| `Alt + Shift + Space`       | 窓を出す、隠す     |
| `Esc`、ほかの窓をクリック             | 窓を隠す        |
| トレイのアイコンをクリック               | 窓を出す        |
| トレイのアイコンを右クリック              | 「表示」「終了」を選ぶ |
| 起動中にもう一度 StashLaunch を起動する | 窓を出す        |

## Stash

窓のグリッドに、よく使うファイル、フォルダ、URL を置いておけます。内容と並びは `%AppData%\StashLaunch\stash.db` に保存され、起動し直しても残ります。

| 操作 | マウス | キーボード |
| --- | --- | --- |
| 登録 | エクスプローラーのファイルやフォルダ、ブラウザのアドレスバーの URL を、置きたいマスへドラッグする | — |
| 起動 | マスをクリック | 矢印キーで選び、`Enter` |
| 外す | マスを窓の外へドラッグする | 選んで `Delete` |
| 元に戻す | 下に出る「元に戻す」ボタン | `Ctrl + Z` |
| 並べ替え | マスをドラッグする | 選んで `Ctrl + 矢印キー` |

- 窓はほかの窓をクリックすると隠れます。エクスプローラーからドラッグするときは、ドラッグを始めてから `Alt + Shift + Space` で窓を出し、置きたいマスで離してください。
- 見つからなくなったファイルやフォルダは淡く表示されます。起動しようとすると、外し方を案内します。
- 外した項目は、StashLaunch を終了するまで元に戻せます。

## 設定

`%AppData%\StashLaunch\settings.json` を編集し、StashLaunch を起動し直すと反映されます。ファイルが壊れているときは既定値で起動します。

```json
{
  "showHotkey": "Alt+Shift+Space"
}
```

`showHotkey` は、`Ctrl`、`Alt`、`Shift`、`Win` と1つのキーを `+` でつなげて書きます（例: `Ctrl+Alt+S`、`Win+F2`）。`F1`〜`F24` は単独でも使えます。それ以外のキーには、`Ctrl`、`Alt`、`Win` のどれかが要ります（`Shift+A` のように `Shift` だけでは使えません）。

ログは `%AppData%\StashLaunch\logs` に14日分残ります。アイコンは `%AppData%\StashLaunch\icons` にためておきます。

## ビルド

.NET 10 SDK が必要です。

```powershell
dotnet build "src\StashLaunch\StashLaunch.slnx"
dotnet test "tests\StashLaunch.Tests\StashLaunch.Tests.csproj"
```

## ライセンス

[MIT](LICENSE)
