# StashLaunch

一時的に使うフォルダ、ファイル、アプリ、URL を放り込んでおき、すぐ起動し、終わったら片付けるための Windows 11 用ランチャーです。

## インストール

[Releases](https://github.com/s-iguchi09/StashLaunch/releases) から `StashLaunch-win-Setup.exe` をダウンロードして実行します。Windows 11（64 ビット）で動きます。.NET 10 のランタイムが無ければ、一緒に入れます。

> [!NOTE]
> まだ署名をしていないので、ダウンロードや実行のときに、Windows やブラウザの警告が出ることがあります。

## 使い方

起動すると窓は出ずに、通知領域（トレイ）に常駐します。

| 操作                          | 動作          |
| --------------------------- | ----------- |
| `Alt + Shift + Space`       | 窓を出す、隠す     |
| `Ctrl + Alt + P`            | エクスプローラーで選んでいる項目を Stash に登録する |
| `Esc`、ほかの窓をクリック             | 窓を隠す        |
| `Ctrl` を続けて2回押す（既定では使いません） | 窓を出す、隠す |
| カーソルを画面の隅や端で止める、デスクトップの何も無い所をダブルクリックする、ホイールをクリックする（既定では使いません） | カーソルの近くに窓を出す |
| トレイのアイコンをクリック               | 窓を出す        |
| トレイのアイコンを右クリック              | 「表示」「終了」を選ぶ |
| 起動中にもう一度 StashLaunch を起動する | 窓を出す        |

## Stash

窓のグリッドに、よく使うファイル、フォルダ、URL を置いておけます。内容と並びは `%AppData%\StashLaunch\stash.db` に保存され、起動し直しても残ります。

| 操作 | マウス | キーボード |
| --- | --- | --- |
| 登録 | エクスプローラーのファイルやフォルダ、ブラウザのアドレスバーの URL を、置きたいマスへドラッグする | エクスプローラーかデスクトップでファイルやフォルダを選び、`Ctrl + Alt + P` |
| 起動 | マスをクリック | 矢印キーで選び、`Enter` |
| 外す | マスを窓の外へドラッグする | 選んで `Delete` |
| 元に戻す | 下に出る「元に戻す」ボタン | `Ctrl + Z` |
| 並べ替え | マスをドラッグする | 選んで `Ctrl + 矢印キー` |

キーボードでの操作は、検索欄が空のときだけ使えます。検索欄に文字があるときは、矢印キーや `Delete`、`Ctrl + Z` は検索欄の編集に使われます。

- 窓はほかの窓をクリックすると隠れます。エクスプローラーからドラッグするときは、ドラッグを始めてからホットキー（既定は `Alt + Shift + Space`）で窓を出し、置きたいマスで離してください。
- 見つからなくなったファイルやフォルダは淡く表示されます。起動しようとすると、外し方を案内します。
- 外した項目は、StashLaunch を終了するまで元に戻せます。
- 起動の履歴（開いたパスや URL と日時）も `stash.db` に残ります。項目を外しても、履歴は消えません。

### エクスプローラーの右クリックメニュー

トレイのアイコンを右クリックし、「右クリックメニューに表示」を選ぶと、エクスプローラーでファイルやフォルダを右クリックしたときに「StashLaunch に追加」が出ます。もう一度選ぶと出なくなります。

Windows の開発者モードがオフのときは、「その他のオプションを確認」の中に出ます（`Shift` を押しながら右クリックすると、すぐに開けます）。

- 自分で足したタブがあれば、「StashLaunch に追加」の中に、最初のタブと足したタブが並びます。選んだタブの末尾に登録します。
- 足したタブが無ければ、「StashLaunch に追加」を選ぶとすぐに登録します。
- 並べるタブの名前は `%AppData%\StashLaunch\contextmenu-tabs.txt` に書いておきます。

## 設定

設定の窓は、トレイのメニューの「設定」か、窓の右上の歯車から開きます。「Windows の起動時に始める」をオンにすると、サインインしたときに常駐を始めます（既定はオフ）。この設定は `settings.json` ではなく、Windows の登録（レジストリの `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`）に書きます。

`%AppData%\StashLaunch\settings.json` を編集し、StashLaunch を起動し直すと反映されます。ファイルが壊れているときは既定値で起動します。ただし、自動の更新は切っていたかもしれないので、設定の窓で選び直すか、ファイルを直して起動し直すまで行いません。

```json
{
  "showHotkey": "Alt+Shift+Space",
  "stashHotkey": "Ctrl+Alt+P",
  "summonByDoubleTap": false,
  "summonByWheelClick": false,
  "summonByDesktopDoubleClick": false,
  "summonByMouse": false,
  "summonPlaces": ["topLeft"]
}
```

`showHotkey` は窓を出し入れするホットキー、`stashHotkey` はエクスプローラーで選んでいる項目を登録するホットキーです。`stashHotkey` は、空（`""`）にすると使いません。どちらも、`Ctrl`、`Alt`、`Shift`、`Win` と1つのキーを `+` でつなげて書きます（例: `Ctrl+Alt+S`、`Win+F2`）。`F1`〜`F24` は単独でも使えます。それ以外のキーには、`Ctrl`、`Alt`、`Win` のどれかが要ります（`Shift+A` のように `Shift` だけでは使えません）。

`summonByDoubleTap` は `Ctrl` の2回押し、`summonByWheelClick` はホイールのクリック、`summonByDesktopDoubleClick` はデスクトップの何も無い所のダブルクリックで窓を出すかどうかです。ホイールのクリックでは、使っているアプリの本来の動きも一緒に起きます。

`summonByMouse` を `true` にすると、カーソルを `summonPlaces` の場所で止めたときに窓を出します。場所は `topLeft`、`top`、`topRight`、`left`、`right`、`bottomLeft`、`bottom`、`bottomRight` から、いくつでも選べます。マウスのボタンを押している間は出しません。

これらの方法では、全画面のアプリを使っている間は窓を出しません。設定の窓でも変えられます。

ログは `%AppData%\StashLaunch\logs` に14日分残ります。登録した項目のパスや URL は書きません。アイコンは `%AppData%\StashLaunch\icons` にためておきます。

## ビルド

.NET 10 SDK が必要です。

```powershell
dotnet build "src\StashLaunch\StashLaunch.slnx"
dotnet test "tests\StashLaunch.Tests\StashLaunch.Tests.csproj"
```

インストーラーは次のコマンドで作ります。`artifacts\installer` に出ます。右クリックメニューの DLL を作るために、Visual Studio の C++ ビルドツールも必要です。

```powershell
powershell -ExecutionPolicy Bypass -File installer\pack.ps1
```

インストーラーで入れたものは、起動したときに GitHub で新しい版を確かめます。修正だけの版（3桁目が上がった版）は裏で取得し、次に起動したときに入れ替えます。入れ替える前に、データベースの控えを `%AppData%\StashLaunch\backups` に取ります（新しい3つを残します）。空き容量が足りないなどで控えを取れなかったときも、入れ替えは行い、ログに残します。1桁目か2桁目が上がった版は、勝手には入れません。お知らせを出すので、トレイのアイコンを右クリックし、「今すぐ更新」「次に起動したときに更新」「この版を飛ばす」から選びます。飛ばした版は、もっと新しい版が出るまで知らせません。設定の「新しい版を自動で確かめて更新する」を外すと、どれも行いません。

アンインストールすると、自動起動と右クリックメニューの登録も外れます。`%AppData%\StashLaunch` の設定と登録した項目は残ります。

## ライセンス

[MIT](LICENSE)
