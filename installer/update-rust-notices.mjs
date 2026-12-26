// vpk が配布物に足す実行ファイル(Setup.exe、Update.exe、起動用の exe)は Rust 製で、多くの部品を含む。
// その部品のライセンスを集め、ThirdPartyNotices.txt の末尾の節を作り直す。vpk の版を上げたときに実行する。
//
//   dotnet tool restore
//   node installer/update-rust-notices.mjs
//
// 部品は、Velopack の Cargo.lock と、Windows 向けの依存と機能の宣言から選ぶ。使われない部品が少し混ざることはあるが、漏れは避ける。
// 選んだ結果に、実際の exe に名前が残っている部品がすべて入っているかも確かめる。
import { execFileSync } from "node:child_process";
import { createHash } from "node:crypto";
import { existsSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { gunzipSync } from "node:zlib";

const root = join(import.meta.dirname, "..");
const noticesPath = join(root, "src/StashLaunch/StashLaunch/Features/About/ThirdPartyNotices.txt");
const line = "=".repeat(78);
const heading = "Velopack の Setup.exe、Update.exe、起動用の StashLaunch.exe に含まれる部品";

const vpkVersion = JSON.parse(readFileSync(join(root, ".config/dotnet-tools.json"), "utf8")).tools.vpk.version;
// 保存先は NuGet の設定でも変えられるので、NuGet に聞く
const packagesPath = execFileSync("dotnet", ["nuget", "locals", "global-packages", "--list", "--force-english-output"], { cwd: root, encoding: "utf8" }).replace(/^[\s\S]*global-packages:\s*/, "").trim();
const vendor = join(packagesPath, "vpk", vpkVersion.toLowerCase(), "vendor");

/** 中身を取得する。無ければ null。 */
async function download(url, allowMissing = false) {
    for (let attempt = 1; ; attempt++) {
        const response = await fetch(url).catch(error => ({ ok: false, status: String(error) }));
        if (response.ok) return Buffer.from(await response.arrayBuffer());
        if (allowMissing && response.status === 404) return null;
        if (attempt === 4) throw new Error(`取得できません(${response.status})。 ${url}`);
        await new Promise(resolve => setTimeout(resolve, attempt * 1000));
    }
}

/** 最大 8 件ずつ並べて処理する。 */
async function mapConcurrently(items, action) {
    const results = new Array(items.length);
    let next = 0;
    await Promise.all(Array.from({ length: 8 }, async () => {
        while (next < items.length) {
            const index = next++;
            results[index] = await action(items[index]);
        }
    }));
    return results;
}

/** Cargo.lock のパッケージを読む。 */
function parseLock(text) {
    return text.split(/^\[\[package\]\]$/m).slice(1).map(block => ({
        name: block.match(/^name = "(.+)"$/m)[1],
        version: block.match(/^version = "(.+)"$/m)[1],
        checksum: block.match(/^checksum = "(.+)"$/m)?.[1],
        dependencies: [...(block.match(/^dependencies = \[([\s\S]*?)^\]/m)?.[1] ?? "").matchAll(/"(.+?)"/g)].map(match => match[1]),
    }));
}

/** 依存の条件(cfg(...) かターゲットの名前)が、64 ビットの Windows(MSVC)に当てはまるか。 */
function matchesWindows(target) {
    if (!target) return true;
    if (!target.startsWith("cfg(")) return /^x86_64-(pc|win7)-windows-msvc$/.test(target);
    const tokens = target.slice(4, -1).match(/"[^"]*"|[\w-]+|[(),=]/g);
    const values = {
        target_os: ["windows"], target_family: ["windows"], target_env: ["msvc"], target_arch: ["x86_64"], target_vendor: ["pc", "win7"],
        target_pointer_width: ["64"], target_endian: ["little"], panic: ["unwind"], target_has_atomic: ["8", "16", "32", "64", "ptr"],
        target_feature: ["sse", "sse2", "fxsr"],
    };
    let position = 0;
    const evaluate = () => {
        const name = tokens[position++];
        if (tokens[position] === "(") {
            position++;
            const results = [];
            while (tokens[position] !== ")") {
                results.push(evaluate());
                if (tokens[position] === ",") position++;
            }
            position++;
            return name === "not" ? !results[0] : name === "all" ? results.every(Boolean) : results.some(Boolean);
        }
        if (tokens[position] === "=") {
            position++;
            return (values[name] ?? []).includes(tokens[position++].slice(1, -1));
        }
        return name === "windows";
    };
    return evaluate();
}

/** tar.gz の中のファイルを、パスと中身の組で返す。 */
function* readTar(archive) {
    const data = gunzipSync(archive);
    let longName = null;
    for (let offset = 0; offset + 512 <= data.length && data[offset] !== 0;) {
        const field = (start, length) => data.toString("utf8", offset + start, offset + start + length).replace(/\0.*$/s, "");
        const size = parseInt(field(124, 12).trim() || "0", 8);
        const type = field(156, 1);
        const content = data.subarray(offset + 512, offset + 512 + size);
        if (type === "L") longName = content.toString("utf8").replace(/\0.*$/s, "");
        else if (type === "x") longName = content.toString("utf8").match(/^\d+ path=(.*)$/m)?.[1] ?? null;
        else {
            const prefix = field(345, 155);
            if (type === "0" || type === "") yield { path: (longName ?? (prefix ? `${prefix}/${field(0, 100)}` : field(0, 100))).split("/").slice(1).join("/"), content };
            longName = null;
        }
        offset += 512 + Math.ceil(size / 512) * 512;
    }
}

/** ライセンスや著作権の表示のファイルかどうか。 */
const isNotice = path => /(^|\/)(un)?(licen[sc]e|copying|copyright|notice)[^/]*$/i.test(path) && !/\.(rs|toml|json|py|html|yml)$/i.test(path);

/** 改行と、行末と前後の空白をそろえる。 */
const normalize = content => content.toString("utf8").replace(/^\uFEFF/, "").replace(/\r\n?/g, "\n").replace(/[ \t]+$/gm, "").replace(/^\n+|\s+$/g, "");

/** GitHub のリポジトリの、あるコミットのフォルダから、表示のファイルを読む。同じ場所は1度だけ読む。 */
const sourceNotices = new Map();
function readSourceNotices(repository, commit, directory) {
    const url = `https://api.github.com/repos/${repository}/contents/${directory}?ref=${commit}`;
    if (!sourceNotices.has(url)) sourceNotices.set(url, (async () => {
        const files = JSON.parse((await download(url)).toString("utf8")).filter(file => file.type === "file" && isNotice(file.name));
        return Promise.all(files.map(async file => ({ path: file.name, text: normalize(await download(file.download_url)) })));
    })());
    return sourceNotices.get(url);
}

/** 部品を取得し、照合値を確かめて、ライセンスのファイルと Cargo.toml の必要な値を読む。 */
async function readCrate({ name, version, checksum }) {
    const archive = await download(`https://static.crates.io/crates/${name}/${name}-${version}.crate`);
    if (createHash("sha256").update(archive).digest("hex") !== checksum) throw new Error(`照合値が違います。 ${name} ${version}`);
    const files = [...readTar(archive)];
    const manifest = files.find(file => file.path === "Cargo.toml").content.toString("utf8");
    const value = key => manifest.match(new RegExp(`^${key} = "(.*)"$`, "m"))?.[1];
    let texts = files.filter(file => isNotice(file.path)).map(file => ({ path: file.path, text: normalize(file.content) }));
    let source = "";
    if (texts.length === 0) {
        // 表示のファイルを入れ忘れている部品は、crate に記録された元のコミットから読む。著作権の表示を推測では作らない
        const info = files.find(file => file.path === ".cargo_vcs_info.json");
        const { git, path_in_vcs: directory = "" } = info ? JSON.parse(info.content.toString("utf8")) : {};
        const repository = value("repository")?.match(/^https?:\/\/github\.com\/([^/]+\/[^/]+?)(\.git)?(\/.*)?$/)?.[1];
        if (git && repository) {
            if (directory) texts = await readSourceNotices(repository, git.sha1, directory);
            if (texts.length === 0) texts = await readSourceNotices(repository, git.sha1, "");
            if (texts.length > 0) source = `https://github.com/${repository}/tree/${git.sha1}`;
        }
    }
    return {
        name,
        version,
        source,
        license: value("license") ?? "",
        repository: value("repository") ?? `https://crates.io/crates/${name}`,
        isProcMacro: /^proc-macro = true$/m.test(manifest),
        texts,
    };
}

/** crates.io の索引から、依存と機能(features)の宣言を読む。 */
async function readDeclaration({ name, version }) {
    const lower = name.toLowerCase();
    const directory = lower.length <= 3 ? `${lower.length}${lower.length === 3 ? `/${lower[0]}` : ""}` : `${lower.slice(0, 2)}/${lower.slice(2, 4)}`;
    const rows = (await download(`https://index.crates.io/${directory}/${lower}`)).toString("utf8").trim().split("\n").map(row => JSON.parse(row));
    const row = rows.find(candidate => candidate.vers.split("+")[0] === version.split("+")[0]);
    return {
        features: { ...row.features, ...row.features2 },
        dependencies: row.deps.filter(dependency => (dependency.kind ?? "normal") === "normal" && matchesWindows(dependency.target)).map(dependency => ({
            name: dependency.name, package: dependency.package ?? dependency.name, optional: dependency.optional,
            features: dependency.features, usesDefault: dependency.default_features,
        })),
    };
}

/** Velopack の Cargo.toml から、依存と機能の宣言を読む。 */
function readWorkspaceDeclaration(manifest, shared) {
    const declaration = { features: {}, dependencies: [] };
    const strings = value => [...value.matchAll(/"([^"]*)"/g)].map(match => match[1]);
    const parse = value => value.startsWith("{") ? {
        package: value.match(/\bpackage = "([^"]+)"/)?.[1], optional: /\boptional = true/.test(value), isShared: /\bworkspace = true/.test(value),
        features: strings(value.match(/\bfeatures = \[([^\]]*)\]/)?.[1] ?? ""), usesDefault: !/default-features = false/.test(value),
    } : { features: [], usesDefault: true, optional: false };
    let section = "";
    // 複数行の配列を1行にしてから、1行ずつ読む
    for (const row of manifest.replace(/\r/g, "").replace(/#.*$/gm, "").replace(/\[\s*\n[^\]]*\]/g, match => match.replace(/\n/g, " ")).split("\n")) {
        const header = row.match(/^\[(.+)\]\s*$/)?.[1];
        if (header) { section = header; continue; }
        const [, name, isShort, value] = row.match(/^([\w-]+)(\.workspace)?\s*=\s*(.+?)\s*$/) ?? [];
        if (!name) continue;
        if (section === "features") declaration.features[name] = strings(value);
        const target = section.match(/^target\.'(.+)'\.dependencies$/)?.[1];
        if (section !== "dependencies" && section !== "workspace.dependencies" && !(target && matchesWindows(target))) continue;
        const own = isShort ? { features: [], isShared: true, optional: false } : parse(value);
        const base = own.isShared ? shared.dependencies.find(dependency => dependency.name === name) : own;
        declaration.dependencies.push({ name, package: base.package ?? name, optional: own.optional, features: [...base.features, ...own.features], usesDefault: base.usesDefault });
    }
    return declaration;
}

/**
 * Cargo と同じように、機能の選択を広げながら依存をたどり、start の実行ファイルに入る部品を集める。
 * Velopack は全体をまとめてビルドするので、ほかのメンバーが選んだ機能も効く。同じ名前の版が複数あるときは、どちらも入れる。
 */
async function collect(packages, members, start) {
    const declarations = new Map();
    const states = new Map();
    const resolve = (item, name) => item.dependencies.map(reference => reference.split(" ")).filter(([candidate]) => candidate === name)
        .map(([, version]) => packages.find(candidate => candidate.name === name && (!version || candidate.version === version)));
    const activate = (item, features) => {
        if (!states.has(item)) states.set(item, { features: new Set(), optional: new Set(), used: new Set() });
        const before = states.get(item).features.size;
        features.forEach(feature => states.get(item).features.add(feature));
        return states.get(item).features.size !== before;
    };
    for (const name of Object.keys(members)) activate(packages.find(item => item.name === name), ["default", "windows"]);

    for (let changed = true; changed;) {
        changed = false;
        await mapConcurrently([...states.keys()].filter(item => !declarations.has(item)), async item => {
            declarations.set(item, item.checksum ? await readDeclaration(item) : members[item.name]);
        });
        for (const [item, state] of [...states]) {
            const declaration = declarations.get(item);
            if (!declaration) throw new Error(`Cargo.toml を読んでいない部品です。 ${item.name}`);
            const passed = [];
            for (const feature of state.features) {
                const contents = declaration.features[feature];
                // 同じ名前の機能が無いときは、任意の依存の名前を指している
                if (!contents) state.optional.add(feature);
                for (const content of contents ?? []) {
                    const [, name, weak, inner] = content.match(/^([^/?]+)(\?)?\/(.+)$/) ?? [];
                    if (content.startsWith("dep:")) state.optional.add(content.slice(4));
                    else if (!name) { if (!state.features.has(content)) { state.features.add(content); changed = true; } }
                    else {
                        if (!weak) state.optional.add(name);
                        passed.push([name, inner]);
                    }
                }
            }
            for (const dependency of declaration.dependencies) {
                if (dependency.optional && !state.optional.has(dependency.name)) continue;
                const features = [...dependency.features, ...(dependency.usesDefault ? ["default"] : []), ...passed.filter(([name]) => name === dependency.name).map(([, inner]) => inner)];
                for (const target of resolve(item, dependency.package)) {
                    if (!state.used.has(target)) { state.used.add(target); changed = true; }
                    if (activate(target, features)) changed = true;
                }
            }
        }
    }

    const crates = new Map();
    const visited = new Set();
    let frontier = packages.filter(item => item.name === start);
    while (frontier.length > 0) {
        frontier.forEach(item => visited.add(item));
        const next = await mapConcurrently(frontier, async item => {
            if (item.checksum) {
                const crate = await readCrate(item);
                // 手続きマクロはビルドのときにだけ動き、実行ファイルには入らない
                if (crate.isProcMacro) return [];
                crates.set(item, crate);
            }
            return [...states.get(item).used];
        });
        frontier = [...new Set(next.flat())].filter(item => !visited.has(item));
    }
    return [...crates.values()];
}

const executables = ["setup_x64.exe", "update_x64.exe", "stub_x64.exe"].map(name => join(vendor, name));
const missing = executables.filter(path => !existsSync(path));
if (missing.length > 0) throw new Error(`先に dotnet tool restore を実行してください。 ${missing.join(", ")}`);
const binaries = executables.map(path => readFileSync(path, "latin1"));

const commit = vpkVersion.match(/-g([0-9a-f]+)$/)?.[1] ?? vpkVersion;
const velopack = `https://raw.githubusercontent.com/velopack/velopack/${commit}`;
const text = async (url) => (await download(url)).toString("utf8");
const shared = readWorkspaceDeclaration(await text(`${velopack}/Cargo.toml`), null);
const members = {};
for (const [name, path] of [["velopack_bins", "bins"], ["velopack", "lib-rust"], ["velopack_l18n", "l18n"], ["velopack_win7_shims", "win7-shims"],
    ["velopack_nodeffi", "lib-nodejs/velopack_nodeffi"], ["velopack_libc", "lib-cpp"], ["velopack_wix", "wix-dll"]])
    members[name] = readWorkspaceDeclaration(await text(`${velopack}/src/${path}/Cargo.toml`), shared);
const crates = await collect(parseLock(await text(`${velopack}/Cargo.lock`)), members, "velopack_bins");

// Rust の標準ライブラリも、同じ exe に入っている。どの版かは、exe に残ったパスでわかる
const rustCommits = [...new Set(binaries.flatMap(binary => [...binary.matchAll(/\/rustc\/([0-9a-f]{40})/g)].map(match => match[1])))];
if (rustCommits.length !== 1) throw new Error(`Rust の版を1つに決められません。 ${rustCommits.join(", ")}`);
const rust = `https://raw.githubusercontent.com/rust-lang/rust/${rustCommits[0]}`;
const rustVersion = (await text(`${rust}/src/version`)).trim();
const standardNames = ["addr2line", "adler2", "cfg-if", "gimli", "hashbrown", "memchr", "miniz_oxide", "object", "rustc-demangle", "rustc-literal-escaper"];
const standard = await mapConcurrently(parseLock(await text(`${rust}/library/Cargo.lock`)).filter(item => standardNames.includes(item.name)), readCrate);
crates.push({ name: "Rust standard library", version: rustVersion, license: "MIT OR Apache-2.0", repository: "https://github.com/rust-lang/rust",
    texts: [{ path: "LICENSE-MIT", text: (await text(`${rust}/LICENSE-MIT`)).trim() }] });
// 数値の計算などの compiler-builtins と libm は、標準ライブラリのリポジトリの中にあるが、条件が違う
for (const [name, path, license] of [["compiler-builtins", "library/compiler-builtins", "MIT AND Apache-2.0 WITH LLVM-exception"], ["libm", "library/compiler-builtins/libm", "MIT"]])
    crates.push({ name: `${name} (Rust standard library)`, version: rustVersion, license, repository: `https://github.com/rust-lang/rust/tree/${rustVersion}/${path}`,
        texts: [{ path: "LICENSE.txt", text: (await text(`${rust}/${path}/LICENSE.txt`)).replace(/\r\n/g, "\n").trim() }] });
for (const crate of standard) if (!crates.some(other => other.name === crate.name && other.version === crate.version)) crates.push(crate);

// exe に残っている名前と突き合わせる。標準ライブラリが使う部品は、/rust/deps の下のパスで残る
const embedded = [...new Set(binaries.flatMap(binary => [...binary.matchAll(/(?:index\.crates\.io-[0-9a-f]+|\/rust\/deps)[/\\]([\w.+-]+)/g)].map(match => match[1])))];
const listed = new Set(crates.map(crate => `${crate.name}-${crate.version}`));
const unlisted = embedded.filter(name => !listed.has(name));
if (unlisted.length > 0) throw new Error(`exe に入っているのに、一覧に無い部品があります。 ${unlisted.join(", ")}`);

/** 表示を添えれば配れるライセンス。ここに無いもの(GPL、LGPL、MPL など)が入ったら、配り方から見直す。 */
const allowedLicenses = new Set(["0BSD", "Apache-2.0", "Apache-2.0 WITH LLVM-exception", "BSD-2-Clause", "BSD-3-Clause", "CC0-1.0", "CDLA-Permissive-2.0", "ISC", "MIT", "Unicode-3.0", "Unlicense", "Zlib"]);

/** ライセンスの式(SPDX。古い書き方の「/」は OR)を、許すライセンスだけで満たせるか。 */
function isAllowed(expression) {
    const tokens = expression.replace(/\//g, " OR ").match(/[()]|[^\s()]+/g) ?? [];
    let position = 0;
    const readTerm = () => {
        const token = tokens[position++];
        if (token === "(") {
            const result = readAny();
            if (tokens[position++] !== ")") throw new Error(`ライセンスの式を読めません。 ${expression}`);
            return result;
        }
        if (tokens[position] !== "WITH") return allowedLicenses.has(token);
        position += 2;
        return allowedLicenses.has(`${token} WITH ${tokens[position - 1]}`);
    };
    const readAll = () => {
        let result = readTerm();
        while (tokens[position] === "AND") { position++; result = readTerm() && result; }
        return result;
    };
    const readAny = () => {
        let result = readAll();
        while (tokens[position] === "OR") { position++; result = readAll() || result; }
        return result;
    };
    const result = readAny();
    if (position !== tokens.length) throw new Error(`ライセンスの式を読めません。 ${expression}`);
    return result;
}

/** 載せる文を選ぶ。選べるライセンスが複数あるときは、短い MIT を選ぶ。それ以外は、書かれているファイルをすべて載せる。 */
function selectTexts(crate) {
    if (!isAllowed(crate.license)) throw new Error(`配り方を見直す必要のあるライセンスです。 ${crate.name} ${crate.license}`);
    // GPL などの文は、ほかを選べるときだけ除く。zstd の C のコードも BSD と GPL から選べるが、crate の式には BSD だけが書かれている
    const isCopyleft = item => /GNU (LESSER |LIBRARY |AFFERO )?GENERAL PUBLIC LICENSE|Mozilla Public License/i.test(item.text.slice(0, 300));
    const isChoice = item => /GPL|MPL/.test(crate.license) || (crate.name === "zstd-sys" && item.path === "zstd/COPYING");
    const unexpected = crate.texts.filter(item => isCopyleft(item) && !isChoice(item));
    if (unexpected.length > 0) throw new Error(`ソースの公開を求めるライセンスの文があります。 ${crate.name} ${unexpected.map(item => item.path).join(", ")}`);
    const texts = crate.texts.filter(item => !isCopyleft(item));

    const isTop = item => !item.path.includes("/");
    const choices = crate.license.replace(/\//g, " OR ").split(/ OR /).map(choice => choice.trim());
    const mit = choices.length > 1 && choices.includes("MIT") ? texts.filter(item => isTop(item) && /Permission is hereby granted, free of charge/.test(item.text) && !/Apache License/.test(item.text)) : [];
    if (mit.length === 0) return texts;
    // 選ばなかったライセンスの文だけを除く。中に含むほかのコードの表示(LICENSE-THIRD-PARTY、NOTICE など)は、必ず載せる
    const isUnchosen = item => isTop(item) && /^(licen[sc]e[-_.]?(apache|zlib|0bsd|isc|unlicense|bsd|cc0)|unlicense|copying)/i.test(item.path);
    return [...mit, ...texts.filter(item => !mit.includes(item) && !isUnchosen(item))];
}

/** Microsoft.Web.WebView2 の NuGet パッケージにある LICENSE.txt。 */
const webView2Terms = `Copyright (C) Microsoft Corporation. All rights reserved.

Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions are
met:

   * Redistributions of source code must retain the above copyright
notice, this list of conditions and the following disclaimer.
   * Redistributions in binary form must reproduce the above
copyright notice, this list of conditions and the following disclaimer
in the documentation and/or other materials provided with the
distribution.
   * The name of Microsoft Corporation, or the names of its contributors
may not be used to endorse or promote products derived from this
software without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS
"AS IS" AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT
LIMITED TO, THE IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR
A PARTICULAR PURPOSE ARE DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT
OWNER OR CONTRIBUTORS BE LIABLE FOR ANY DIRECT, INDIRECT, INCIDENTAL,
SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES (INCLUDING, BUT NOT
LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES; LOSS OF USE,
DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON ANY
THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.`;

// webview2-com-sys は、Microsoft の WebView2 SDK の静的ライブラリ(WebView2LoaderStatic.lib)を含むが、その表示を持っていない
if (binaries.some(binary => binary.includes("WebView2: Failed to find"))) {
    crates.push({ name: "Microsoft.Web.WebView2 (WebView2LoaderStatic.lib)", version: "", license: "BSD-3-Clause", repository: "https://www.nuget.org/packages/Microsoft.Web.WebView2",
        texts: [{ path: "LICENSE.txt", text: webView2Terms }] });
}

const apacheTerms = normalize(await download("https://www.apache.org/licenses/LICENSE-2.0.txt"));
const groups = new Map();
crates.sort((left, right) => left.name.localeCompare(right.name, "en") || left.version.localeCompare(right.version, "en"));
for (const crate of crates) {
    let texts = selectTexts(crate).map(item => item.text);
    // Apache-2.0 の全文には著作者の名前が入らないので、元のリポジトリにもファイルが無いときは、公式の全文を載せる
    if (texts.length === 0 && crate.license === "Apache-2.0") {
        texts = [apacheTerms];
        crate.remark = "。元のリポジトリにライセンスのファイルが無いので、公式の全文を載せています";
    }
    if (texts.length === 0) throw new Error(`ライセンスの文が見つかりません。元のリポジトリで確かめて、足してください。 ${crate.name} ${crate.version} ${crate.license} ${crate.repository}`);
    for (const body of new Set(texts)) {
        // 改行の位置だけが違う同じ文は、1つにまとめる
        const key = body.replace(/\s+/g, " ");
        if (!groups.has(key)) groups.set(key, { body, names: [] });
        groups.get(key).names.push(`${crate.name} ${crate.version}`.trim());
    }
}

const section = [
    line, heading, line, "",
    `vpk ${vpkVersion}（Velopack ${commit}、Rust ${rustVersion}）が足す実行ファイルのもの。`,
    "installer/update-rust-notices.mjs で作っています。手では直しません。", "",
    ...crates.map(crate => `  ${`${crate.name} ${crate.version}`.trim()}（${crate.license}${crate.remark ?? ""}） ${crate.repository}`), "",
    ...[...groups.values()].flatMap(group => ["-".repeat(78), ...group.names.map(name => `  ${name}`), "-".repeat(78), "", group.body, ""]),
].join("\n");

const notices = readFileSync(noticesPath, "utf8").replace(/\r\n/g, "\n");
const start = notices.indexOf(`${line}\n${heading}\n`);
writeFileSync(noticesPath, `${(start < 0 ? notices : notices.slice(0, start)).trimEnd()}\n\n${section.trimEnd()}\n`.replace(/\n/g, "\r\n"));
console.log(`部品 ${crates.length} 件、文 ${groups.size} 件、exe に名前が残る部品 ${embedded.length} 件(すべて一覧にあります)。`);
const fromSource = crates.filter(crate => crate.source);
if (fromSource.length > 0) console.log(`crate に文が無く、元のコミットから読んだ部品:\n${fromSource.map(crate => `${crate.name} ${crate.version}  ${crate.source}`).join("\n")}`);
