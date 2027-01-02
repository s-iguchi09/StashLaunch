# PR を出す前のライセンスと規約の確認

法律、利用規約、OSS のライセンス、配布先の決まりに触れる変更を、公開する前に見つける。リポジトリは公開なので、push した時点で公開になる。
**PR のたびに必ず行い、飛ばさない。** 文書だけの変更でも、下の 5 項目すべてに「問題なし」「該当する変更なし」「指摘あり」のどれかを付ける。

- 普段は、`main` との差分を調べる。
- 次のどれかに当てはまる PR では、差分だけでなく、**リポジトリ全体と、作ったインストーラーの中身**を調べる。
  - 本体の `Version` を上げた。
  - ライブラリ、`vpk`、.NET のランタイム、インストーラーの作り方を変えた。
  - 通信、監視（キー、マウス、クリップボード）、レジストリ、保存するものを足した。
  - `LICENSE` か、配布や公開の方針を変えた。
- 規約やライセンスは、記憶で判断せず、公式のページか、パッケージに入っている本文を読む。読めなかったものは「未確認」と書く。

## 1. 変更の洗い出し

先に、変更を commit し、`git fetch origin main` を行う（下の差分には、commit していない変更が出ない）。1 つ目で全体を見て、2 つ目から後で見落としを探す。検索で何も出なくても、差分は自分で読む。

```powershell
git diff --stat "origin/main...HEAD"
git diff --name-only "origin/main...HEAD" -- "*.csproj" "*.props" "*.targets" ".config/dotnet-tools.json" ".github" "installer"
git diff --name-only --diff-filter=ACMR "origin/main...HEAD" -- "*.ico" "*.png" "*.jpg" "*.svg" "*.ttf" "*.otf" "*.wav" "*.dll" "*.exe" "*.zip"
git diff --name-only -i -G"copyright|SPDX-License|licensed under|all rights reserved|stackoverflow\.com|gist\.github" "origin/main...HEAD"
git diff --name-only -G"HttpClient|WebRequest|Socket|Process\.Start|ShellExecute|Registry|SetWindowsHookEx|RegisterRawInput|GetAsyncKeyState|Clipboard|DllImport|LibraryImport|https?://" "origin/main...HEAD" -- "src"
dotnet list "src\StashLaunch\StashLaunch.slnx" package --include-transitive
dotnet list "src\StashLaunch\StashLaunch.slnx" package --include-transitive --vulnerable
```

push すると、途中のコミットの中身も公開される。後のコミットで消した秘密情報や個人情報は上の差分に出ないので、途中のコミットも見る。1 つ目は、各コミットの差分（マージは、競合の解決などで手を加えた所だけが出る）、2 つ目は、中身が差分に出ないバイナリの一覧（消したものも出る）、3 つ目は、3 つ以上をまとめたマージの差分である（1 つ目と 2 つ目には出ない。普段は何も出ない）。

```powershell
git log --remerge-diff -p "origin/main..HEAD"
git log --remerge-diff --numstat --format="%h" "origin/main..HEAD" | Select-String "^(-\t-|[0-9a-f]{7,}$)"
git log --min-parents=3 -m -p "origin/main..HEAD"
```

バイナリがあれば、それを足したか変えたコミットを指定し、次のように、リポジトリの外の空のフォルダへ、中身を変えずに取り出して見る。PowerShell 5.1 の `>` は中身を壊し、`git archive` は `.gitattributes` の影響を受けるので使わない。

```powershell
cmd /c "git cat-file blob ""<コミット>:<パス>"" > ""<取り出す先のファイル>"""
git rev-parse "<コミット>:<パス>"
git hash-object --no-filters "<取り出す先のファイル>"
```

後の 2 つの値が同じなら、正しく取り出せている。アーカイブは、その中身も展開して見る。
上の 2 つ目と 3 つ目の結果に、消したコミットしか出ないものは、`main` で公開済みなので見なくてよい。
秘密情報が見つかったら push せず、利用者に知らせる。消すコミットを足すだけでは、履歴に残る。
すでに push していたら、履歴から消しても手遅れなので、鍵やトークンをすぐに無効にして作り直すよう、先に利用者へ頼む。

## 2. 確かめる 5 項目

### (1) Anthropic の利用規約

- 使っているサービスと契約に当てはまる規約と、利用ポリシーを見る。個人向けのサービス（Claude.ai の Pro など）は、仕事で使っていても Consumer Terms、API や法人向けの契約は Commercial Terms が当てはまる。どちらか分からないときは、利用者に聞く。施行日が下の表と違えば、変わった所を読み、表も直す。
- Claude の出力を、公開と配布に使うことに反しない。Claude と競合するものを作る用途や、禁じられた用途に当たらない。
- Anthropic の名前やロゴを、公認や提携と受け取られる形で使っていない。

| 規約 | 確かめた版の施行日 |
| --- | --- |
| [Consumer Terms](https://www.anthropic.com/legal/consumer-terms) | 2025-10-08 |
| [Commercial Terms](https://www.anthropic.com/legal/commercial-terms) | 2025-06-17 |
| [利用ポリシー](https://www.anthropic.com/legal/aup) | 2026-12-08 |

### (2) 依存ライブラリと OSS のライセンス

- 足したか版を変えたものは、間接に入るもの、ビルドの道具、アイコン、フォント、画像、音も含めて、ライセンスの本文を読む。版を上げるとライセンスが変わることがある。
- GPL、AGPL、LGPL、MPL、非商用、改変禁止、ライセンスの記載が無いものは、StashLaunch の MIT での公開と配布に合うかを確かめるまで入れない。
- 配布物に入るものは、`ThirdPartyNotices.txt` に、名前、著作権表示、ライセンスの全文がある。Apache-2.0 のものは、NOTICE も確かめる。
  - 例外: `Microsoft.Windows.SDK.NET.dll` は、全文の代わりに、[使用許諾条件](https://aka.ms/WinSDKLicenseURL)の URL でよい。条件は、全文の同梱ではなく、変えずに配ること、利用者に同等の条件への同意を求めることなどを求めている。このファイルに MIT License が適用されないことと、同意についての文が残っているかを見る。条件が変わっていれば、読み直す。
- `vpk` の版を変えたら、`dotnet tool restore` の後に `node installer/update-rust-notices.mjs` で作り直してある。
- 既知の脆弱性がある版を使っていない。

### (3) 既存のコードの転載と著作権

- 差分に、ほかの OSS、記事、Q&A サイトから写した疑いのあるコードが無い。ほかの人の著作権表示、見慣れない命名や書き方、このリポジトリと合わない言語のコメントを手がかりにする。
- 疑わしいものは、特徴のある行をウェブで検索する。検索に出すのは公開してよい行だけにする。秘密情報や、非公開の計画は出さない。
- 写したものが見つかったら、書き直すか、ライセンスに合わせて表示を足す。

### (4) GitHub の規約と配布

- リポジトリに、100 MiB を超えるファイル、秘密情報、個人情報（メールアドレス、PC の利用者名が入ったパスなど）を足していない。リリースに載せるファイルは、1 つ 2 GiB 未満である。
- マルウェアと誤って判定されやすい作り（難読化、自己書き換え、実行ファイルのダウンロードと実行、ウイルス対策の除外の登録）を足していない。
- README の免責、プライバシー、`SHA-256` の確かめ方と、`installer/release-notes.md` が、変更の後も正しい。

### (5) Windows での配布、セキュリティ、プライバシー

- ファイルの操作、レジストリ、常駐、入力の監視、通信、保存の変更は、利用者が予想できる動きで、README に書いてあり、必要なら設定で切れる。黙って行う動きは、不正指令電磁的記録に関する罪で問題にされるおそれがある。
- 外へ送るものを足したら、送る先、内容、目的が README の「プライバシー」にある。個人情報保護法と、電気通信事業法の外部送信規律に当たるかを確かめる。
- 記録、履歴、ログに、必要の無い個人の情報（押したキー、ファイルの中身、クリップボードの中身）を残していない。
- 署名の有無と、警告が出たときの案内が、実際の配布物と合っている。Windows の保護やウイルス対策を切るように案内していない。
- アンインストールで残るものが、README と合っている。

## 3. 結果の扱い

指摘は、リスクごとに、**該当箇所（ファイル名、パッケージ名）、理由、直し方**を付けて出す。

| リスク | 例 | 扱い |
| --- | --- | --- |
| 高 | 公開方針と矛盾するライセンス、表示の欠落、転載、秘密情報、説明の無い送信 | 直すまで push しない |
| 中 | README やライセンスの一覧と実際の動きの食い違い、既知の脆弱性 | PR を出す前に直す。直せないときは、利用者に聞く |
| 低 | 案内の不足、改善の提案 | 直すか、理由を付けて PR の本文に書く |

- 直したら commit し、push する `HEAD` に対して、直した所をもう一度確かめる。
- 法律の判断が分かれるもの、GitHub の設定の変更、費用のかかるもの（コード署名の証明書など）は、自分で決めずに利用者に聞く。この確認は、法律の専門家の助言の代わりにはならない。
- PR の本文の「確認したこと」に、5 項目の結果を 1 行ずつ書く。秘密情報や個人情報を見つけたときは、本文には書かず、利用者にだけ知らせる。
- `Version` を上げる PR では、公開の前に人が確かめることの一覧（インストール、更新、アンインストール、警告の出方、リリースのファイルと `sha256`、README と実際の画面）も、利用者への報告に付ける。
