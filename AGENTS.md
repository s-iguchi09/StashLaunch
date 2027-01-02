# StashLaunch — リポジトリ規約（開発ガイド）

Windows 11 用ランチャー。AI エージェント（Claude / その他モデル）が開発・修正するときは以下の規約を
**常に守ること**。PR ワークフロー（`.claude/skills/pr`）でも同じ規約を適用する。

## プロジェクト概要

- **UI/FW**: WPF / .NET 10（`net10.0-windows10.0.22621.0`）/ Nullable enable
- **アーキテクチャ**: MVVM（**R3** ベース。ReactiveProperty / CommunityToolkit.Mvvm / Prism ではない）
- **主要ライブラリ**: R3, R3Extensions.WPF, Microsoft.Extensions.Hosting（Windows との連携は P/Invoke）
- **ソリューション**: `src\StashLaunch\StashLaunch.slnx`

| プロジェクト                                  | 内容                                                     |
| --------------------------------------- | ------------------------------------------------------ |
| `src\StashLaunch\StashLaunch`           | 本体                                                     |
| `src\StashLaunch\StashLaunch.ShellExtension` | エクスプローラーの右クリックメニューの DLL（Native AOT）                    |
| `tests\StashLaunch.Tests`               | 単体テスト（xUnit / AwesomeAssertions）                        |
| `tests\StashLaunch.ShellVerifier`       | 実際のキー入力で本体を操作し、表示の速さとフォーカスを測る道具                        |

本体の中は機能ごとに分ける。1つの機能に関わる View、ViewModel、コマンド、クエリ、モデルは同じフォルダに置く。

- `Shell/` — 常駐、トレイ、ホットキー、メインウィンドウ
- `Features/<機能名>/` — 機能ごとのまとまり
- `Shared/` — 複数の機能から使う最小限の土台（Mediator、ログ、P/Invoke）

## 絶対に守る不変条件

1. **XML ドキュメントコメント必須（日本語）**
   すべての **クラス・メソッド・プロパティ・イベント** に `/// <summary>` を付ける。
   private メンバーも対象。欠落を見つけたら補う。

2. **MVVM 遵守 / コードビハインドにロジックを書かない**
   `*.xaml.cs`（コードビハインド）に **ビジネスロジック・UI ロジックを書かない**。
   ロジックは ViewModel（R3）へ置く。イベントハンドラ内に処理を書かず、
   `ReactiveCommand` / データバインディング / Behavior で表現する。
   ウィンドウの表示や DWM の操作のように View の実体が要る処理は、専用のサービス（`LauncherWindowService` など）に置く。

3. **読み取りは `IQuery<T>`、変更は `ICommand<T>`**
   ViewModel は状態の保持と入力の制御だけを行い、副作用は `IMediator` へ送る。
   1つのユースケースは、要求とハンドラーを同じ1ファイルに書く。

4. **R3 の使い方**
   XAML からは `{Binding プロパティ名.Value}` で参照する。
   ViewModel は `DisposableBag` を持ち、購読と `BindableReactiveProperty` を `Dispose()` でまとめて破棄する。

5. **ビルドとテストが通ることを必ず確認する**

   ```powershell
   dotnet build "src\StashLaunch\StashLaunch.slnx" -v:minimal
   dotnet test "tests\StashLaunch.Tests\StashLaunch.Tests.csproj"
   ```

   右クリックメニューの DLL を Native AOT で出力するときは、Visual Studio の C++ ビルドツールが要る。

   ```powershell
   $env:PATH += ";${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer"
   dotnet publish "src\StashLaunch\StashLaunch.ShellExtension\StashLaunch.ShellExtension.csproj" -c Release
   ```

6. **文言はすべて日本語**
   コード内コメント・コミットメッセージ・PR タイトル/本文・ユーザーへの報告は日本語で書く。

## 壊しやすいところ

- **`SC_KEYMENU` を握りつぶす処理を消さない。** 消すと、`Alt` を含むキーで呼び出した直後の1文字目が消える。
- **ウィンドウの `ResizeMode` は `CanResize` のままにする。** `NoResize` にすると Acrylic が単色になる。
- **隠している間も、ウィンドウは DWM の cloak で見えなくしたまま表示しておく。** 呼び出しを速くするため。
- **ウィンドウに `WS_EX_APPWINDOW` を残さない。** 残すと、別の仮想デスクトップで呼び出したときに、ウィンドウのあるデスクトップへ切り替わる。
- **閉じる操作を隠す処理に変えるのは `Closing` イベントで行う。** ウィンドウのフックで `WM_CLOSE` を握りつぶすと、アプリの終了時に WPF が `WM_CLOSE` を送り続けて終われなくなる。
- **`ThemeMode` は実験的 API。** `FluentTheme` クラスの外で使わない。
- **データは `%AppData%\StashLaunch` に置く。** `%LocalAppData%\StashLaunch` はインストーラーが使い、削除時に消える。
- **ホットキーの初期設定を PowerToys の既定キーと重ねない。**
- **ウィンドウを隠すときや開くときに、UI スレッドで重い処理をしない。** Stash のマスを作り直すだけでも、直後に押したホットキーの受信が数十 ms 遅れる。マスを作り直すのは、内容が変わったときだけにする。
- **SQLite のファイルは UI スレッドで初めて開かない。** 初回はネイティブの DLL の読み込みで数秒かかることがある。

## バージョン

- 本体の csproj の `Version`（3桁）だけで管理する。ファイルバージョンは4桁で、4桁目は常に 0。
- `Microsoft.Extensions.*` は .NET 10 に合わせて 10 系に固定する。
- 配布するときは、`Version` を上げて `main` に入れてから、同じ版のタグ（`v0.1.0` など）を付けて push する。GitHub Actions（`.github/workflows/build.yml`）がインストーラーを作り、下書きのリリースに載せる。**公開は、GitHub Actions が最後まで成功したことと、中身を確かめてから人が行う。** 途中で失敗したら、下書きを消してからやり直す。タグは付け替えない。
- インストーラーにはまだ署名をしていない。
- ライブラリを追加するか版を上げたら、`ThirdPartyNotices.txt` も直す。`vpk` の版を上げたら、`dotnet tool restore` の後に `node installer/update-rust-notices.mjs` で末尾の節を作り直す（Node.js が要る）。
- 通信、保存するもの、読み取るものを変えたら、README の「プライバシー」も直す。

## 動作確認

- 環境変数 `STASHLAUNCH_DATA_DIR` を設定すると、設定とログの置き場所を差し替えられる。多重起動の判定も置き場所ごとに分かれる。
- 環境変数 `STASHLAUNCH_LOG_LEVEL` に `Debug` を設定すると、ホットキーの受信時刻と表示処理の所要時間もログに出る。
- 環境変数 `STASHLAUNCH_UPDATE_SOURCE` にフォルダ（`vpk pack` の出力先）を設定すると、GitHub の代わりにそこから新しい版を探す。配布した版でも効く。インストーラーで入れた本体だけが更新を確かめる。
- `StashLaunch.ShellVerifier` は実際にキーを入力する。**実行する前に、必ず利用者の了承を取る。**

## その他

- コードは周囲の既存コードのスタイル（命名・コメント密度）に合わせる。
- CodeRabbit のレビュー方針は `.coderabbit.yaml`（日本語・徹底レビュー・上記1/2をチェック）で定義。
- PR 作成〜レビュー対応〜指摘ゼロまでの自動ループは `/pr` スキル（`.claude/skills/pr/SKILL.md`）を使う。
- `/pr` を使わずに PR を出すときも、push の前に、ライセンスと規約の確認（`.claude/skills/pr/compliance-checklist.md`）を必ず行う。
