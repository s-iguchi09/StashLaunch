# インストーラーを作る。版は StashLaunch.csproj の Version を使う。
# 右クリックメニューの DLL を Native AOT で出力するので、Visual Studio の C++ ビルドツールが要る。
$ErrorActionPreference = "Stop"
$root = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$app = Join-Path $root "src\StashLaunch\StashLaunch"
$project = Join-Path $app "StashLaunch.csproj"
$publish = Join-Path $root "artifacts\publish"
$output = Join-Path $root "artifacts\installer"

# 外部のコマンドが失敗したら、そこで止める
function Invoke-Checked([scriptblock]$Command) {
    & $Command
    if ($LASTEXITCODE -ne 0) { throw "失敗しました(終了コード $LASTEXITCODE)。 $Command" }
}

# 前の出力に残った、今は要らないファイルを入れない。同じ版のインストーラーが残っていると、vpk は作り直さない
foreach ($directory in $publish, $output) {
    if (Test-Path $directory) { Remove-Item $directory -Recurse -Force }
}

$env:PATH += ";${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer"
Invoke-Checked { dotnet publish (Join-Path $root "src\StashLaunch\StashLaunch.ShellExtension\StashLaunch.ShellExtension.csproj") -c Release -v:minimal }
Invoke-Checked { dotnet publish $project -c Release -r win-x64 --self-contained false -o $publish -v:minimal }

# ライセンスの表示が欠けたまま配らないよう、ファイルがあることを確かめる
foreach ($name in "LICENSE.txt", "THIRD-PARTY-NOTICES.txt") {
    if (-not (Test-Path (Join-Path $publish $name))) { throw "$name が出力にありません。" }
}

# 右クリックメニューの DLL に静的に入る .NET のランタイムの表示が、今の版のものと同じかを確かめる(改行と空白の違いは見ない)
function Read-Words([string]$Path) { ([System.IO.File]::ReadAllText($Path) -replace '\s+', ' ').Trim() }
$extension = New-Object System.Xml.XmlDocument
$extension.Load((Join-Path $root "src\StashLaunch\StashLaunch.ShellExtension\StashLaunch.ShellExtension.csproj"))
$runtimeVersion = $extension.SelectSingleNode("/Project/PropertyGroup/RuntimeFrameworkVersion").InnerText
# 保存先は NuGet の設定でも変えられるので、NuGet に聞く
Push-Location $root
try { $locals = Invoke-Checked { dotnet nuget locals global-packages --list --force-english-output } }
finally { Pop-Location }
$packages = ($locals -join "`n") -replace '(?s)^.*global-packages:\s*', '' -replace '\s+$', ''
$runtimeNotices = Read-Words (Join-Path $packages "microsoft.netcore.app.runtime.nativeaot.win-x64\$runtimeVersion\THIRD-PARTY-NOTICES.TXT")
if (-not (Read-Words (Join-Path $publish "THIRD-PARTY-NOTICES.txt")).Contains($runtimeNotices)) {
    throw "ThirdPartyNotices.txt に、.NET のランタイム $runtimeVersion の THIRD-PARTY-NOTICES.TXT の内容がありません。"
}

# vpk が足す実行ファイルの部品の一覧が、今の vpk の版で作ったものかを確かめる
$vpkVersion = ([System.IO.File]::ReadAllText((Join-Path $root ".config\dotnet-tools.json")) | ConvertFrom-Json).tools.vpk.version
if (-not (Read-Words (Join-Path $publish "THIRD-PARTY-NOTICES.txt")).Contains("vpk $vpkVersion（")) {
    throw "ThirdPartyNotices.txt の部品の一覧が、vpk $vpkVersion のものではありません。dotnet tool restore の後に、node installer/update-rust-notices.mjs で作り直してください。"
}

# Get-Content は文字コードを読み違えることがあるので、XML として読む
$xml = New-Object System.Xml.XmlDocument
$xml.Load($project)
$version = $xml.SelectSingleNode("/Project/PropertyGroup/Version").InnerText

# vpk は、入れ替えに失敗したときに前の版へ戻す修正が入った試験版を使う(1.2.161 は、本体のフォルダを消すことがある)。
# 修正の入った正式版が出たら、そちらに変える。
# .NET のランタイムは入れず、無ければ Setup.exe が Microsoft から入れる。
# ポータブル版は作らない。アンインストーラーが無く、自動起動と右クリックメニューの登録が残るため。
Push-Location $root
try {
    Invoke-Checked { dotnet tool restore }
    Invoke-Checked {
        dotnet vpk pack --packId StashLaunch --packTitle StashLaunch --packAuthors "s-iguchi09" --packVersion $version `
            --packDir $publish --mainExe StashLaunch.exe --icon (Join-Path $app "StashLaunch.ico") `
            --runtime win-x64 --framework net10.0-x64-desktop --shortcuts StartMenuRoot --noPortable --outputDir $output
    }
}
finally {
    Pop-Location
}
