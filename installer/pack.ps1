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

# Get-Content は文字コードを読み違えることがあるので、XML として読む
$xml = New-Object System.Xml.XmlDocument
$xml.Load($project)
$version = $xml.SelectSingleNode("/Project/PropertyGroup/Version").InnerText

# vpk は、入れ替えに失敗したときに前の版へ戻す修正が入った試験版を使う(1.2.161 は、本体のフォルダを消すことがある)。
# 修正の入った正式版が出たら、そちらに変える。
# .NET のランタイムは入れず、無ければ Setup.exe が Microsoft から入れる
Push-Location $root
try {
    Invoke-Checked { dotnet tool restore }
    Invoke-Checked {
        dotnet vpk pack --packId StashLaunch --packTitle StashLaunch --packAuthors "s-iguchi09" --packVersion $version `
            --packDir $publish --mainExe StashLaunch.exe --icon (Join-Path $app "StashLaunch.ico") `
            --runtime win-x64 --framework net10.0-x64-desktop --shortcuts StartMenuRoot --outputDir $output
    }
}
finally {
    Pop-Location
}
