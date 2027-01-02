---
name: pr
description: 現在の変更をPR化し、CodeRabbitのレビュー指摘がゼロになるまで自動で修正ループを回す。PRを出す・CodeRabbitレビュー対応・レビュー指摘の修正を頼まれたときに使う。
---

# PR レビュー自動化スキル（StashLaunch）

現在の変更を Pull Request にし、CodeRabbit のレビュー指摘が **ゼロになるまで** 自動で
「レビュー → 一括修正 → 再レビュー」のループを回す。

- リポジトリ: `s-iguchi09/StashLaunch` / ベースブランチ: `main`
- 実行モード: **完全自動**（指摘ゼロまで commit / push / 再レビューを繰り返す）
- **承認プロンプトを出さない**: 各ステップでユーザーに確認を求めず自律的に進める。
  PR URL や各ラウンドの結果は都度「報告」するが、続行のための承認待ちはしない。
  人に問い合わせるのは異常時のみ（gh 未認証・ビルド恒久失敗・最大ラウンド未収束など）。

## 環境自動切替（Webhook / ポーリング）

実行環境に応じて **GitHub の操作手段とレビュー待ち方式を自動で切り替える**。

- **モード A（Webhook）**: **GitHub MCP ツール（`mcp__github__*`）が利用可能な場合**
  （claude.ai Web 環境などで GitHub 連携済み）。`subscribe_pr_activity` で PR を購読し、
  レビュー/CI イベントを `<github-webhook-activity>` として **プッシュで受け取る**。`sleep`
  ポーリングは不要。**こちらを優先する。**
- **モード B（ポーリング）**: **GitHub MCP ツールが無い場合**（ローカル PC の Claude Code CLI など）。
  PR 操作は `gh` CLI で行う（PowerShell からでも可）。**レビュー待ちの監視ループは Git Bash
  （Bash ツール）で実行する** — ループは `mktemp` / `awk` / `trap` / `${var:+...}` 等の
  POSIX シェル機能に依存するため、PowerShell では動かない点に注意。

> 各手順は「A / B」で分岐して記述する。まずステップ 1 でどちらのモードかを判定すること。

---

## 絶対に守る不変条件（リポジトリ規約）

**正典はリポジトリ直下の [`AGENTS.md`](../../../AGENTS.md)。修正・レビュー対応の前に必ず読むこと。**
本スキルの修正（CodeRabbit 指摘対応・新規コード）はすべて AGENTS.md の規約に従う。要点のみ再掲:

- **XML ドキュメントコメント必須（日本語）** — 全クラス/メソッド/プロパティ/イベント（private 含む）
- **MVVM 遵守** — コードビハインド（`*.xaml.cs`）にロジックを書かない（ViewModel / R3 へ）
- **ビルドとテストが通ることを必ず確認する**（`dotnet build` と `dotnet test`。手順は AGENTS.md 参照）
- **文言はすべて日本語**（コメント・コミット・PR・報告）

---

## 手順

### 1. 前提確認 ＆ モード判定

- **モード判定**: GitHub MCP ツール（`mcp__github__*`、特に `subscribe_pr_activity` /
  `create_pull_request`）が利用可能かを確認する。
  - 使える → **モード A（Webhook）**
  - 使えない → **モード B（ポーリング）**。この場合 `gh auth status` で認証を確認
    （未認証なら停止して案内）。
- リポジトリと現在ブランチ・変更状況を確認: `git status` / `git branch --show-current`。
- 以降、決定したモードで各ステップの「A / B」いずれかを実行する。

### 2. ブランチ準備

- **`main` 上にいる場合**: 変更内容から命名した feature ブランチを作成する
  （例: `feature/<topic>` / `fix/<topic>` / `docs/<topic>`）。

  ```powershell
  git switch -c feature/<topic>
  ```

- 未コミットの変更があれば commit する。ただし **無条件に全部 stage しない**:
  - `git status` / `git diff`（未ステージ）/ `git diff --cached`（**既に index にある分**）で
    変更の由来を確認する。既に stage 済みの無関係な変更・秘密情報が残っていないかも必ず見る。
  - **今回の PR の対象のみを明示的に stage** する（`git add <パス>`。同一ファイル内に無関係な
    hunk が混ざるなら `git add -p` で hunk 単位に選ぶ）。`git add -A` / `git commit -a` は使わない。
  - **対象外が既に index に stage されていたら `git restore --staged -- <パス>` で index から外す**
    （`git add` は既存の staged 差分を解除しないため、放置すると commit・push されてしまう）。
  - 対象外の変更・身に覚えのない差分・秘密情報が混在して分離できない場合は、**push せず停止して
    ユーザーへ報告**する。
  - 日本語メッセージで論理単位ごとに commit。メッセージ末尾に付与:
    `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`
- **未コミットの変更の有無にかかわらず**、push の前に AGENTS.md の `dotnet build` と `dotnet test` を実行する。
  失敗したら直して commit してから進む（レビューが初回で指摘ゼロだと、ステップ 6 の検証を一度も通らずに終わるため）。
- push の前に、[PR を出す前の確認](pre-pr-checklist.md)を行う。変更に関わる観点を選び、直すものは直し、足りないテストを足す。
  直したら、ビルドとテストをもう一度通し、commit してから進む。
- push の前に、[ライセンスと規約の確認](compliance-checklist.md)を**毎回必ず**行う。リスクが高い指摘が残っている間は push しない。
- リモートへ push: `git push -u origin <branch>`
- **PR に出せる変更が無い場合**（`main` と差分ゼロ）はその旨を報告して停止。

### 3. PR 作成 または 既存 PR の再開

まず既存のオープンな `main` 宛て PR が無いか確認し、あれば再利用（重複作成防止）。
タイトル・本文は日本語で、変更概要 / 目的 / 主な変更点 / 確認したこと（テストの件数、ライセンスと規約の確認の結果）/ 未確認のことを記載する。

- **A（Webhook）**:
  - 既存確認: `mcp__github__list_pull_requests`（`head` にブランチ、`base` に `main`）。
    返却の `base.ref == "main"` を必ず確認する。
  - 無ければ作成: `mcp__github__create_pull_request`（`base: main`）。
  - **購読**: `subscribe_pr_activity` で PR を購読し、以降のイベントを
    `<github-webhook-activity>` として受け取れるようにする。
  - **購読直後に状態を再取得**して取りこぼしを補う: `mcp__github__pull_request_read`
    （`get_status` / `get_check_runs` / `get_reviews` / `get_review_comments`）。
- **B（ポーリング）**:
  - 既存確認: `gh pr list --head <branch> --base main --state open`
  - 無ければ作成:

    ```powershell
    gh pr create --base main --head <branch> --title "<日本語タイトル>" --body "<日本語本文>"
    ```

- PR 番号（`<n>`）と URL を保持し、**必ずユーザーに PR URL を提示**する。

### 4. CodeRabbit レビューを依頼

CodeRabbit App は導入済み。ただし、このリポジトリでは **PR を作っても自動ではレビューされない**
（スターが 10 未満の公開リポジトリには自動レビューを行わない、というお知らせが付くだけ）。
`.coderabbit.yaml` は `auto_incremental_review: false` のため、push でも再レビューされない。
**初回も含めて、必ず PR に明示コメントで依頼する。** PR を作ったら、自動レビューを待たずにすぐ依頼する。

**初回の依頼の前に**、[PR を出す前の確認](pre-pr-checklist.md)の「レビューの順番」を終える（CLI の `--deep` と `code-review` の両方で、直すべき指摘が無い状態にする）。
そこで直した分は、commit し、直した差分について[ライセンスと規約の確認](compliance-checklist.md)をもう一度行ってから push し、PR の先頭コミットが手元と同じことを確かめてから依頼する。
どちらかが使えない環境では、使えるものだけを行い、行わなかったものを PR の本文と報告に書いて進む。

**依頼コマンドはラウンドで使い分ける**（収束性・使用量・ノイズ低減のため）:

- **初回ラウンド** → `@coderabbitai full review`（PR 全体を網羅レビュー）。
- **2 ラウンド目以降** → `@coderabbitai review`（**インクリメンタル**。直前の修正差分だけを検証）。
  解決済みの蒸し返しが少なく、指摘ゼロへ収束しやすい。使用量も少ない。
- 網羅性を再確認したい時（例: マージ直前）だけ、任意で `full review` を使う。

投稿方法:

- **A（Webhook）**: `mcp__github__add_issue_comment`（または同等の PR コメントツール）で上記コマンドを投稿。
  投稿の直前に、毎回（PR を作った直後、既存 PR を再開したとき、修正を push した後の再依頼のどれでも）、B と同じく基準時刻 `since`、先頭コミット `head`、依頼の前からあるレビューとコメントの ID を記録し直し、選ぶときに除く。
  記録の後、投稿の直前にもう一度 `head` を取得し、記録した値と違えば記録からやり直す（記録と投稿の間の push で、依頼の対象を取り違えないため）。
  記録し直さないと、修正を push した後も `head` が古いままになり、新しいレビューを採用できずに待ち続けるため。
  前の依頼の結果を待つ決まり（下の「依頼を重ねない」）は A にも当てはまる。
- **B（ポーリング）**: レビュー依頼の **直前に基準時刻を記録**する。同一秒のレビュー取りこぼしを
  防ぐため **1 秒前にずらす**（`since=$(date -u -d '-1 second' +%Y-%m-%dT%H:%M:%SZ)`）。PR の先頭コミットも記録する（`head=$(timeout 50 gh api repos/s-iguchi09/StashLaunch/pulls/<n> --jq .head.sha)`）。
  取得に失敗したとき（終了状態が 0 でない、または `head` が空）は、依頼を投稿せずに止める。
  投稿の直前にもう一度先頭コミットを取り、`head` と違えば記録からやり直す（記録と投稿の間の push で、依頼の対象を取り違えないため）。
  さらに、依頼の前からあるレビューとコメントの ID を記録しておき、前のラウンドの結果を今回の結果と取り違えないようにする。
  時刻だけで絞ると、1 秒の余白に入った前のラウンドの完了コメントを拾うことがあるため。そのうえで投稿する。
  同じコミットへの依頼は重ねない。前の依頼の結果（レビュー、上限のお知らせ）を待ってから次の依頼を出す。
  重ねると、前の依頼の結果を今回の結果と見分けられないため。

**依頼を重ねない（A / B 共通）**: 完了コメントはどの依頼のものかを示さないので、依頼ごとに投稿の時刻と `head` を控え、前の依頼の結果（レビューか完了コメント）が届くまでは、`head` が同じでも違っても新しい依頼を出さない。
上限のお知らせ（`Review limit reached`）が届いたときは、示された待ち時間が過ぎても前の依頼のレビューも完了コメントも届いていなければ、その依頼は終わったものとして扱い、次の依頼を出してよい（下の「先頭コミットが変わったとき」の上限の扱いと同じ）。
セッションを再開したときも、記録の前に PR のコメントを見て、結果の届いていない依頼が無いかを確かめる。
- 届いた結果の依頼の `head` が今の `head` と同じなら、依頼し直さず、その結果をステップ 5 の手順で集めて使う（先に `known` を記録すると、その結果を除いてしまうため）。
- `head` が違えば、その ID を `known` に足してから、記録と依頼を行う。
- 前の依頼の結果が届いたかを見分けられないときは、15 分待ってから、ステップ 5 の「タイムアウト / フォールバック」に従って判断する。

  ```bash
  # 取得に失敗したら、レビューを依頼せずに止める(取り違えを防げないため)
  known=$(mktemp)
  timeout 50 gh api --paginate "repos/s-iguchi09/StashLaunch/pulls/<n>/reviews?per_page=100" --jq '.[].id' > "$known" \
    && timeout 50 gh api --paginate "repos/s-iguchi09/StashLaunch/issues/<n>/comments?per_page=100" --jq '.[].id' >> "$known" \
    || { echo "API_ERROR known"; exit 1; }
  ```

  ```powershell
  # 初回ラウンド
  gh pr comment <n> --body "@coderabbitai full review"
  # 2 ラウンド目以降
  gh pr comment <n> --body "@coderabbitai review"
  ```

> 「1回で指摘を修正」= 明示依頼した1回のレビューで出た **全 actionable 指摘をまとめて1パスで修正** する運用
> （push 毎の自動再レビューは `.coderabbit.yaml` の `auto_incremental_review: false` で抑止済み）。

### 5. レビュー完了待ち ＆ 指摘収集（承認不要）

CodeRabbit のレビューは数分かかる。完了を待って自動で次へ進む。ユーザーへの承認要求や
「確認しますか?」の問い合わせはしない。「review in progress」等の**処理中表示がある間は次へ進まない**。

- **A（Webhook）**: `sleep` ポーリングはしない。レビュー/CI 結果は `<github-webhook-activity>`
  イベントとしてセッションに届くので **到着を待つ**。長時間反応が無い場合のみ
  `mcp__github__pull_request_read`（`get_reviews` / `get_review_comments` / `get_status`）で
  状況を確認して続行する（ユーザーには聞かない）。
- **B（ポーリング）**: **Git Bash（Bash ツール）でバックグラウンドの監視ループ**を回す
  （前景 `sleep` は使わず、`run_in_background`＝デタッチ実行）。判定は **構造化フィールドを主**に行い、
  **レビュー完了を2系統で検知する**（どちらかが `$since` 後に現れたら1ラウンド完了）:
  - **指摘あり**: `coderabbitai[bot]` の**新規レビュー提出**（`/pulls/<n>/reviews`。
    `.user.type=="Bot"` かつ `login` が `coderabbitai` で始まり `submitted_at>$since`）。
  - **指摘ゼロ**: CodeRabbit は review を出さず「**Action performed / Review finished**」の
    **issue コメント**（`/issues/<n>/comments`）だけを返す。**これもクリーン完了として検知する**。
    ※ これが無いと、指摘ゼロの回はタイムアウトするまで判定できない（実運用で判明した検知漏れ）。
  bot 名や「Actionable comments posted:」本文への依存は補助に留める。取得は **`gh api --paginate`
  （全ページ）＋ gh 内蔵 `--jq`** で行う（外部 `jq` 不要。認証は gh が処理するのでトークンは argv に
  出ない）。件数は行数で数える。レート消費は 60 秒間隔で十分小さい。

  > 一覧の条件付きリクエスト（ETag）は先頭ページの ETag しか反映せず、100 件目以降の新レビューを
  > 取りこぼす恐れがあるため使わない。素直な全ページ集計にする。

  ```bash
  n="<PR番号>"; since="<ステップ4Bで記録した時刻(1秒マージン)>"; repo="s-iguchi09/StashLaunch"
  head="<ステップ4Bで依頼の直前に記録した PR の先頭コミット(gh api repos/$repo/pulls/$n --jq .head.sha)>"
  known="<ステップ4Bで依頼の直前に記録した、既存のレビューとコメントの ID のファイル>"
  filt='.user.type=="Bot" and (.user.login|startswith("coderabbitai"))'
  deadline=$(( $(date +%s) + 900 ))                       # 15分で打ち切り
  while [ "$(date +%s)" -lt "$deadline" ]; do
    # timeout でハング対策（gh api 自体にリクエストtimeoutは無い）。--paginate で全ページ集計
    # (1) 指摘あり: 新規レビュー提出
    # 依頼の後に別のコミットが push されたら、古いレビューを完了と見なさず、依頼し直す
    cur=$(timeout 50 gh api "repos/$repo/pulls/$n" --jq .head.sha); rc=$?
    [ "$rc" -ne 0 ] && { echo "API_ERROR head rc=$rc"; exit 1; }
    [ "$cur" != "$head" ] && { echo "HEAD_CHANGED $head -> $cur"; exit 2; }
    rev=$(timeout 50 gh api --paginate "repos/$repo/pulls/$n/reviews?per_page=100" \
      --jq ".[]|select($filt and .submitted_at>\"$since\" and .commit_id==\"$head\")|.id"); rc=$?
    rev=$(printf '%s\n' "$rev" | grep -vxF -f "$known" | grep .)          # 依頼の前からあるものは除く
    [ "$rc" -ne 0 ] && { echo "API_ERROR rev rc=$rc"; exit 1; }   # 失敗を0扱いにしない
    # (2) 指摘ゼロ: review 提出は無く「Review finished」完了コメントだけが返る
    ack=$(timeout 50 gh api --paginate "repos/$repo/issues/$n/comments?per_page=100" \
      --jq ".[]|select($filt and .created_at>\"$since\" and (.body|test(\"Review finished|Actionable comments posted\")))|.id"); rc=$?
    [ "$rc" -ne 0 ] && { echo "API_ERROR ack rc=$rc"; exit 1; }
    ack=$(printf '%s\n' "$ack" | grep -vxF -f "$known" | grep .)
    # 取得している間に push されていないかを、完了と判定する直前にも確かめる
    cur=$(timeout 50 gh api "repos/$repo/pulls/$n" --jq .head.sha); rc=$?
    [ "$rc" -ne 0 ] && { echo "API_ERROR head rc=$rc"; exit 1; }
    [ "$cur" != "$head" ] && { echo "HEAD_CHANGED $head -> $cur"; exit 2; }
    if [ -n "$rev$ack" ]; then                             # どちらかあれば1ラウンド完了
      # 指摘の収集で使うので、件数ではなく ID を出す
      echo "review-complete rev_ids=$(printf '%s' "$rev"|tr '\n' ' ') ack_ids=$(printf '%s' "$ack"|tr '\n' ' ')"; break
    fi
    sleep 60
  done
  ```

**指摘の収集**（モード共通。A は MCP、B は `gh api --paginate --jq`）:

- レビュー本文: `.../pulls/<n>/reviews`（A: `mcp__github__pull_request_read` `get_reviews`）
- インラインコメント: `.../pulls/<n>/comments`（A: 同 `get_review_comments`）。
  **完了を検知したレビューの ID で絞る**（`--jq ".[]|select(.pull_request_review_id==<検知したレビューID>)"`）。
  ID は、B では監視の出力（`rev_ids=`）のもの、A では完了を知らせた Webhook のイベント（`pull_request_review` の `review.id`）のものを使い、一覧を取り直して選び直さない。
  A でも、採用の前にそのレビューを `get_reviews` で取り、`commit_id` が `head` と同じで、`submitted_at` が `since` より後で、`known` に無いことを確かめる。合わなければ待ち続ける。
  先頭コミットが変わったときに前の依頼の結果を待ってから依頼し直す決まり（下の「先頭コミットが変わったとき」）は、A にも当てはまる。
  A で Webhook が届かないときは、依頼の後に `get_reviews` でレビューを取り直し、`commit_id` が `head` と同じで、`submitted_at` が `since` より後で、`known` に無い、CodeRabbit のものを使う。
  指摘ゼロの回はレビューが作られず、完了コメントだけが返ることがあるので、PR のコメントも取り直し、CodeRabbit の完了コメント（B の監視と同じ本文の条件）で、`created_at` が `since` より後で、`known` に無いものも完了として扱う。
  どちらを採用するときも、その直前に PR の今の先頭コミットを取得し、`head` と違えば採用せず、下の「先頭コミットが変わったとき」に従って依頼し直す。
  購読直後の再取得は依頼より前なので、今回の依頼の結果を拾うのには使わない。
  時刻だけで絞ると、前のレビューの指摘が遅れて届いたものまで今回の修正対象に入るため。
- B では **必ず `--paginate`（`?per_page=100`）で全ページ取得**する（既定 30 件で切れて
  31 件目以降を取りこぼさないため）。

**完了判定 & 件数**: 完了を検知したら、`$since` 後の新規 actionable インラインコメント
（`/pulls/<n>/comments`）を数える。レビュー提出があればサマリ本文の
**`Actionable comments posted: N`** も併せて確認する。

- **新規レビュー提出が無く「Review finished」ack のみ**、または `N = 0` かつ新規インライン
  コメント無し → **クリーン（ループ終了）**
- `N > 0`（新規インラインコメントあり）→ 各指摘（ファイル・行・内容・提案）を収集して次へ
- CI グリーンや walkthrough / 「Pre-merge checks passed」だけを根拠にクリーンと判断しない
  （中間シグナル。後から actionable な指摘が追加され得る）。

**先頭コミットが変わったとき**: ループが `HEAD_CHANGED` で終わったら（依頼の後に別のコミットが push された）、そのレビューは完了と見なさず、ステップ 4 から依頼し直す。
依頼し直すのは、前の依頼の結果（レビュー、完了コメント、上限のお知らせ）が届いてからにする。
完了コメントはどの依頼のものかを示さないので、前の依頼の完了コメントが後から届くと、新しい依頼の完了と取り違えるため。
前の依頼の結果は、上の監視から先頭コミットの比較（`HEAD_CHANGED` で終わる2か所）を外し、`commit_id` の条件を前の `head` のままにしたもので待つ。
A では監視のループを使わず、前の `head` に対するレビューの Webhook のイベントか、完了コメントのイベントを待つ（届いたかは `get_reviews` と PR のコメントの再取得でも確かめる）。
届いたら、その ID を `known` に足してから依頼し直す。
上限のお知らせ（`Review limit reached`）が届いたときは、それだけで前の依頼が終わったとは見なさない。示された待ち時間が過ぎてから、前の依頼のレビューか完了コメントが届いていないかを確かめ、届いていなければ依頼し直す。

**タイムアウト / フォールバック**: 15 分待ってどちらのシグナルも来ない場合は、最新レビュー本文と
`@coderabbitai` の直近コメントを直接読んで状況を判断する。それでも判断できない時のみユーザーへ報告する。

### 6. 一括修正（1ラウンド）

- 収集した **全 actionable 指摘を1パスでまとめて修正**。上記「不変条件」を厳守。
- **ビルド検証**（AGENTS.md の `dotnet build` と `dotnet test`）。失敗したら直してから進む。
- 日本語メッセージで commit → 直した差分について、[ライセンスと規約の確認](compliance-checklist.md)をもう一度行う → `git push`。
- **A（Webhook）のみ**: 対応を終えたレビュースレッドは解決済みにする
  （`mcp__github__resolve_review_thread`）。見送り/反論の場合は理由を 1 回だけ返信してから解決。
- 短く報告: `ラウンドN: X件を修正 / ビルドOK / push済`。

### 7. ループ

- ステップ 4〜6 を **`Actionable comments posted: 0`** になるまで繰り返す。
- 2 ラウンド目以降の再レビューは **`@coderabbitai review`（インクリメンタル）** を使う
  （モードに応じてステップ 4：A: MCPコメント / B: `gh pr comment`＋`since`更新）。

### 8. 暴走防止

- **最大ラウンド数 = 5**。到達しても収束しない場合は、残指摘を要約して報告し停止
  （無限ループを避ける）。
- 同じ指摘が繰り返し出て収束しない場合も、状況を説明してユーザーに判断を仰ぐ。

### 9. 完了報告

- 使用したモード（A: Webhook / B: ポーリング）・PR URL / 実施ラウンド数 /
  最終状態（`Actionable comments posted: 0`）をまとめて報告。
- **A（Webhook）のみ**: 監視が不要になったら `unsubscribe_pr_activity` で購読を解除する。

---

## 補足

- 本リポジトリには `.coderabbit.yaml`（レビュー設定）がある。CodeRabbit のレビュー方針
  （日本語・徹底レビュー・XMLコメント/MVVMチェック）はこの設定で制御される。設定変更を
  `main` に反映するには PR マージが必要（初回はこの PR に含めて反映される）。
- **レート消費の最小化（モード B）**: 待機ループは ①60 秒間隔 ②エンドポイント1本（reviews のみ）
  ③新レビュー検知後にだけ本文/インラインコメントを取得、で GitHub API 消費を小さく保つ（数十 req/時）。
  モード A（Webhook）はプッシュ受信なので待機中のポーリング消費は元々ゼロ。
