## 入れ方

`StashLaunch-win-Setup.exe` をダウンロードして実行してください。Windows 11（64 ビット）で動きます。.NET 10 のランタイムがなければ、確認のメッセージを出してから、Microsoft のサイトからダウンロードして入れます。

- **まだ署名をしていません。** Windows やブラウザの警告が出ることがあり、スマート アプリ コントロールがオンの PC では起動できないことがあります。StashLaunch のために、この機能やウイルス対策をオフにしないでください。実行する前に、`Get-FileHash .\StashLaunch-win-Setup.exe` の結果を、このページのファイルの横に出る `sha256` の値と比べてください。詳しくは [README](https://github.com/s-iguchi09/StashLaunch#実行する前にまだ署名をしていません) をご覧ください。
- **起動すると GitHub で新しい版を確かめ、修正だけの版は自動で更新します**（初期設定ではオン）。設定の「新しい版を自動で確かめて更新する」で切れます。
- **エクスプローラーの右クリックメニュー**は、タスクバーの右端のアイコンを右クリックし、「右クリックメニューに表示」にチェックを付けると出ます。Windows の開発者モードがオフのときは、「その他のオプションを確認」の中に出ます。
- ほかのファイルは、自動の更新などに使います。ダウンロードする必要はありません。

## ライセンス

StashLaunch は [MIT](https://github.com/s-iguchi09/StashLaunch/blob/main/LICENSE) です。[使っているライブラリのライセンス](https://github.com/s-iguchi09/StashLaunch/blob/main/src/StashLaunch/StashLaunch/Features/About/ThirdPartyNotices.txt)も、インストール先にファイルで入ります。同梱の `Microsoft.Windows.SDK.NET.dll` には [Microsoft Windows SDK の使用許諾条件](https://aka.ms/WinSDKLicenseURL)が適用されます。インストールまたは使用した時点で、このファイルについて、その条件に同意したものとします。
